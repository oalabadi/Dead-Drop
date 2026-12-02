using UnityEngine;
using UnityEngine.InputSystem;

// The gear stick. The driver looks at the knob (it gets an outline), holds left click and drags
// the stick through the H gate:   1   3   5
//                                 |---N---|
//                                 2   4   R
// Reaching the end of a slot asks for that gear (needs the clutch, otherwise it grinds and won't go in).
// Everyone else just sees the stick sitting in whatever gear the van is in.
[DefaultExecutionOrder(200)]   // after the seat has placed the player (and camera) this frame
public class GearShifter : MonoBehaviour
{
    public static bool IsGrabbing { get; private set; }

    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private VanController van;
    [SerializeField] private VanSeat driverSeat;

    [Header("Stick")]
    [SerializeField] private Transform stick;
    [SerializeField] private Collider knobCollider;
    public Transform Knob => knobCollider != null ? knobCollider.transform : transform;
    [SerializeField] private GameObject knobOutline;

    [Header("Gate (where the stick sits for each position)")]
    [SerializeField] private Transform neutralPoint;
    [SerializeField] private Transform gear1Point;   // left column, forward
    [SerializeField] private Transform gear5Point;   // right column, forward

    [Header("Feel")]
    [SerializeField] private float reach = 1.3f;
    [Tooltip("How close (m) the crosshair has to be to the knob's centre.")]
    [SerializeField] private float aimTolerance = 0.07f;
    [SerializeField] private float mouseToGate = 0.006f;
    [SerializeField] private float followSpeed = 18f;
    [SerializeField] private float engageAt = 0.7f;    // how far into a slot before the gear goes in
    [Tooltip("How close (in columns, 0-0.5) you need to be for the knob to snap into a slot.")]
    [SerializeField] private float snapRange = 0.45f;
    [SerializeField] private float sideBoost = 1.6f;
    [SerializeField] private float middleRow = 0.2f;

    private InputAction grab, look;
    private Quaternion stickRest;
    private Vector3 restDirection;     // pivot -> neutral, in the stick parent's space
    private Vector3 columnStep, rowStep;

    private Vector2 gatePos;           // x: -1 / 0 / 1 = column, y: -1..1 (forward = +1)
    private Vector2 shownPos;
    private bool hovering;
    private float nextRequest;

    private void Awake()
    {
        grab = inputActions.FindAction("Player/Attack", true);
        look = inputActions.FindAction("Player/Look", true);

        stickRest = stick.localRotation;
        var parent = stick.parent;
        Vector3 pivot = stick.localPosition;
        Vector3 n = parent.InverseTransformPoint(neutralPoint.position);
        restDirection = (n - pivot).normalized;

        Vector3 g1 = parent.InverseTransformPoint(gear1Point.position);
        Vector3 g5 = parent.InverseTransformPoint(gear5Point.position);
        columnStep = (g5 - g1) * 0.5f;                         // N -> right column
        rowStep = ((g1 + g5) * 0.5f) - n;                      // N -> forward row

        if (knobOutline != null)
            knobOutline.SetActive(false);
    }

    private void LateUpdate()
    {
        bool isDriver = PlayerSeating.Local != null && PlayerSeating.Local.Seat == driverSeat && !PauseMenu.IsOpen;

        if (isDriver)
            UpdateDriver();
        else
            StopGrab();

        if (!IsGrabbingThis)
            gatePos = GearToGate(van.Gear);

        shownPos = Vector2.Lerp(shownPos, gatePos, followSpeed * Time.deltaTime);
        ApplyStick(shownPos);

        if (knobOutline != null)
            knobOutline.SetActive(isDriver && (hovering || IsGrabbingThis));
    }

    private bool IsGrabbingThis => IsGrabbing && grabbedByMe;
    private bool grabbedByMe;

