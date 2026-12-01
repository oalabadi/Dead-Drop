using Unity.Netcode;
using UnityEngine;

// A jerrycan. Carry it to the van's fuel cap and press interact to pour it in (the can is used up).
[RequireComponent(typeof(CarryItem))]
public class FuelCan : NetworkBehaviour
{
    [SerializeField] private float liters = 10f;
    [Tooltip("How close (m) the carrier has to be to the fuel cap.")]
    [SerializeField] private float maxCapDistance = 3f;

    private CarryItem item;

    public float Liters => liters;
    public CarryItem Item => item;

    private void Awake() => item = GetComponent<CarryItem>();

    // Local player, while carrying this can.
    public void PourInto(FuelCap cap)
    {
        if (IsSpawned && cap != null && cap.Van != null)
            PourRpc(cap.Van.NetworkObject);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PourRpc(NetworkObjectReference vanRef, RpcParams rpcParams = default)
    {
        if (item.State != ItemState.Carried || item.Carrier != rpcParams.Receive.SenderClientId)
            return;
        if (!vanRef.TryGet(out var vanObj) || !vanObj.TryGetComponent<VanController>(out var van))
            return;

        var cap = van.GetComponentInChildren<FuelCap>();
        var player = NetworkManager.SpawnManager.GetPlayerNetworkObject(rpcParams.Receive.SenderClientId);
        if (cap == null || player == null || Vector3.Distance(player.transform.position, cap.transform.position) > maxCapDistance)
            return;

        van.AddFuel(liters);
        item.Despawn();
    }
}
