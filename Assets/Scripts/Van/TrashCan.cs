using Unity.Netcode;
using UnityEngine;

// The van's bin. Holding a printed map, an engine or gearbox (spare crate or the bare part), an
// axe or a shovel, use it to throw that away (gone for good).
public class TrashCan : NetworkBehaviour
{
    private Interactable interactable;

    public static bool CanTrash(ItemKind kind) =>
        kind == ItemKind.Map || kind == ItemKind.EngineUnit || kind == ItemKind.GearboxUnit ||
        kind == ItemKind.EnginePart || kind == ItemKind.GearboxPart ||
        kind == ItemKind.Axe || kind == ItemKind.Shovel;

    private void Awake() => interactable = GetComponent<Interactable>();

    // Only offered while the local player holds something that can go in the bin.
    private void Update()
    {
        if (interactable == null) return;
        var carried = ItemCarrier.Local != null ? ItemCarrier.Local.Carried : null;
        interactable.CanInteract = carried != null && CanTrash(carried.Kind);
    }

    // Called by the Interactable (local player).
    public void Throw()
    {
        var carried = ItemCarrier.Local != null ? ItemCarrier.Local.Carried : null;
        if (!IsSpawned || carried == null || !CanTrash(carried.Kind)) return;
        ThrowRpc(carried.NetworkObject);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ThrowRpc(NetworkObjectReference itemRef, RpcParams rpcParams = default)
    {
        if (!itemRef.TryGet(out var obj)) return;
        var item = obj.GetComponent<CarryItem>();
        if (item == null || !CanTrash(item.Kind) || item.State != ItemState.Carried || item.Carrier != rpcParams.Receive.SenderClientId) return;
        item.Despawn();
    }
}
