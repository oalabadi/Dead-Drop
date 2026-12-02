using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// A player's health and death. The host decides damage and death; everyone then swaps the body
// for a ragdoll (thrown by explosions), and the dead player watches the others (spectator camera).
// Dead players come back after the team's next finished delivery, or at the factory (new day).
// Deaths so far: the van exploding near you, big falls, falling off the world.
public class PlayerHealth : NetworkBehaviour
{
    public static readonly List<PlayerHealth> All = new List<PlayerHealth>();
    public static PlayerHealth Local { get; private set; }

    // The player object of a client (works on every machine, unlike SpawnManager.GetPlayerNetworkObject
    // which only knows other players on the host).
    public static NetworkObject PlayerOf(ulong clientId)
    {
        foreach (var p in All)
            if (p != null && p.IsSpawned && p.OwnerClientId == clientId) return p.NetworkObject;
        return null;
    }

    // Raised on every machine. The texture is a photo of the dead player's face.
    public static event Action<PlayerHealth, Texture> Died;
    public static event Action<PlayerHealth> Revived;

    [SerializeField] private float maxHealth = 50f;
    [Tooltip("The visual model (rig + clothes). Hidden while dead; the ragdoll copies it.")]
    [SerializeField] private GameObject body;

    [Header("Falls")]
    [Tooltip("Landing faster than this (m/s) hurts.")]
    [SerializeField] private float safeFallSpeed = 13f;
    [SerializeField] private float damagePerMs = 9f;
    [Tooltip("Below this height you've fallen off the world.")]
    [SerializeField] private float killHeight = -80f;

    private readonly NetworkVariable<float> health = new NetworkVariable<float>(100f);
    private readonly NetworkVariable<bool> dead = new NetworkVariable<bool>();

    private GameObject ragdoll;
    private Texture portrait;
    private SpectatorView spectator;
    private float fallSpeed;
    private bool wasGrounded = true;
    private bool pendingRevive;
    private bool topUp;
    private bool reviveAtSpot;
    private Vector3 reviveSpot;
    private float reviveYaw;

    public bool IsDead => dead.Value;
    public float Health => health.Value;
    // Base health times the team's Health upgrade.
    public float BaseMaxHealth => maxHealth;
    public float MaxHealth => maxHealth * UpgradeManager.HealthMultiplier;
    public float Health01 => MaxHealth > 0f ? health.Value / MaxHealth : 0f;
    public GameObject Body => body;
    public GameObject Ragdoll => ragdoll;
    public Texture Portrait => portrait;
    public string DisplayName => "Player " + (OwnerClientId + 1);

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public override void OnNetworkSpawn()
    {
        if (IsOwner) Local = this;
        if (IsServer) { health.Value = MaxHealth; topUp = true; }
        if (dead.Value) SetBodyVisible(false);   // joined while this player was dead
        IgnoreOtherPlayers();
    }

    // Players walk through each other (on every machine, for every pair).
    private void IgnoreOtherPlayers()
    {
        var mine = GetComponentsInChildren<Collider>(true);
        foreach (var other in All)
        {
            if (other == null || other == this) continue;
            foreach (var b in other.GetComponentsInChildren<Collider>(true))
                foreach (var a in mine)
                    if (a != null && b != null && a.GetComponentInParent<CarryItem>() == null && b.GetComponentInParent<CarryItem>() == null)
                        Physics.IgnoreCollision(a, b, true);   // not held items: they keep hitting players once dropped
        }
    }

    public override void OnNetworkDespawn()
    {
        if (Local == this) Local = null;
        if (ragdoll != null) Destroy(ragdoll);
        if (spectator != null) Destroy(spectator.gameObject);
    }

    // ---------------- host ----------------

    public void Damage(float amount, Vector3 push, string cause = null)
    {
        if (!IsServer || dead.Value || amount <= 0f) return;
        health.Value = Mathf.Max(0f, health.Value - amount);
        if (health.Value <= 0f) Kill(push);
    }

