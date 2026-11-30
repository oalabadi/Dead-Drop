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
        current = PauseMenu.IsOpen || GearShifter.IsGrabbing || ScreenCursor.IsActive ? null : FindTarget(seated ? seating : null, carrying);

        bool canGetOut = seated && current == null && !PauseMenu.IsOpen && seating.CanExit;
        bool canPlace = carrying && !PauseMenu.IsOpen && carrier.CanPlace;

        if (canPlace) SetPrompt(WithKey(interactAction, placeText));
        else if (carrying && !PauseMenu.IsOpen && carrier.AimingAtShelf) SetPrompt(null);   // no room: the red ghost says it
        else if (current != null) SetPrompt(WithKey(interactAction, current.PromptText));
        else if (canGetOut) SetPrompt(WithKey(interactAction, getOutText));
        else if (carrying && !PauseMenu.IsOpen && carrier.CanUnpack) SetPrompt(WithKey(interactAction, carrier.UnpackText) + "    " + WithKey(dropAction, dropText));
        else if (carrying && !PauseMenu.IsOpen) SetPrompt(WithKey(dropAction, dropText));
        else SetPrompt(null);

        if (!interactAction.WasPressedThisFrame() || PauseMenu.IsOpen)
            return;

        if (canPlace)
            carrier.TryPlace();
        else if (current != null)
            current.Interact();
        else if (canGetOut)
            seating.GetOut();
        else if (carrying && carrier.CanUnpack)
            carrier.Unpack();
    }

    private Interactable FindTarget(PlayerSeating seating, bool carrying)
    {
        if (playerCamera == null)
            return null;

        var ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        var van = seating != null ? seating.Seat.Van : (VanRider.Local != null ? VanRider.Local.Van : null);
        if (van != null)
            ray = van.ToPhysicsRay(ray);   // the van's colliders are where it physically is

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
            // Hands full: no sitting down, no picking up a second thing.
            if (target != null && carrying && (target.GetComponent<VanSeat>() != null || target.GetComponent<CarryItem>() != null))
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
