using UnityEngine;
using UnityEngine.InputSystem;

// Local player only. Snaps the player into a van seat, reads the driving controls
// when it's the driver seat, and gets out with the interact key.
public class PlayerSeating : MonoBehaviour
{
    public static PlayerSeating Local { get; private set; }

    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private CharacterController controller;
    [Tooltip("Inputs are sent to the host this many times per second.")]
    [SerializeField] private float sendRate = 30f;
    [Tooltip("HUD label shown while the driver holds the clutch.")]
    [SerializeField] private GameObject clutchIndicator;
    [Tooltip("Only visible while you're in the driver seat. Put any driving UI under it.")]
    [SerializeField] private GameObject driverHud;
    [Tooltip("On-screen cursor used in the controller's chair.")]
    [SerializeField] private ScreenCursor screenCursor;
    [SerializeField] private PlayerLook look;

    private float seatYaw;   // seat facing relative to the van

    private VanSeat seat;
    private float seatedAt;
    private Quaternion lastSeatRotation;
    private float nextSend;

    private InputAction interact, throttle, brake, steer, clutch, handbrake, start, reverse, neutral;
    private InputAction[] gears;
    private InputActionMap vehicleMap;

    public bool IsSeated => seat != null;
    // Which way the body faces relative to the van while seated (seat facing + head turn).
    public float SeatLocalYaw { get; private set; }
    public VanSeat Seat => seat;

    // You can only climb out once your door is open (and not in the same instant you sat down).
    public bool CanExit => seat != null && seat.CanExit && Time.time - seatedAt > 0.3f;

    public void GetOut()
    {
        if (!CanExit)
            return;
        if (seat.IsDriver)
            SendDriving(default, force: true);
        exitToRoom = false;
        seat.Leave();
    }

    // Cab seats (driver / passenger) can step back into the van's room instead of outside,
    // even with the door shut.
    public bool CanGoToRoom => seat != null && seat.RoomPoint != null && Time.time - seatedAt > 0.3f;

    public void GoToRoom()
    {
        if (!CanGoToRoom)
            return;
        if (seat.IsDriver)
            SendDriving(default, force: true);
        exitToRoom = true;
        seat.Leave();
    }

    private bool exitToRoom;

    private void Awake()
    {
        interact = inputActions.FindAction("Player/Interact", true);
        vehicleMap = inputActions.FindActionMap("Vehicle", true);
        throttle = vehicleMap.FindAction("Throttle", true);
        brake = vehicleMap.FindAction("Brake", true);
        steer = vehicleMap.FindAction("Steer", true);
        clutch = vehicleMap.FindAction("Clutch", true);
        handbrake = vehicleMap.FindAction("Handbrake", true);
        start = vehicleMap.FindAction("StartEngine", true);
        reverse = vehicleMap.FindAction("GearReverse", true);
        neutral = vehicleMap.FindAction("GearNeutral", true);
        gears = new InputAction[5];
        for (int i = 0; i < 5; i++)
            gears[i] = vehicleMap.FindAction("Gear" + (i + 1), true);
    }

    private void OnEnable() => Local = this;

    private void OnDisable()
    {
        if (Local == this)
            Local = null;
    }

    public void EnterSeat(VanSeat newSeat)
    {
        seat = newSeat;
        seatedAt = Time.time;
        movement.StandUpNow();   // crouching when you sat down would put your head inside the seat
        controller.enabled = false;
        movement.enabled = false;

        // Sit facing the way the seat faces; from now on the body turns, pitches and rolls with the van.
        var van = seat.Van.transform;
        seatYaw = (Quaternion.Inverse(van.rotation) * seat.SitPoint.rotation).eulerAngles.y;
        var basis = SeatBasis();
        transform.rotation = basis;
        lastSeatRotation = basis;
        SeatLocalYaw = seatYaw;
        SnapToSeat();

        if (seat.IsDriver)
            vehicleMap.Enable();
        if (driverHud != null)
            driverHud.SetActive(seat.IsDriver);

        if (seat.UsesScreen)
        {
            if (seat.LookTarget != null && look != null)
                look.AimPitchAt(seat.LookTarget.position);
            if (screenCursor != null)
                screenCursor.Show();
        }
    }