    public void Heal(float amount)
    {
        if (!IsServer || dead.Value || amount <= 0f) return;
        health.Value = Mathf.Min(MaxHealth, health.Value + amount);
    }

    public void Kill(Vector3 push)
    {
        if (!IsServer || dead.Value) return;
        health.Value = 0f;
        dead.Value = true;
        if (GameState.Instance != null) GameState.Instance.AddDeath();

        // Out of any seat, and drop whatever they carried.
        foreach (var seat in FindObjectsByType<VanSeat>(FindObjectsSortMode.None))
            seat.ForceLeave(OwnerClientId);
        foreach (var item in CarryItem.All.ToArray())
            if (item != null && item.IsSpawned && item.Owned && item.Carrier == OwnerClientId)
                item.Release(item.transform.position, Quaternion.Euler(0f, item.transform.eulerAngles.y, 0f));

        DiedRpc(push);

        bool anyoneAlive = false;
        foreach (var p in All) if (p.IsSpawned && !p.IsDead) anyoneAlive = true;
        if (!anyoneAlive && GameState.Instance != null)
            GameState.Instance.EndGame("Everyone died");
    }

    public void Revive() => Revive(false, Vector3.zero, 0f);

    // Back up at a given spot (the revive machine) instead of in the van.
    public void ReviveAt(Vector3 position, float yaw) => Revive(true, position, yaw);

    private void Revive(bool atSpot, Vector3 position, float yaw)
    {
        if (!IsServer || !dead.Value) return;
        health.Value = MaxHealth;
        dead.Value = false;
        RevivedRpc(atSpot, position, yaw);
    }

    // Everyone who's dead comes back (next delivery done, or a new day at the factory).
    public static void ReviveAll()
    {
        foreach (var p in All.ToArray())
            if (p != null && p.IsSpawned && p.IsServer && p.IsDead) p.Revive();
    }

    // Kills / hurts everyone near a blast.
    public static void Explosion(Vector3 centre, float killRadius, float hurtRadius, float force)
    {
        foreach (var p in All.ToArray())
        {
            if (p == null || !p.IsSpawned || !p.IsServer || p.IsDead) continue;
            var d = p.transform.position + Vector3.up - centre;
            float dist = d.magnitude;
            var push = (d.normalized + Vector3.up * 0.8f).normalized * force * Mathf.Clamp01(1.2f - dist / hurtRadius);
            if (dist <= killRadius) p.Kill(push);
            else if (dist <= hurtRadius) p.Damage(100f * (1f - (dist - killRadius) / (hurtRadius - killRadius)), push, "explosion");
        }
    }

    // Owner: got out of / fell off the van while it was moving.
    public void HurtFromVan(float amount)
    {
        if (IsSpawned && IsOwner && amount > 0f) VanFallRpc(amount);
    }

    [Rpc(SendTo.Server)]
    private void VanFallRpc(float amount)
    {
        if (MapTravel.Traveling || MapTravel.FadingHome) return;
        Damage(Mathf.Min(amount, 150f), Vector3.down * 2f, "fell out of the van");
    }

    [Rpc(SendTo.Server)]
    private void FallRpc(float speed)
    {
        if (speed >= 900f) { Kill(Vector3.down * 5f); return; }
        Damage((speed - safeFallSpeed) * damagePerMs, Vector3.down * speed * 0.3f, "fall");
    }

    // ---------------- everyone ----------------

    [Rpc(SendTo.Everyone)]
    private void DiedRpc(Vector3 push)
    {
        // Photo first (standing body, own costume), then swap the body for the ragdoll.
        portrait = PlayerPortrait.Capture(body);
        if (body != null)
        {
            var mover = GetComponent<PlayerMovement>();
            var v = (mover != null && IsOwner ? mover.Velocity : Vector3.zero) + push;
            ragdoll = PlayerRagdoll.Spawn(body, v);
        }
        SetBodyVisible(false);
        if (IsOwner) EnterSpectator();
        Died?.Invoke(this, portrait);
    }

