using Unity.Netcode;
using UnityEngine;

// The engine or gearbox spot under the hood.
// Installed: the part is there; hold interact (about 1 s) to REMOVE it: you then hold the old part
// (same wear) and can put it back, or drop it somewhere (it is cleared away after a while).
// Removed: a white see-through ghost shows where it goes; hold interact while holding a part to
// INSTALL it (the van takes that part's condition: a new spare is 100%). The van can't run without it.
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
    [Tooltip("EngineUnit / GearboxUnit prefab handed to the player when the part is taken out.")]
    [SerializeField] private NetworkObject unitPrefab;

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
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!installed.Value || !Near(sender) || CarryItem.HandsBusy(sender))
            return;
        float wear = van != null ? van.PartHealth01(fits) : 1f;
        installed.Value = false;

        // The old part goes into the player's hands (same wear as it had in the van).
        if (unitPrefab == null) return;
        var unit = Instantiate(unitPrefab, transform.position, transform.rotation);
        unit.Spawn(false);
        var condition = unit.GetComponent<PartCondition>();
        if (condition != null) condition.SetHealth01(wear);
        var item = unit.GetComponent<CarryItem>();
        if (item != null) item.GiveTo(sender);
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

        var condition = part.GetComponent<PartCondition>();
        float health = condition != null ? condition.Health01 : 1f;
        part.Despawn();
        installed.Value = true;
        if (fits == ItemKind.EngineUnit) van.RepairEngine(1000f);
        else van.RepairGearbox(1000f);
        van.SetPartHealth01(fits, health);
    }

    private bool Near(ulong clientId)
    {
        var player = PlayerHealth.PlayerOf(clientId);
        return player != null && Vector3.Distance(player.transform.position, transform.position) <= reach;
    }
}
