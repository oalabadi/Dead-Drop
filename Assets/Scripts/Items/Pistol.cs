using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// A pistol. Hold it and left click to shoot where you aim (friendly fire is on). It holds
// 'Capacity' rounds; R reloads it from the ammo in your inventory. Bullets stay in the gun.
[RequireComponent(typeof(CarryItem))]
public class Pistol : NetworkBehaviour, IHeldHint
{
    // Rounds a gun (and a magazine) holds. Upgradable later.
    public static int Capacity = 6;

    [SerializeField] private int startAmmo = 0;
    [SerializeField] private float damage = 40f;
    [SerializeField] private float range = 120f;
    [SerializeField] private float fireDelay = 0.35f;
    [Tooltip("Short flash at the muzzle when firing.")]
    [SerializeField] private Light muzzleFlash;

    private readonly NetworkVariable<int> ammo = new NetworkVariable<int>();
    private CarryItem item;
    private InputAction fire, reload;
    private float nextShot;
    private float flashUntil;

    public int Ammo => ammo.Value;
    public void SetAmmo(int n) { if (IsServer) ammo.Value = Mathf.Clamp(n, 0, Capacity); }
    public bool Full => ammo.Value >= Capacity;
    public string Hint => (ammo.Value > 0 ? "[" + GameInput.Key("Player/Attack") + "] SHOOT" : "EMPTY") + "    [" + GameInput.Key("Player/Reload") + "] RELOAD";

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        fire = GameInput.Find("Player/Attack");
        reload = GameInput.Find("Player/Reload");
        if (muzzleFlash != null) muzzleFlash.enabled = false;
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer) ammo.Value = Mathf.Min(startAmmo, Capacity);
    }

    public override void OnNetworkDespawn()
    {
        // Gone for good (not just the session ending).
        if (IsServer && ShopManager.Instance != null && NetworkManager != null && NetworkManager.IsListening && !NetworkManager.ShutdownInProgress)
            ShopManager.Instance.Lost(ItemKind.Pistol);
    }

    private void Update()
    {
        if (muzzleFlash != null && muzzleFlash.enabled && Time.time > flashUntil) muzzleFlash.enabled = false;
        if (!IsSpawned || !item.IsCarriedByMe || PauseMenu.Blocked || DayScreens.SummaryVisible || ScreenCursor.IsActive) return;
        if (fire.WasPressedThisFrame() && Time.time >= nextShot && ammo.Value > 0)
        {
            nextShot = Time.time + fireDelay;
            var cam = Camera.main;
            if (cam != null) FireRpc(cam.transform.position, cam.transform.forward);
        }
        if (reload.WasPressedThisFrame())
        {
            if (Full) InventoryUI.Flash("GUN IS FULL");
            else if (!HasAmmoInInventory(NetworkManager.LocalClientId)) InventoryUI.Flash("NO AMMO IN INVENTORY");
            else ReloadRpc();
        }
    }

    public static bool HasAmmoInInventory(ulong clientId)
    {
        foreach (var i in CarryItem.All)
            if (i != null && i.Kind == ItemKind.Ammo && i.InInventoryOf(clientId)) return true;
        return false;
    }

    // Local player: load straight from an ammo box you're looking at.
    public void InsertFrom(AmmoBox box)
    {
        if (IsSpawned && box != null && box.IsSpawned) InsertRpc(box.NetworkObject);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void InsertRpc(NetworkObjectReference boxRef, RpcParams rpcParams = default)
    {
        if (item.State != ItemState.Carried || item.Carrier != rpcParams.Receive.SenderClientId) return;
        if (!boxRef.TryGet(out var obj) || !obj.TryGetComponent<AmmoBox>(out var box)) return;
        if (box.Item.Owned) return;
        ammo.Value += box.Take(Capacity - ammo.Value);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ReloadRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (item.State != ItemState.Carried || item.Carrier != sender) return;
        // Emptiest boxes first, so full magazines stay full.
        var boxes = new System.Collections.Generic.List<AmmoBox>();
        foreach (var i in CarryItem.All)
            if (i != null && i.Kind == ItemKind.Ammo && i.InInventoryOf(sender) && i.TryGetComponent<AmmoBox>(out var b)) boxes.Add(b);
        boxes.Sort((a, b) => a.Rounds.CompareTo(b.Rounds));
        foreach (var b in boxes)
        {
            if (ammo.Value >= Capacity) break;
            ammo.Value += b.Take(Capacity - ammo.Value);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void FireRpc(Vector3 origin, Vector3 direction, RpcParams rpcParams = default)
    {
        ulong shooter = rpcParams.Receive.SenderClientId;
        if (item.State != ItemState.Carried || item.Carrier != shooter || ammo.Value <= 0) return;
        ammo.Value--;
        FlashRpc();

        var hits = Physics.RaycastAll(origin, direction.normalized, range, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            var health = h.collider.GetComponentInParent<PlayerHealth>();
            if (health != null && health.OwnerClientId == shooter) continue;   // not yourself
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (health != null) health.Damage(damage, direction.normalized * 6f, "shot");
            break;
        }
    }

    [Rpc(SendTo.Everyone)]
    private void FlashRpc()
    {
        if (muzzleFlash == null) return;
        muzzleFlash.enabled = true;
        flashUntil = Time.time + 0.06f;
    }
}
