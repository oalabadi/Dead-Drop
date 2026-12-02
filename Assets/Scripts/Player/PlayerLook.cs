using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class PlayerLook : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Transform cameraRoot;

    [Header("Sensitivity")]
    [SerializeField] private float mouseSensitivity = 0.12f;
    [SerializeField] private float gamepadSensitivity = 160f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;

    [Header("Zoom (hold right click)")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float zoomFov = 45f;
    [SerializeField] private float zoomSpeed = 10f;
    [Tooltip("Look slows down while zoomed so aiming feels the same.")]
    [SerializeField] private bool scaleSensitivityWithZoom = true;

    [Header("Gear stick sway")]
    [Tooltip("How much the view follows the mouse while you hold the gear stick (fraction of normal look).")]
    [SerializeField] private float swayAmount = 0.08f;
    [Tooltip("Max sway in degrees.")]
    [SerializeField] private float swayMax = 2.5f;
    [SerializeField] private float swayReturn = 6f;

    [Header("First person")]
    [Tooltip("Hidden from your own camera but still cast shadows (head, hair, ears...).")]
    [SerializeField] private Renderer[] hideFromOwnCamera;

    // Added on top of the field of view (RideFeel widens it a bit at speed).
    public static float ExtraFov { get; set; }

    private InputAction lookAction;
    private float pitch;
    private float normalFov;
    private Vector2 sway;   // x = yaw, y = pitch, degrees

    private void Awake()
    {
        lookAction = inputActions.FindActionMap("Player", true).FindAction("Look", true);

        if (playerCamera == null)
            playerCamera = cameraRoot.GetComponentInChildren<Camera>(true);

        normalFov = GameSettings.Fov;
        playerCamera.fieldOfView = normalFov;
        GameSettings.Changed += OnSettingsChanged;
    }

    private void OnDestroy() => GameSettings.Changed -= OnSettingsChanged;

    private void OnSettingsChanged() => normalFov = GameSettings.Fov;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        foreach (var r in hideFromOwnCamera)
        {
            if (r != null)
                r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }
    }

    private void Update()
    {
        bool menuOpen = PauseMenu.Blocked || DayScreens.SummaryVisible;

        UpdateZoom(!menuOpen && IsZoomHeld());

        Vector2 look = Vector2.zero;
        if (!menuOpen)
        {
            look = lookAction.ReadValue<Vector2>();
            bool fromMouse = lookAction.activeControl != null && lookAction.activeControl.device is Mouse;
            look *= (fromMouse ? mouseSensitivity : gamepadSensitivity * Time.deltaTime) * GameSettings.Sensitivity;

            if (scaleSensitivityWithZoom)
                look *= playerCamera.fieldOfView / normalFov;
        }

        if (GearShifter.IsGrabbing || ScreenCursor.IsActive)
        {
            // The mouse is working the gear stick / computer cursor: the head only follows the hand a tiny bit.
            sway.x = Mathf.Clamp(sway.x + look.x * swayAmount, -swayMax, swayMax);
            sway.y = Mathf.Clamp(sway.y - look.y * swayAmount, -swayMax, swayMax);
        }
        else
        {
            sway = Vector2.Lerp(sway, Vector2.zero, swayReturn * Time.deltaTime);
            if (!menuOpen)
            {
                // Seated: only the head turns (the body stays facing the seat's way).
                var seat = PlayerSeating.Local != null && PlayerSeating.Local.IsSeated ? PlayerSeating.Local.Seat : null;
                if (seat != null)
                {
                    float max = seat.MaxLookYaw > 0f ? seat.MaxLookYaw : 170f;
                    HeadYaw = Mathf.Clamp(HeadYaw + look.x, -max, max);
                }
                else
                    transform.Rotate(0f, look.x, 0f, Space.Self);
                pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);
            }
        }

        // Got up: the body turns to where the head was looking.
        bool seatedNow = PlayerSeating.Local != null && PlayerSeating.Local.IsSeated;
        if (!seatedNow && HeadYaw != 0f)
        {
            transform.Rotate(0f, HeadYaw, 0f, Space.Self);
            HeadYaw = 0f;
        }

        cameraRoot.localRotation = Quaternion.Euler(pitch + sway.y, HeadYaw + sway.x, 0f);
    }

    // Seated head turn (degrees, relative to the body) and the view's pitch, for the head bone.
    public float HeadYaw { get; private set; }
    public float Pitch => pitch;

    // Tilts the view up/down so the camera looks at a point (used when sitting at the computer).
    public void AimPitchAt(Vector3 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint) - transform.InverseTransformPoint(cameraRoot.position);
        float angle = -Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
        pitch = Mathf.Clamp(angle, minPitch, maxPitch);
        sway = Vector2.zero;
    }

    private static bool IsZoomHeld()
    {
        // Holding a map: right mouse reads it instead of zooming.
        var carried = ItemCarrier.Local != null ? ItemCarrier.Local.Carried : null;
        if (carried != null && carried.Kind == ItemKind.Map) return false;
        if (PlayerInteractor.RightClickTarget) return false;   // right click is for the thing you look at
        if (GameInput.Find("Player/Aim").IsPressed())
            return true;
        return Gamepad.current != null && Gamepad.current.leftTrigger.isPressed;
    }

    private void UpdateZoom(bool zooming)
    {
        float target = (zooming ? zoomFov : normalFov) + ExtraFov;
        playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, target, zoomSpeed * Time.unscaledDeltaTime);
    }
}
