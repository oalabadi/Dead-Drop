using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// EnginePart / GearboxPart are the spare crates; EngineUnit / GearboxUnit are what's inside once unpacked.
public enum ItemKind : byte { Package, FuelCan, EnginePart, GearboxPart, EngineUnit, GearboxUnit }
public enum ItemState : byte { Loose, Carried, Stowed }

public struct StowSpot : INetworkSerializable, IEquatable<StowSpot>
{
    public int Shelf;
    public byte X, Z;
    public bool Rotated;
    public float Base;   // height above the shelf (stacked on other items)

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Shelf);
        s.SerializeValue(ref X);
        s.SerializeValue(ref Z);
        s.SerializeValue(ref Rotated);
        s.SerializeValue(ref Base);
    }

    public bool Equals(StowSpot o) => Shelf == o.Shelf && X == o.X && Z == o.Z && Rotated == o.Rotated && Base == o.Base;
}

public struct ItemPose : INetworkSerializable, IEquatable<ItemPose>
{
    public Vector3 Position;   // world, or van space when InVan
    public Quaternion Rotation;
    public bool InVan;

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Position);
        s.SerializeValue(ref Rotation);
        s.SerializeValue(ref InVan);
    }

    public bool Equals(ItemPose o) => Position == o.Position && Rotation == o.Rotation && InVan == o.InVan;
}

// Anything a player can pick up, carry (one at a time), drop, or put on a shelf.
// The host runs the physics for loose items and tells everyone where they are; carried and
// shelved items are placed by every machine itself, so they stick to the hands / van smoothly.
// The object's pivot is the bottom-centre of the item.
[RequireComponent(typeof(Rigidbody))]
public class CarryItem : NetworkBehaviour
{
    public const ulong Nobody = ulong.MaxValue;
    public static readonly List<CarryItem> All = new List<CarryItem>();

    [SerializeField] private ItemKind kind = ItemKind.Package;
    [Tooltip("Width (X), height (Y), length (Z) in metres. Used to fit it on shelves.")]
    [SerializeField] private Vector3 size = new Vector3(0.28f, 0.22f, 0.28f);
    [Tooltip("At the start, snap onto the shelf it's placed on in the scene.")]
    [SerializeField] private bool snapToShelfOnStart = true;
    [SerializeField] private Interactable interactable;

    [Header("Holding")]
    [SerializeField] private float holdDistance = 0.65f;
    [SerializeField] private float holdDrop = 0.25f;

    [Header("Network")]
    [SerializeField] private float sendRate = 15f;
    [SerializeField] private float smoothing = 20f;

    private readonly NetworkVariable<ItemState> state = new NetworkVariable<ItemState>(ItemState.Loose);
    private readonly NetworkVariable<ulong> carrier = new NetworkVariable<ulong>(Nobody);
    private readonly NetworkVariable<StowSpot> spot = new NetworkVariable<StowSpot>();
    private readonly NetworkVariable<ItemPose> pose = new NetworkVariable<ItemPose>();

    private Rigidbody body;
    private Collider[] colliders;
    private float nextSend;
    private bool posedOnce;

    public ItemKind Kind => kind;
    public Vector3 Size => size;
    public ItemState State => state.Value;
    public ulong Carrier => carrier.Value;
    public StowSpot Spot => spot.Value;
    // Something is stacked on it, so it can't be taken out yet.
    public bool IsCovered
    {
        get
        {
            if (!IsSpawned || state.Value != ItemState.Stowed) return false;
            var shelf = ItemShelf.Find(spot.Value.Shelf);
            return shelf != null && shelf.HasSomethingOnTop(this);
        }
    }
    public bool IsCarriedByMe => IsSpawned && state.Value == ItemState.Carried && carrier.Value == NetworkManager.LocalClientId;

    public event Action<ItemState> StateChanged;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        colliders = GetComponentsInChildren<Collider>(true);
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    // Before the game is hosted, items sit still where they were placed (most are on shelves):
    // keep them from pushing the van around while the menu is up.
    private void Start()
    {
        if (!IsSpawned)
        {
            body.isKinematic = true;
            IgnoreVan(true);
        }
    }

