using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// The player's 3 inventory slots (flashlight, maps, weapons, food, ammo). Keys 1/2/3 or the
// mouse wheel pick the slot whose item is in your hands; the others ride along hidden.
// Holding something big (a box) puts the small item away until your hands are free again.
// The host keeps every item's state in line with the selected slot.
public class PlayerInventory : NetworkBehaviour
{
    public static PlayerInventory Local { get; private set; }

    [Tooltip("Seconds between slot changes from the mouse wheel, so one flick moves one slot.")]
    [SerializeField] private float scrollDelay = 0.18f;
    [Tooltip("Icons per item kind, in ItemKind order from Flashlight (Flashlight, Pistol, Food, Ammo, Axe, Shovel, Map).")]
    [SerializeField] private Sprite[] icons;
    [SerializeField] private Sprite magIcon;

    private readonly NetworkVariable<byte> active = new NetworkVariable<byte>(0);
    private InputAction slot1, slot2, slot3, scroll;
    private float nextScroll;

    public int Active => active.Value;

    public Sprite IconFor(CarryItem item)
    {
        if (item == null) return null;
        if (item.Kind == ItemKind.Ammo && magIcon != null && item.TryGetComponent<AmmoBox>(out var box) && box.IsMag) return magIcon;
        int i = (int)item.Kind - (int)ItemKind.Flashlight;
        return icons != null && i >= 0 && i < icons.Length ? icons[i] : null;
    }

    public static PlayerInventory Of(ulong clientId)
    {
        var p = PlayerHealth.PlayerOf(clientId);
        return p != null ? p.GetComponent<PlayerInventory>() : null;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return;
        Local = this;
        slot1 = GameInput.Find("Player/Slot1");
        slot2 = GameInput.Find("Player/Slot2");
        slot3 = GameInput.Find("Player/Slot3");
        scroll = new InputAction("SlotScroll", InputActionType.Value, "<Mouse>/scroll/y");
        scroll.Enable();
        InventoryUI.Create(this);
        CompassUI.Create(transform);
        PingUI.Create(transform);
    }

    public override void OnNetworkDespawn()
    {
        if (Local == this) Local = null;
        scroll?.Dispose();
        slot1 = slot2 = slot3 = scroll = null;
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) Reconcile();
        if (IsOwner) ReadInput();
    }

    private void ReadInput()
    {
        if (slot1 == null || PauseMenu.Blocked || ScreenCursor.IsActive || DayScreens.SummaryVisible) return;
        if (PlayerHealth.Local != null && PlayerHealth.Local.IsDead) return;
        bool driving = PlayerSeating.Local != null && PlayerSeating.Local.IsSeated && PlayerSeating.Local.Seat.IsDriver;
        if (driving) return;   // 1/2/3 shift gears there
        if (slot1.WasPressedThisFrame()) Select(0);
        else if (slot2.WasPressedThisFrame()) Select(1);
        else if (slot3.WasPressedThisFrame()) Select(2);
        else
        {
            float s = scroll.ReadValue<float>();
            if (Mathf.Abs(s) > 0.01f && Time.unscaledTime >= nextScroll && !GearShifter.IsGrabbing)
            {
                nextScroll = Time.unscaledTime + scrollDelay;
                // Wheel up = previous slot, down = next.
                Select((active.Value + (s > 0f ? CarryItem.Slots - 1 : 1)) % CarryItem.Slots);
            }
        }
    }

    public void Select(int index)
    {
        if (index == active.Value || !IsSpawned) return;
        // A map can't come out in the driver's seat (someone else navigates).
        var item = CarryItem.InSlot(OwnerClientId, index);
        if (item != null && item.Kind == ItemKind.Map && DriverWithCrew(OwnerClientId))
        {
            InventoryUI.Flash("You cannot use maps while driving");
            return;
        }
        SelectRpc((byte)index);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SelectRpc(byte index)
    {
        var item = CarryItem.InSlot(OwnerClientId, index);
        if (item != null && item.Kind == ItemKind.Map && DriverWithCrew(OwnerClientId)) return;
        ServerSelect(index);
    }

    public void ServerSelect(int index)
    {
        if (!IsServer || index < 0 || index >= CarryItem.Slots) return;
        active.Value = (byte)index;
        Reconcile();
    }

    private static bool DriverWithCrew(ulong clientId)
    {
        if (PlayerHealth.All.Count < 2) return false;
        foreach (var seat in FindObjectsByType<VanSeat>(FindObjectsSortMode.None))
            if (seat.IsDriver && seat.Occupant == clientId) return true;
        return false;
    }

    // Host: the selected slot's item is in the hands (unless they hold something big), the rest are put away.
    private void Reconcile()
    {
        ulong me = OwnerClientId;
        bool handsBusy = CarryItem.HandsBusy(me);
        foreach (var item in CarryItem.All)
        {
            if (item == null || !item.InInventoryOf(me)) continue;
            item.SetInHand(!handsBusy && item.Slot == active.Value);
        }
    }
}
