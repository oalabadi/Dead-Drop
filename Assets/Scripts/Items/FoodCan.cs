using Unity.Netcode;
using UnityEngine;

// A can of food. Hold it and press interact to eat it: heals, and the can is gone.
[RequireComponent(typeof(CarryItem))]
public class FoodCan : NetworkBehaviour, ICarriedUse
{
    [SerializeField] private float heal = 40f;

    private CarryItem item;

    private void Awake() => item = GetComponent<CarryItem>();

    public bool CanUse => PlayerHealth.Local != null && PlayerHealth.Local.Health01 < 0.999f;
    public string UseText => "EAT";
    public void Use() { if (IsSpawned) EatRpc(); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void EatRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (item.State != ItemState.Carried || item.Carrier != sender) return;
        var player = PlayerHealth.PlayerOf(sender);
        var health = player != null ? player.GetComponent<PlayerHealth>() : null;
        if (health == null || health.IsDead) return;
        health.Heal(heal);
        item.Despawn();
    }
}