    public override void OnNetworkSpawn()
    {
        state.OnValueChanged += OnStateChanged;
        if (IsServer)
        {
            NetworkManager.OnClientDisconnectCallback += OnClientLeft;
            if (snapToShelfOnStart)
                TrySnapToNearestShelf();
            PublishPose(true);
        }
        ApplyState();
    }

    public override void OnNetworkDespawn()
    {
        state.OnValueChanged -= OnStateChanged;
        if (IsServer && NetworkManager != null)
            NetworkManager.OnClientDisconnectCallback -= OnClientLeft;
    }

    private void OnStateChanged(ItemState before, ItemState now)
    {
        ApplyState();
        StateChanged?.Invoke(now);
    }

    private void ApplyState()
    {
        var s = state.Value;
        bool simulate = IsServer && s == ItemState.Loose;
        body.isKinematic = !simulate;
        // On the host, shelved items move with the van's physics (see FixedUpdate) and are smoothed the same way the van is.
        body.interpolation = IsServer && s != ItemState.Carried ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
        if (IsServer && s == ItemState.Stowed && ShelfPhysicsPose(0f, out var sp, out var sr))
        {
            body.position = sp;
            body.rotation = sr;
            transform.SetPositionAndRotation(sp, sr);
        }
        foreach (var c in colliders)
            c.enabled = s != ItemState.Carried;
        // A shelved item is placed every frame and touches the van's own boards; without this the
        // van's physics keeps getting shoved by its own cargo.
        if (s != ItemState.Carried)
            IgnoreVan(s == ItemState.Stowed);
        if (interactable != null)
            interactable.CanInteract = s != ItemState.Carried;
        posedOnce = false;
    }

    private static VanController cachedVan;
    private static Collider[] vanColliders;

    private void IgnoreVan(bool ignore)
    {
        var van = VanController.Main;
        if (van == null) return;
        if (cachedVan != van || vanColliders == null)
        {
            cachedVan = van;
            vanColliders = van.GetComponentsInChildren<Collider>(true);
        }
        foreach (var mine in colliders)
        {
            if (mine == null || !mine.enabled) continue;
            foreach (var v in vanColliders)
            {
                if (v == null || v.isTrigger) continue;
                // The wheels' suspension rays must never land on cargo (the fuel cans sit over the rear wheels),
                // even when the item is loose in the van.
                Physics.IgnoreCollision(mine, v, ignore || v is WheelCollider);
            }
        }
    }

    // ---------------- requests (local player) ----------------

    public void PickUp()
    {
        if (IsSpawned) PickUpRpc();
    }

    public void Drop(Vector3 physicsPosition, Quaternion rotation)
    {
        if (IsSpawned) DropRpc(physicsPosition, rotation);
    }

    public void Stow(int shelfId, int x, int z, bool rotated)
    {
        if (IsSpawned) StowRpc(shelfId, (byte)x, (byte)z, rotated);
    }

    public static bool IsCarrying(ulong clientId)
    {
        foreach (var item in All)
        {
            if (item.IsSpawned && item.state.Value == ItemState.Carried && item.carrier.Value == clientId)
                return true;
        }
        return false;
    }

