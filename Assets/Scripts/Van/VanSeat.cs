using Unity.Netcode;
using UnityEngine;

// A seat in the van. Hook Interactable.OnInteract to Sit().
// The host decides who sits where; the player who got the seat snaps into it.
public class VanSeat : NetworkBehaviour
{
    public const ulong Empty = ulong.MaxValue;

    public enum SeatRole { Driver, Passenger, Controller, Delivery }

    [Tooltip("The sit point's forward is the way you face when seated.")]
    [SerializeField] private Transform sitPoint;
    [SerializeField] private Transform exitPoint;
    [SerializeField] private SeatRole role = SeatRole.Passenger;
    [Tooltip("How far you can turn your head left/right from the seat's facing (degrees). 0 = no limit.")]
    [SerializeField] private float maxLookYaw = 90f;
    [SerializeField] private VanController van;
    [Tooltip("Closed automatically when someone sits here (optional).")]
    [SerializeField] private OpenDoor doorToClose;
    [Tooltip("How far below the sit point the player's feet go, so the eyes end up at seated height.")]
    [SerializeField] private float feetBelowSitPoint = 0.6f;
    [Tooltip("Optional: the view tilts to look at this when you sit (the controller's monitor).")]
    [SerializeField] private Transform lookTarget;

    private readonly NetworkVariable<ulong> occupant = new NetworkVariable<ulong>(Empty);
    private Interactable interactable;

    public SeatRole Role => role;
    public bool IsDriver => role == SeatRole.Driver;
    // The controller works the computer with an on-screen cursor instead of looking around.
    public bool UsesScreen => role == SeatRole.Controller;
    public float MaxLookYaw => maxLookYaw;
    public Transform LookTarget => lookTarget;
    public VanController Van => van;
    public Transform SitPoint => sitPoint;
    public Transform ExitPoint => exitPoint;
    [Tooltip("Cab seats: where you end up when you choose to go back into the room (optional).")]
    [SerializeField] private Transform roomPoint;
    public Transform RoomPoint => roomPoint;
    public float FeetBelowSitPoint => feetBelowSitPoint;
    public bool IsFree => occupant.Value == Empty;
    public ulong Occupant => occupant.Value;
    public OpenDoor Door => doorToClose;
    // Seats with a door need it open to get out; seats without one can always be left.
    public bool CanExit => doorToClose == null || doorToClose.isOpen;

    private void Awake() => interactable = GetComponent<Interactable>();

    public override void OnNetworkSpawn()
    {
        occupant.OnValueChanged += OnOccupantChanged;
        if (IsServer)
            NetworkManager.OnClientDisconnectCallback += OnClientLeft;
        OnOccupantChanged(Empty, occupant.Value);
    }

    public override void OnNetworkDespawn()
    {
        occupant.OnValueChanged -= OnOccupantChanged;
        if (IsServer && NetworkManager != null)
            NetworkManager.OnClientDisconnectCallback -= OnClientLeft;
    }

    // Called by the Interactable (any player).
    public void Sit()
    {
        if (IsSpawned && IsFree)
            RequestSitRpc();
    }

    public void Leave()
    {
        if (IsSpawned)
            RequestLeaveRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestSitRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!IsFree || IsSeatedAnywhere(sender))
            return;
        // You can sit holding something, but with 2+ players the driver can't hold the map
        // (someone else reads it).
        foreach (var item in CarryItem.All)
        {
            if (item == null || !item.IsSpawned || item.State != ItemState.Carried || item.Carrier != sender) continue;
            if (item.Kind == ItemKind.Map && IsDriver && NetworkManager.ConnectedClientsIds.Count >= 2) return;
        }
        occupant.Value = sender;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ToggleHeadlightsRpc(RpcParams rpcParams = default)
    {
        if (IsDriver && occupant.Value == rpcParams.Receive.SenderClientId && van != null)
            van.ToggleHeadlights();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void UnstuckRpc(RpcParams rpcParams = default)
    {
        if (IsDriver && occupant.Value == rpcParams.Receive.SenderClientId && van != null)
            van.TryUnstuck();
    }

    // Host: empty the seat if this player is in it (they died).
    public void ForceLeave(ulong clientId)
    {
        if (IsServer && occupant.Value == clientId)
            occupant.Value = Empty;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestLeaveRpc(RpcParams rpcParams = default)
    {
        if (occupant.Value == rpcParams.Receive.SenderClientId)
            occupant.Value = Empty;
    }

    // ---------- driving (only the player in the driver seat gets through) ----------

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
    public void SendInputRpc(DriverInput input, RpcParams rpcParams = default)
    {
        if (IsDriver && occupant.Value == rpcParams.Receive.SenderClientId)
            van.SetDriverInput(input);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestGearRpc(int gearIndex, RpcParams rpcParams = default)
    {
        if (IsDriver && occupant.Value == rpcParams.Receive.SenderClientId)
            van.RequestGear(gearIndex);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestStartRpc(RpcParams rpcParams = default)
    {
        if (IsDriver && occupant.Value == rpcParams.Receive.SenderClientId)
            van.RequestStart();
    }

    private void OnOccupantChanged(ulong previous, ulong current)
    {
        if (interactable != null)
            interactable.CanInteract = current == Empty;

        if (IsServer && IsDriver && current == Empty)
            van.ClearDriver();

        if (IsServer && current != Empty && previous == Empty)
        {
            if (doorToClose != null)
                doorToClose.SetOpen(false);
            if (IsDriver)
                van.RequestStart();   // turns the key if it's in neutral
        }

        var local = PlayerSeating.Local;
        if (local == null || NetworkManager == null)
            return;

        ulong me = NetworkManager.LocalClientId;
        if (current == me && previous != me)
            local.EnterSeat(this);
        else if (previous == me && current != me)
            local.ExitSeat(this);
    }

    private void OnClientLeft(ulong clientId)
    {
        if (occupant.Value == clientId)
            occupant.Value = Empty;
    }

    // The seat this player sits in (any machine), or null.
    public static VanSeat SeatOf(ulong clientId)
    {
        foreach (var s in all)
            if (s != null && s.IsSpawned && s.occupant.Value == clientId) return s;
        return null;
    }

    private static readonly System.Collections.Generic.List<VanSeat> all = new System.Collections.Generic.List<VanSeat>();
    private void OnEnable() => all.Add(this);
    private void OnDisable() => all.Remove(this);

    private static bool IsSeatedAnywhere(ulong clientId)
    {
        foreach (var seat in FindObjectsByType<VanSeat>(FindObjectsSortMode.None))
        {
            if (seat.occupant.Value == clientId)
                return true;
        }
        return false;
    }
}
