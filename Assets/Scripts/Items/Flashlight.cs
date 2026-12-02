using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// A flashlight. While it's anywhere in your inventory, F turns it on/off (everyone sees the light).
// It points where you look. Left on, it keeps shining when you put it down.
[RequireComponent(typeof(CarryItem))]
public class Flashlight : NetworkBehaviour
{
    [SerializeField] private Light beam;
    [Tooltip("Glowing lens, shown while on.")]
    [SerializeField] private Renderer lens;
    [SerializeField] private Material lensOn;
    [SerializeField] private Material lensOff;

    private static InputAction toggle;
    private readonly NetworkVariable<bool> on = new NetworkVariable<bool>();
    private CarryItem item;
    private Vector3 beamLocal;

    public bool IsOn => on.Value;

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        if (beam != null) beamLocal = beam.transform.localPosition;
        if (toggle == null)
        {
            toggle = GameInput.Find("Player/Flashlight");
        }
    }

    public override void OnNetworkSpawn()
    {
        on.OnValueChanged += (a, b) => Apply();
        Apply();
    }

    private void Apply()
    {
        if (beam != null) beam.enabled = on.Value;
        if (lens != null && lensOn != null && lensOff != null) lens.sharedMaterial = on.Value ? lensOn : lensOff;
    }

    // The one F works on: the flashlight in your hand, else the first one in your inventory.
    private static Flashlight Mine()
    {
        Flashlight best = null;
        int bestScore = int.MaxValue;
        foreach (var i in CarryItem.All)
        {
            if (i == null || i.Kind != ItemKind.Flashlight || !i.InMyInventory) continue;
            var f = i.GetComponent<Flashlight>();
            if (f == null) continue;
            int score = i.State == ItemState.Carried ? -1 : i.Slot;
            if (score < bestScore) { best = f; bestScore = score; }
        }
        return best;
    }

    private void Update()
    {
        if (!IsSpawned || !item.InMyInventory || PauseMenu.Blocked || !toggle.WasPressedThisFrame()) return;
        if (Mine() == this) ToggleRpc();
    }

    private void LateUpdate()
    {
        // Point where the holder looks (the item itself only turns with the player's body).
        if (beam == null) return;
        beam.transform.localPosition = beamLocal;
        if (!IsSpawned || !item.Owned) { beam.transform.localRotation = Quaternion.identity; return; }
        var cam = item.InMyInventory ? Camera.main : null;
        if (cam != null)
        {
            beam.transform.rotation = cam.transform.rotation;
            // Put away: the light comes from just in front of your eyes, not from the hand.
            if (item.State == ItemState.Pocketed) beam.transform.position = cam.transform.position + cam.transform.forward * 0.25f - cam.transform.up * 0.05f;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ToggleRpc(RpcParams rpcParams = default)
    {
        if (item.InInventoryOf(rpcParams.Receive.SenderClientId))
            on.Value = !on.Value;
    }
}