    // The seat's facing, following the van's full rotation.
    private Quaternion SeatBasis() => seat.Van.transform.rotation * Quaternion.Euler(0f, seatYaw, 0f);

    public void ExitSeat(VanSeat oldSeat)
    {
        if (seat != oldSeat)
            return;

        if (seat.IsDriver)
            vehicleMap.Disable();
        ShowClutch(false);
        if (driverHud != null)
            driverHud.SetActive(false);
        if (screenCursor != null)
            screenCursor.Hide();

        var exit = exitToRoom && seat.RoomPoint != null ? seat.RoomPoint.position
                 : seat.ExitPoint != null ? seat.ExitPoint.position : seat.SitPoint.position;
        exitToRoom = false;
        // Land on whatever is under the exit spot (the road outside, the van floor inside).
        if (Physics.Raycast(exit + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(transform))
            exit = hit.point;
        seat = null;
        transform.position = exit;
        // Stand back up straight, keep the direction you were facing.
        var flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (flat.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
        controller.enabled = true;
        movement.enabled = true;
    }

    private void LateUpdate()
    {
        if (seat == null)
            return;

        // Move with the cab: keep the head turn the player added (relative to the seat),
        // but take the van's full rotation so the dashboard doesn't slide around when it tilts.
        var basis = SeatBasis();
        float lookYaw = Mathf.DeltaAngle(0f, (Quaternion.Inverse(lastSeatRotation) * transform.rotation).eulerAngles.y);
        if (seat.MaxLookYaw > 0f)
            lookYaw = Mathf.Clamp(lookYaw, -seat.MaxLookYaw, seat.MaxLookYaw);   // can't turn your head past this
        transform.rotation = basis * Quaternion.Euler(0f, lookYaw, 0f);
        lastSeatRotation = basis;
        SeatLocalYaw = seatYaw + lookYaw;
        SnapToSeat();

        if (PauseMenu.IsOpen)
        {
            if (seat.IsDriver) SendDriving(default, force: true);
            ShowClutch(false);
            return;
        }

        if (seat.IsDriver)
            Drive();
    }

    private void SnapToSeat()
    {
        transform.position = seat.SitPoint.position - seat.Van.transform.up * seat.FeetBelowSitPoint;
    }

    private void Drive()
    {
        // The van's controls get switched off when a new map loads: keep them on while driving.
        // (They're value-type actions, so a key that's still held down counts straight away.)
        if (!vehicleMap.enabled) vehicleMap.Enable();
        for (int i = 0; i < gears.Length; i++)
        {
            if (gears[i].WasPressedThisFrame())
                seat.RequestGearRpc(VanController.Neutral + 1 + i);
        }
        if (reverse.WasPressedThisFrame()) seat.RequestGearRpc(VanController.Reverse);
        if (neutral.WasPressedThisFrame()) seat.RequestGearRpc(VanController.Neutral);
        if (start.WasPressedThisFrame()) seat.RequestStartRpc();

        var input = new DriverInput
        {
            Throttle = throttle.ReadValue<float>(),
            Brake = brake.ReadValue<float>(),
            Steer = steer.ReadValue<float>(),
            Clutch = clutch.ReadValue<float>(),
            Handbrake = handbrake.IsPressed(),
        };
        SendDriving(input, force: false);
        ShowClutch(input.Clutch > 0.5f);
    }

    private void ShowClutch(bool show)
    {
        if (clutchIndicator != null && clutchIndicator.activeSelf != show)
            clutchIndicator.SetActive(show);
    }

    private void SendDriving(DriverInput input, bool force)
    {
        if (!force && Time.unscaledTime < nextSend)
            return;
        nextSend = Time.unscaledTime + 1f / sendRate;
        seat.SendInputRpc(input);
    }
}