    // ---------------- host ----------------

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PickUpRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (state.Value == ItemState.Carried || IsCovered || IsCarrying(sender) || IsSeated(sender))
            return;
        carrier.Value = sender;
        state.Value = ItemState.Carried;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void DropRpc(Vector3 position, Quaternion rotation, RpcParams rpcParams = default)
    {
        if (state.Value != ItemState.Carried || carrier.Value != rpcParams.Receive.SenderClientId)
            return;
        Release(position, rotation);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void StowRpc(int shelfId, byte x, byte z, bool rotated, RpcParams rpcParams = default)
    {
        if (state.Value != ItemState.Carried || carrier.Value != rpcParams.Receive.SenderClientId)
            return;
        var shelf = ItemShelf.Find(shelfId);
        if (shelf == null || !shelf.Fits(this, x, z, rotated, this, out float baseHeight))
            return;
        PutOnShelf(shelf, x, z, rotated, baseHeight);
    }

    // Host: drop it into the world (physics) at a pose in physics space.
    public void Release(Vector3 position, Quaternion rotation)
    {
        if (!IsServer) return;
        carrier.Value = Nobody;
        state.Value = ItemState.Loose;   // ApplyState makes it dynamic
        transform.SetPositionAndRotation(position, rotation);
        body.position = position;
        body.rotation = rotation;

        // Dropped inside a moving van: it starts out moving with the van.
        var van = VanController.Main;
        bool inVan = van != null && van.IsInside(van.PhysicsToLocal(position));
        body.linearVelocity = inVan ? van.PointVelocity(position) : Vector3.zero;
        body.angularVelocity = Vector3.zero;
        PublishPose(true);
    }

    // Host: put this straight into a player's hands (e.g. what comes out of an unpacked crate).
    public void GiveTo(ulong clientId)
    {
        if (!IsServer) return;
        carrier.Value = clientId;
        state.Value = ItemState.Carried;
    }

    public void PutOnShelf(ItemShelf shelf, int x, int z, bool rotated, float baseHeight)
    {
        if (!IsServer) return;
        spot.Value = new StowSpot { Shelf = shelf.Id, X = (byte)x, Z = (byte)z, Rotated = rotated, Base = baseHeight };
        carrier.Value = Nobody;
        state.Value = ItemState.Stowed;
    }

    public void Despawn()
    {
        if (!IsServer || !IsSpawned) return;
        // Items placed in the scene are only hidden (Netcode's advice); spawned ones are destroyed.
        bool sceneItem = NetworkObject.InScenePlaced;
        NetworkObject.Despawn(!sceneItem);
        if (sceneItem)
            gameObject.SetActive(false);
    }

    private void TrySnapToNearestShelf()
    {
        ItemShelf best = null;
        float bestDist = 0.35f;
        foreach (var shelf in ItemShelf.All)
        {
            if (!shelf.Takes(this)) continue;
            var local = shelf.transform.InverseTransformPoint(transform.position);
            float d = Mathf.Abs(local.y);
            if (d < bestDist && local.y > -0.1f && local.y < shelf.Clearance && shelf.IsOver(local))
            {
                shelf.CellAt(local, this, false, out int cx, out int cz);
                if (shelf.Fits(this, cx, cz, false, this))
                {
                    best = shelf;
                    bestDist = d;
                }
            }
        }
        if (best == null) return;

        var lp = best.transform.InverseTransformPoint(transform.position);
        bool rotated = Mathf.Abs(Mathf.DeltaAngle(0f, (Quaternion.Inverse(best.transform.rotation) * transform.rotation).eulerAngles.y)) > 45f;
        best.CellAt(lp, this, rotated, out int x, out int z);
        if (!best.Fits(this, x, z, rotated, this))
        {
            rotated = false;
            best.CellAt(lp, this, false, out x, out z);
        }
        if (best.Fits(this, x, z, rotated, this, out float stackBase))
            PutOnShelf(best, x, z, rotated, stackBase);
    }

    private void OnClientLeft(ulong clientId)
    {
        if (state.Value == ItemState.Carried && carrier.Value == clientId)
            Release(body.position, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
    }

    private static bool IsSeated(ulong clientId)
    {
        foreach (var seat in FindObjectsByType<VanSeat>(FindObjectsSortMode.None))
        {
            if (seat.Occupant == clientId)
                return true;
        }
        return false;
    }

    // ---------------- every machine ----------------

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;

        if (state.Value == ItemState.Stowed)
        {
            // Ride the shelf where the van will physically be after this step, so loose boxes
            // and the van's own boards meet it in the right place even at speed.
            if (ShelfPhysicsPose(Time.fixedDeltaTime, out var p, out var r))
            {
                body.MovePosition(p);
                body.MoveRotation(r);
            }
        }
        else if (state.Value == ItemState.Loose && Time.time >= nextSend)
        {
            nextSend = Time.time + 1f / sendRate;
            PublishPose(false);
        }
    }

    // Where the shelf spot is in physics space, predicted 'ahead' seconds from now.
    private bool ShelfPhysicsPose(float ahead, out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        var s = spot.Value;
        var shelf = ItemShelf.Find(s.Shelf);
        var van = shelf != null ? shelf.GetComponentInParent<VanController>() : null;
        if (shelf == null) return false;

        shelf.WorldSpot(this, s.X, s.Z, s.Rotated, s.Base, out var worldPos, out var worldRot);
        if (van == null)
        {
            position = worldPos;
            rotation = worldRot;
            return true;
        }

        // Spot relative to the van (rigid), then onto the van's physics pose.
        var vt = van.transform;
        var localPos = vt.InverseTransformPoint(worldPos);
        var localRot = Quaternion.Inverse(vt.rotation) * worldRot;
        var vb = van.Body;
        var vanPos = vb.position + vb.linearVelocity * ahead;
        var vanRot = vb.rotation;
        var w = vb.angularVelocity;
        if (ahead > 0f && w.sqrMagnitude > 1e-8f)
            vanRot = Quaternion.AngleAxis(w.magnitude * Mathf.Rad2Deg * ahead, w.normalized) * vanRot;
        position = vanPos + vanRot * localPos;
        rotation = vanRot * localRot;
        return true;
    }

    private void PublishPose(bool force)
    {
        var van = VanController.Main;
        var p = new ItemPose { Position = body.position, Rotation = body.rotation };
        if (van != null)
        {
            var local = van.PhysicsToLocal(body.position);
            if (van.IsInside(local))
            {
                p.InVan = true;
                p.Position = local;
                p.Rotation = Quaternion.Inverse(van.PhysicsRotation) * body.rotation;
            }
        }

        var old = pose.Value;
        if (force || old.InVan != p.InVan || (old.Position - p.Position).sqrMagnitude > 0.0001f || Quaternion.Angle(old.Rotation, p.Rotation) > 1f)
            pose.Value = p;
    }

    private void LateUpdate()
    {
        if (!IsSpawned)
            return;

        switch (state.Value)
        {
            case ItemState.Carried: FollowCarrier(); break;
            case ItemState.Stowed: if (!IsServer) SitOnShelf(); break;   // the host moves it in FixedUpdate
            default: if (!IsServer) FollowPose(); break;
        }
    }

    private void FollowCarrier()
    {
        var player = NetworkManager.SpawnManager.GetPlayerNetworkObject(carrier.Value);
        if (player == null) return;

        Vector3 centre;
        var yaw = Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f);
        var cam = carrier.Value == NetworkManager.LocalClientId ? Camera.main : null;
        if (cam != null)
            // Bigger things (engine, gearbox) are held further out and lower so they don't fill the view.
            centre = cam.transform.position + cam.transform.forward * (holdDistance + 0.35f * Mathf.Max(size.x, size.z)) - cam.transform.up * (holdDrop + 0.45f * size.y);
        else
            centre = player.transform.position + yaw * new Vector3(0f, 1.05f, 0.45f);

        transform.SetPositionAndRotation(centre - Vector3.up * (size.y * 0.5f), yaw);
    }

    private void SitOnShelf()
    {
        var s = spot.Value;
        var shelf = ItemShelf.Find(s.Shelf);
        if (shelf == null) return;
        shelf.WorldSpot(this, s.X, s.Z, s.Rotated, s.Base, out var pos, out var rot);
        transform.SetPositionAndRotation(pos, rot);
    }

    private void FollowPose()
    {
        var p = pose.Value;
        Vector3 pos = p.Position;
        Quaternion rot = p.Rotation;
        var van = VanController.Main;
        if (p.InVan && van != null)
        {
            pos = van.transform.TransformPoint(p.Position);
            rot = van.transform.rotation * p.Rotation;
        }

        if (!posedOnce || (transform.position - pos).sqrMagnitude > 4f)
        {
            transform.SetPositionAndRotation(pos, rot);
            posedOnce = true;
            return;
        }
        float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos, k), Quaternion.Slerp(transform.rotation, rot, k));
    }
}
