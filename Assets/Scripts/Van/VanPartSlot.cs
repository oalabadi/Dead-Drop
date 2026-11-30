using Unity.Netcode;
using UnityEngine;

// The engine or gearbox spot under the hood.
// Installed: the part is there; look at it to REMOVE it (the old one is thrown away).
// Removed: a white see-through ghost shows where the new one goes; look at it while holding the
// unpacked part to INSTALL it (back to full health). The van can't run without the part.
public class VanPartSlot : NetworkBehaviour
{
    [SerializeField] private VanController van;
    [Tooltip("EngineUnit or GearboxUnit: the unpacked part that fits here.")]
    [SerializeField] private ItemKind fits = ItemKind.EngineUnit;
    [Tooltip("The part's model in the van (hidden when removed).")]
    [SerializeField] private GameObject partModel;
    [Tooltip("White see-through copy shown while the part is missing.")]
    [SerializeField] private GameObject ghost;
    [Tooltip("How close (m) you have to be to remove / install.")]
    [SerializeField] private float reach = 3f;

    private readonly NetworkVariable<bool> installed = new NetworkVariable<bool>(true);

    public bool IsInstalled => installed.Value;
    public ItemKind Fits => fits;

    public override void OnNetworkSpawn()
    {
        installed.OnValueChanged += (a, b) => Apply();
        Apply();
    }

    private void Apply()
    {
        bool on = installed.Value;
        if (partModel != null) partModel.SetActive(on);
        if (ghost != null) ghost.SetActive(!on);
        if (IsServer && van != null) van.SetPartInstalled(fits, on);
    }

    // ---- called by the Interactables (local player) ----

    public void Remove()
    {
        if (IsSpawned && installed.Value) RemoveRpc();
    }

    public void Install()
    {
        var carrier = ItemCarrier.Local;
        if (!IsSpawned || installed.Value || carrier == null || carrier.Carried == null || carrier.Carried.Kind != fits)
            return;
        InstallRpc(carrier.Carried.NetworkObject);
    }

    // ---- host ----

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RemoveRpc(RpcParams rpcParams = default)
    {
        if (!installed.Value || !Near(rpcParams.Receive.SenderClientId) || CarryItem.IsCarrying(rpcParams.Receive.SenderClientId))
            return;
        installed.Value = false;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void InstallRpc(NetworkObjectReference partRef, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (installed.Value || !Near(sender) || !partRef.TryGet(out var partObj))
            return;
        var part = partObj.GetComponent<CarryItem>();
        if (part == null || part.Kind != fits || part.State != ItemState.Carried || part.Carrier != sender)
            return;

        part.Despawn();
        installed.Value = true;
        if (fits == ItemKind.EngineUnit) van.RepairEngine(1000f);
        else van.RepairGearbox(1000f);
    }

    private bool Near(ulong clientId)
    {
        var player = NetworkManager.SpawnManager.GetPlayerNetworkObject(clientId);
        return player != null && Vector3.Distance(player.transform.position, transform.position) <= reach;
    }
}