    [Rpc(SendTo.Everyone)]
    private void RevivedRpc(bool atSpot, Vector3 spot, float spotYaw)
    {
        reviveAtSpot = atSpot;
        reviveSpot = spot;
        reviveYaw = spotYaw;
        if (ragdoll != null) Destroy(ragdoll);
        ragdoll = null;
        SetBodyVisible(true);
        // Owner: get back up once the "dead" flag has arrived too (the message can come first).
        if (IsOwner) pendingRevive = true;
        Revived?.Invoke(this);
    }

    private void SetBodyVisible(bool on)
    {
        if (body == null) return;
        foreach (var r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }

    // ---------------- owner ----------------

    private void Update()
    {
        if (IsSpawned && IsServer && topUp && UpgradeManager.Instance != null && UpgradeManager.Instance.IsSpawned)
        {
            // Spawned before the van (and its upgrades) existed: fill up to the upgraded max.
            topUp = false;
            if (!dead.Value) health.Value = MaxHealth;
        }
        if (!IsSpawned || !IsOwner) return;

        if (dead.Value)
        {
            HoldStill();
            return;
        }
        if (pendingRevive)
        {
            pendingRevive = false;
            LeaveSpectator();
            if (reviveAtSpot) MoveTo(reviveSpot, reviveYaw);
            else
            {
                var own = GetComponent<PlayerOwnership>();
                if (own != null) own.MoveNextToVan();
            }
        }

        // Fall damage: how fast we were falling when we hit the ground.
        var mover = GetComponent<PlayerMovement>();
        var cc = GetComponent<CharacterController>();
        if (mover != null && cc != null && cc.enabled && mover.enabled)
        {
            bool grounded = mover.IsGrounded;
            if (!grounded) fallSpeed = Mathf.Max(fallSpeed, -mover.Velocity.y);
            else if (!wasGrounded && fallSpeed > safeFallSpeed) FallRpc(fallSpeed);
            if (grounded) fallSpeed = 0f;
            wasGrounded = grounded;
        }
        if (transform.position.y < killHeight && !MapTravel.Traveling) FallRpc(999f);
    }

    private void MoveTo(Vector3 pos, float yaw)
    {
        var cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (cc != null) cc.enabled = true;
    }

    // While dead the body stays put and nothing responds to input.
    private void HoldStill()
    {
        var cc = GetComponent<CharacterController>();
        if (cc != null && cc.enabled) cc.enabled = false;
        foreach (var b in new Behaviour[] { GetComponent<PlayerMovement>(), GetComponent<PlayerLook>(), GetComponent<PlayerInteractor>(), GetComponent<ItemCarrier>(), GetComponent<VanRider>(), GetComponent<RideFeel>() })
            if (b != null && b.enabled) b.enabled = false;
    }

    private void EnterSpectator()
    {
        HoldStill();
        var own = GetComponent<PlayerOwnership>();
        if (own != null) own.SetOwnCamera(false);
        var go = new GameObject("Spectator");
        spectator = go.AddComponent<SpectatorView>();
        spectator.Begin(this);
    }

    private void LeaveSpectator()
    {
        if (spectator != null) Destroy(spectator.gameObject);
        spectator = null;
        var own = GetComponent<PlayerOwnership>();
        if (own != null) own.SetOwnCamera(true);
        var cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;
        foreach (var b in new Behaviour[] { GetComponent<PlayerMovement>(), GetComponent<PlayerLook>(), GetComponent<PlayerInteractor>(), GetComponent<ItemCarrier>(), GetComponent<VanRider>(), GetComponent<RideFeel>() })
            if (b != null) b.enabled = true;
        fallSpeed = 0f;
        wasGrounded = true;
    }
}