    private void UpdateDriver()
    {
        var cam = Camera.main;
        hovering = false;
        if (cam != null && !IsGrabbingThis)
        {
            // The knob is tiny, so count anything within a few cm of the crosshair as "looking at it".
            var ray = van.ToPhysicsRay(new Ray(cam.transform.position, cam.transform.forward));
            Vector3 toKnob = knobCollider.bounds.center - ray.origin;
            float along = Vector3.Dot(toKnob, ray.direction);
            float offAxis = (toKnob - ray.direction * along).magnitude;
            hovering = along > 0f && along < reach && offAxis < aimTolerance;
        }

        if (!IsGrabbingThis && hovering && grab.WasPressedThisFrame())
        {
            IsGrabbing = grabbedByMe = true;
            gatePos = GearToGate(van.Gear);
        }

        if (!IsGrabbingThis)
            return;

        if (!grab.IsPressed())
        {
            // Let go in the middle and it drops back to neutral.
            if (Mathf.Abs(gatePos.y) < engageAt)
            {
                gatePos = Vector2.zero;
                Request(VanController.Neutral);
            }
            StopGrab();
            return;
        }

        MoveInGate(look.ReadValue<Vector2>() * mouseToGate);

        int wanted = Mathf.Abs(gatePos.y) >= engageAt ? GateToGear(gatePos) : VanController.Neutral;
        if (wanted != van.Gear)
            Request(wanted);
    }

    // Moves the knob along the H. The gate is magnetic: push roughly up/down anywhere
    // near a column and the knob snaps into it, so you don't have to line it up by hand.
    private void MoveInGate(Vector2 delta)
    {
        float column = Mathf.Clamp(Mathf.Round(gatePos.x), -1f, 1f);
        bool inMiddleRow = Mathf.Abs(gatePos.y) < middleRow;
        // At the far left/right there's nowhere else to go sideways, so any up/down counts.
        bool atEdge = Mathf.Abs(gatePos.x) > 0.99f && Mathf.Sign(delta.x) == Mathf.Sign(gatePos.x);
        bool pushingUpDown = Mathf.Abs(delta.y) > Mathf.Abs(delta.x) * 0.7f || (atEdge && Mathf.Abs(delta.y) > 0.001f);

        if (!inMiddleRow)
        {
            // In a slot: only up/down.
            gatePos.x = column;
            gatePos.y = Mathf.Clamp(gatePos.y + delta.y, -1f, 1f);
        }
        else if (pushingUpDown && Mathf.Abs(gatePos.x - column) < snapRange)
        {
            gatePos.x = column;
            gatePos.y = Mathf.Clamp(gatePos.y + delta.y, -1f, 1f);
        }
        else
        {
            // Sliding across the middle row; sideways is a bit faster so the outer slots (1/2, 5/R) are easy to reach.
            gatePos.x = Mathf.Clamp(gatePos.x + delta.x * sideBoost, -1f, 1f);
            gatePos.y = Mathf.MoveTowards(gatePos.y, 0f, Mathf.Abs(delta.x));
        }
    }

    private void Request(int gearIndex)
    {
        if (Time.unscaledTime < nextRequest)
            return;
        nextRequest = Time.unscaledTime + 0.25f;
        driverSeat.RequestGearRpc(gearIndex);
    }

    private void StopGrab()
    {
        if (grabbedByMe)
            IsGrabbing = false;
        grabbedByMe = false;
    }

    private void ApplyStick(Vector2 p)
    {
        var parent = stick.parent;
        Vector3 pivot = stick.localPosition;
        Vector3 target = parent.InverseTransformPoint(neutralPoint.position) + columnStep * p.x + rowStep * p.y;
        Vector3 dir = (target - pivot).normalized;
        stick.localRotation = Quaternion.FromToRotation(restDirection, dir) * stickRest;
    }

    private static Vector2 GearToGate(int gearIndex)
    {
        switch (gearIndex)
        {
            case 2: return new Vector2(-1f, 1f);    // 1
            case 3: return new Vector2(-1f, -1f);   // 2
            case 4: return new Vector2(0f, 1f);     // 3
            case 5: return new Vector2(0f, -1f);    // 4
            case 6: return new Vector2(1f, 1f);     // 5
            case 0: return new Vector2(1f, -1f);    // R
            default: return Vector2.zero;           // N
        }
    }

    private static int GateToGear(Vector2 p)
    {
        int column = Mathf.RoundToInt(p.x);
        bool forward = p.y > 0f;
        if (column < 0) return forward ? 2 : 3;
        if (column == 0) return forward ? 4 : 5;
        return forward ? 6 : VanController.Reverse;
    }
}
