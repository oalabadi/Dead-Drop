using Unity.Netcode;
using UnityEngine;

// A spare engine or gearbox crate. While carrying it, press interact to unpack it:
// the crate is gone and the part itself is in your hands, ready to fit into the van
// (see VanPartSlot).
[RequireComponent(typeof(CarryItem))]
public class SparePart : NetworkBehaviour
{
    [Tooltip("What's inside (EngineUnit or GearboxUnit prefab).")]
    [SerializeField] private NetworkObject contents;

    private CarryItem item;

    public string PartName => item != null && item.Kind == ItemKind.GearboxPart ? "GEARBOX" : "ENGINE";

    private void Awake() => item = GetComponent<CarryItem>();

    // Local player, while carrying this crate.
    public void Unpack()
    {
        if (IsSpawned) UnpackRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void UnpackRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (contents == null || item.State != ItemState.Carried || item.Carrier != sender)
            return;

        var spawned = Instantiate(contents, transform.position, transform.rotation);
        spawned.Spawn(true);
        item.Despawn();
        var part = spawned.GetComponent<CarryItem>();
        if (part != null)
            part.GiveTo(sender);
    }
}
