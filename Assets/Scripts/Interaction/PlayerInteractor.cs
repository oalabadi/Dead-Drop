using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// Goes on the player. Looks through the camera, finds an Interactable,
// shows "[E] TEXT" and calls it when the interact key is pressed.
// While sitting in the van you can still use things around you (like the door);
// once your seat's door is open and you're not looking at anything, it offers "[E] GET OUT".
[DefaultExecutionOrder(200)]   // run after the seat has placed the player (and camera) this frame
public class PlayerInteractor : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float reach = 2.2f;
    [SerializeField] private LayerMask interactMask = ~0;
    [SerializeField] private string getOutText = "GET OUT";
    [SerializeField] private string placeText = "PLACE";
    [SerializeField] private string dropText = "DROP";

    [Header("UI")]
    [Tooltip("Text in the middle of the screen that shows the prompt.")]
    [SerializeField] private TMP_Text promptLabel;

    private InputAction interactAction, dropAction;
    private Interactable current;

    public Interactable Current => current;
    // Looking at something used with right click (so right click doesn't also zoom / read the map).
    public static bool RightClickTarget { get; private set; }

    private void Awake()
    {
        interactAction = inputActions.FindActionMap("Player", true).FindAction("Interact", true);
        dropAction = inputActions.FindAction("Player/Drop", true);
        SetPrompt(null);
    }

    private void OnEnable() => interactAction?.Enable();

    private void LateUpdate()
    {
        var seating = PlayerSeating.Local;
        bool seated = seating != null && seating.IsSeated;
        var carrier = ItemCarrier.Local;
        bool carrying = carrier != null && carrier.IsCarrying;

        // On the computer the mouse drives the screen cursor, so nothing is aimed at with the crosshair.
        current = PauseMenu.Blocked || GearShifter.IsGrabbing || ScreenCursor.IsActive ? null : FindTarget(seated ? seating : null, carrying);

        // With 2+ players, whoever holds the map can't take the wheel (someone else navigates).
        bool mapBlocksDriving = false;
        if (current != null && carrying && carrier.Carried.Kind == ItemKind.Map && PlayerHealth.All.Count >= 2
            && current.TryGetComponent<VanSeat>(out var wantedSeat) && wantedSeat.IsDriver)
        {
            mapBlocksDriving = true;
            current = null;
        }

        // Driver / passenger looking back into the van: go into the room instead of outside.
        bool canGoToRoom = seated && current == null && !PauseMenu.Blocked && seating.CanGoToRoom && LookingIntoRoom(seating);
        bool canGetOut = seated && current == null && !PauseMenu.Blocked && !canGoToRoom && seating.CanExit;
        // Looking at something to pick up: that wins over putting the held item on a shelf.
        var targetItem = current != null ? current.GetComponent<CarryItem>() : null;
        bool canPlace = carrying && !PauseMenu.Blocked && carrier.CanPlace && targetItem == null;

        // Gun in hand + ammo box in sight: load straight from the box.
        var heldGun = carrying ? carrier.Carried.GetComponent<Pistol>() : null;
        var targetAmmo = targetItem != null ? targetItem.GetComponent<AmmoBox>() : null;
        bool insertAmmo = heldGun != null && targetAmmo != null;
        bool secondFlashlight = targetItem != null && targetItem.Kind == ItemKind.Flashlight && Unity.Netcode.NetworkManager.Singleton != null
                                && CarryItem.HasKind(Unity.Netcode.NetworkManager.Singleton.LocalClientId, ItemKind.Flashlight);
        bool inventoryFull = secondFlashlight || (targetItem != null && targetItem.Pocketable && !insertAmmo && !HasRoomFor(targetItem));

        string prompt;
        if (MapPaper.LocalReading) prompt = null;   // nothing over the map while reading it
        else if (mapBlocksDriving) prompt = "<color=#FF6A5A>" + mapDrivingText + "</color>";
        else if (insertAmmo) prompt = heldGun.Full ? "<color=#BBBBBB>GUN IS FULL</color>" : WithKey(interactAction, "INSERT AMMO");
        else if (inventoryFull) prompt = "<color=#BBBBBB>" + (secondFlashlight ? "You're already holding a flashlight" : "INVENTORY FULL") + "</color>";
        else if (canPlace) prompt = WithKey(interactAction, placeText);
        else if (carrying && !PauseMenu.Blocked && carrier.AimingAtShelf) prompt = null;   // no room: the red ghost says it
        else if (current != null && current.RightClick) prompt = "[" + GameInput.Key("Player/Aim") + "] " + current.PromptText;
        else if (current != null) prompt = WithKey(interactAction, current.PromptText);
        else if (canGoToRoom) prompt = WithKey(interactAction, roomText);
        else if (canGetOut) prompt = WithKey(interactAction, getOutText);
        else if (carrying && !PauseMenu.Blocked && carrier.CanUnpack) prompt = WithKey(interactAction, carrier.UnpackText) + "    " + WithKey(dropAction, dropText);
        else if (carrying && !PauseMenu.Blocked) prompt = WithKey(dropAction, dropText);
        else prompt = null;
        string hint = carrying && !PauseMenu.Blocked && !MapPaper.LocalReading ? carrier.HeldHint : null;
        if (!string.IsNullOrEmpty(hint)) prompt = string.IsNullOrEmpty(prompt) ? hint : prompt + "\n<size=80%>" + hint + "</size>";
        SetPrompt(prompt);

        // Hold-to-use things (taking the engine out...): a circle fills while the key is held.
        // Right-click things (the drop sign): only the right mouse button uses them.
        RightClickTarget = current != null && current.RightClick && !PauseMenu.Blocked;
        if (RightClickTarget)
        {
            ShowHold(0f);
            if (GameInput.Find("Player/Aim").WasPressedThisFrame()) current.Interact();
            return;
        }

        if (current != null && current.HoldTime > 0f && !canPlace && !PauseMenu.Blocked)
        {
            if (interactAction.IsPressed() && holdTarget == current)
                holdProgress += Time.deltaTime / current.HoldTime;
            else if (interactAction.WasPressedThisFrame())
            {
                holdTarget = current;
                holdProgress = 0f;
            }
            else
            {
                holdTarget = null;
                holdProgress = 0f;
            }
            if (holdTarget != null && holdProgress >= 1f)
            {
                holdTarget = null;
                holdProgress = 0f;
                current.Interact();
            }
            ShowHold(holdTarget != null ? holdProgress : 0f);
            return;
        }
        holdTarget = null;
        holdProgress = 0f;
        ShowHold(0f);

        if (!interactAction.WasPressedThisFrame() || PauseMenu.Blocked)
            return;

        if (insertAmmo)
        {
            if (!heldGun.Full) heldGun.InsertFrom(targetAmmo);
        }
        else if (inventoryFull) { }
        else if (canGoToRoom)
            seating.GoToRoom();
        else if (canPlace)
            carrier.TryPlace();
        else if (current != null)
            current.Interact();
        else if (canGetOut)
            seating.GetOut();
        else if (carrying && carrier.CanUnpack)
            carrier.Unpack();
    }

    [SerializeField] private string roomText = "GO TO THE ROOM";
    [SerializeField] private string mapDrivingText = "You cannot use maps while driving";

    private Interactable holdTarget;
    private float holdProgress;
    private UnityEngine.UI.Image holdRing;

    private bool LookingIntoRoom(PlayerSeating seating)
    {
        var van = seating.Seat.Van;
        if (van == null || playerCamera == null) return false;
        // Looking back, or across the cab away from your own door (towards the room's doorway).
        var dir = van.transform.InverseTransformDirection(playerCamera.transform.forward);
        float side = Mathf.Sign(van.transform.InverseTransformPoint(seating.Seat.SitPoint.position).x);
        return dir.z < -0.2f || dir.x * side < -0.6f;
    }

    private void ShowHold(float progress)
    {
        if (holdRing == null)
        {
            if (progress <= 0f || promptLabel == null) return;
            holdRing = MakeRing(promptLabel.canvas.transform);
        }
        bool show = progress > 0f;
        if (holdRing.gameObject.activeSelf != show) holdRing.gameObject.SetActive(show);
        holdRing.fillAmount = Mathf.Clamp01(progress);
    }

    // A ring in the middle of the screen that fills clockwise.
    private static UnityEngine.UI.Image MakeRing(Transform canvas)
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                float a = Mathf.Clamp01((d - 0.72f) * 20f) * Mathf.Clamp01((0.98f - d) * 20f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        var go = new GameObject("Hold Ring", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        go.transform.SetParent(canvas, false);
        var img = go.GetComponent<UnityEngine.UI.Image>();
        img.sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        img.type = UnityEngine.UI.Image.Type.Filled;
        img.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
        img.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
        img.fillClockwise = true;
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0.9f);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(64, 64);
        r.anchoredPosition = Vector2.zero;
        return img;
    }

    private Interactable FindTarget(PlayerSeating seating, bool carrying)
    {
        if (playerCamera == null)
            return null;

        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        var van = seating != null ? seating.Seat.Van : (VanRider.Local != null ? VanRider.Local.Van : null);
        if (van != null)
            ray = van.ToPhysicsRay(ray);   // the van's colliders are where it physically is

        var carrier0 = ItemCarrier.Local;
        var hits = Physics.RaycastAll(ray, reach, interactMask, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform))
                continue; // ignore our own body

            var target = hit.collider.GetComponentInParent<Interactable>();
            // Already sitting: other seats don't offer SIT (get out first).
            if (target != null && seating != null && target.GetComponent<VanSeat>() != null)
                target = null;
            // Both hands full (a box...): no picking anything else up. A small item in your hand is
            // fine: it goes into the inventory. (Seats are fine: you can sit down holding something.)
            if (target != null && carrying && !carrier0.Carried.Pocketable && target.GetComponent<CarryItem>() != null)
                target = null;
            // A box with another box stacked on it can't be taken out.
            if (target != null && target.TryGetComponent<CarryItem>(out var item) && item.IsCovered)
                target = null;
            // Some things only work with the right item in your hands (fuel cap needs a fuel can).
            if (target != null && !target.IsUsableNow)
                target = null;
            if (target != null && target.CanInteract)
                return target;

            if (!hit.collider.isTrigger)
                return null; // something solid is in the way
        }
        return null;
    }

    // A free slot, or (ammo) a box in the inventory it can top up.
    private static bool HasRoomFor(CarryItem item)
    {
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null) return true;
        ulong me = nm.LocalClientId;
        if (CarryItem.FreeSlot(me, -1) >= 0) return true;
        if (item.Kind != ItemKind.Ammo) return false;
        foreach (var i in CarryItem.All)
            if (i != null && i.Kind == ItemKind.Ammo && i.InInventoryOf(me) && i.TryGetComponent<AmmoBox>(out var b) && b.Rounds < Pistol.Capacity)
                return true;
        return false;
    }

    private void SetPrompt(string text)
    {
        if (promptLabel == null)
            return;

        bool show = !string.IsNullOrEmpty(text);
        if (promptLabel.gameObject.activeSelf != show)
            promptLabel.gameObject.SetActive(show);

        if (show)
            promptLabel.text = text;
    }

    private static string WithKey(InputAction action, string text) => $"[{KeyName(action)}] {text}";

    private static string KeyName(InputAction action)
    {
        string key = action.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard&Mouse"), InputBinding.DisplayStringOptions.DontIncludeInteractions);
        return string.IsNullOrEmpty(key) ? "?" : key.ToUpperInvariant();
    }
}
