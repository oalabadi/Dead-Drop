using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private InputActionAsset inputActions;

    [Header("Speed")]
    [SerializeField] private float walkSpeed = 3.2f;
    [SerializeField] private float sprintSpeed = 5.5f;
    [SerializeField] private float crouchSpeed = 1.6f;
    [SerializeField] private float acceleration = 14f;
    [SerializeField] private float airControl = 0.3f;

    [Header("Jump and gravity")]
    [SerializeField] private float jumpHeight = 0.9f;
    [SerializeField] private float gravity = -20f;

    [Header("Crouch")]
    [SerializeField] private float standingHeight = 1.5f;
    [SerializeField] private float crouchHeight = 1.0f;
    [SerializeField] private float crouchTransitionSpeed = 8f;
    [SerializeField] private Transform cameraRoot;
    [Tooltip("How far the eyes drop / move forward when fully crouched (matches the crouch pose, so you don't see inside your own shirt).")]
    [SerializeField] private float crouchCameraDrop = 0.29f;
    [SerializeField] private float crouchCameraForward = 0.19f;

    private CharacterController controller;
    private InputAction moveAction;
    private InputAction jumpAction;
    private InputAction sprintAction;
    private InputAction crouchAction;

    private PlayerStamina stamina;
    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private float standingCameraHeight, standingCameraZ;
    private bool isCrouching;

    public bool IsGrounded => controller.isGrounded;
    public bool IsCrouching => isCrouching;
    public bool IsSprinting { get; private set; }
    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        var map = inputActions.FindActionMap("Player", true);
        moveAction = map.FindAction("Move", true);
        jumpAction = map.FindAction("Jump", true);
        sprintAction = map.FindAction("Sprint", true);
        crouchAction = map.FindAction("Crouch", true);

        if (cameraRoot != null)
        {
            standingCameraHeight = cameraRoot.localPosition.y;
            standingCameraZ = cameraRoot.localPosition.z;
        }
    }

    // The input asset is shared by every player object in the scene, so it is only ever
    // switched on here. Remote players simply have this script disabled.
    private void OnEnable() => inputActions.FindActionMap("Player", true).Enable();

    private void Update()
    {
        UpdateCrouch();
        PushOutOfOverlaps();
        UpdateHorizontal();
        UpdateVertical();

        var motion = (horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime;
        controller.Move(motion);
    }

    private void UpdateHorizontal()
    {
        Vector2 input = (PauseMenu.Blocked || DayScreens.SummaryVisible) ? Vector2.zero : moveAction.ReadValue<Vector2>();
        Vector3 wishDir = transform.right * input.x + transform.forward * input.y;
        if (wishDir.sqrMagnitude > 1f)
            wishDir.Normalize();

        if (stamina == null) stamina = GetComponent<PlayerStamina>();
        IsSprinting = sprintAction.IsPressed() && !isCrouching && input.y > 0.1f && (stamina == null || stamina.CanSprint);
        float speed = isCrouching ? crouchSpeed : IsSprinting ? sprintSpeed * UpgradeManager.SprintMultiplier : walkSpeed;

        float accel = controller.isGrounded ? acceleration : acceleration * airControl;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, wishDir * speed, accel * speed * Time.deltaTime);
    }

    private void UpdateVertical()
    {
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // keeps the controller pressed onto slopes and steps

        if (controller.isGrounded && jumpAction.WasPressedThisFrame() && !isCrouching && !PauseMenu.Blocked && !DayScreens.SummaryVisible)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * Time.deltaTime;
    }

    private void UpdateCrouch()
    {
        bool wantsCrouch = crouchAction.IsPressed() && !PauseMenu.Blocked;
        if (wantsCrouch)
            isCrouching = true;
        else if (isCrouching && HasHeadroom())
            isCrouching = false;

        float targetHeight = isCrouching ? crouchHeight : standingHeight;
        float height = Mathf.MoveTowards(controller.height, targetHeight, crouchTransitionSpeed * Time.deltaTime);
        controller.height = height;
        controller.center = new Vector3(0f, height * 0.5f, 0f);

        if (cameraRoot != null)
        {
            var camPos = cameraRoot.localPosition;
            float crouched = Mathf.Clamp01((standingHeight - height) / Mathf.Max(0.01f, standingHeight - crouchHeight));
            camPos.y = standingCameraHeight - crouched * crouchCameraDrop;
            camPos.z = standingCameraZ + crouched * crouchCameraForward;
            cameraRoot.localPosition = camPos;
        }
    }

    // A door swinging shut on you, or a box landing where you stand, ends up inside your body.
    // The CharacterController would fix that by popping you up on top of it (onto the van roof...),
    // so first slide out sideways. Floors and steps you stand on are left alone.
    private readonly Collider[] overlaps = new Collider[16];

    private void PushOutOfOverlaps()
    {
        if (probe == null)
        {
            var go = new GameObject("Overlap Probe");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            probe = go.AddComponent<CapsuleCollider>();
            probe.isTrigger = true;
        }
        float r = controller.radius, h = Mathf.Max(controller.height, r * 2f);
        probe.radius = r;
        probe.height = h;
        probe.center = controller.center;

        Vector3 c = transform.position + controller.center;
        Vector3 half = Vector3.up * (h * 0.5f - r);
        int n = Physics.OverlapCapsuleNonAlloc(c + half, c - half, r - 0.01f, overlaps, ~0, QueryTriggerInteraction.Ignore);

        Vector3 push = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            var other = overlaps[i];
            if (other == controller || other.transform.IsChildOf(transform))
                continue;
            // other players: walk right through each other
            if (other is CharacterController || other.gameObject.layer == gameObject.layer)
                continue;
            if (!Physics.ComputePenetration(probe, probe.transform.position, probe.transform.rotation,
                                            other, other.transform.position, other.transform.rotation, out var dir, out float dist))
                continue;

            bool isItem = other.attachedRigidbody != null && other.attachedRigidbody.GetComponent<CarryItem>() != null;
            if (!isItem && dir.y > 0.6f)
                continue;   // standing on it

            var flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude < 1e-4f)
                flat = -transform.forward;   // straight on top of us: step back
            push += flat.normalized * (dist + 0.01f);
        }

        if (push == Vector3.zero)
            return;
        transform.position += Vector3.ClampMagnitude(push, 0.6f);
        Physics.SyncTransforms();
    }

    private CapsuleCollider probe;

    // Stand straight up right now (used when sitting down, so a crouched view doesn't end up inside the seat).
    public void StandUpNow()
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        isCrouching = false;
        controller.height = standingHeight;
        controller.center = new Vector3(0f, standingHeight * 0.5f, 0f);
        if (cameraRoot != null)
        {
            var camPos = cameraRoot.localPosition;
            camPos.y = standingCameraHeight;
            camPos.z = standingCameraZ;
            cameraRoot.localPosition = camPos;
        }
    }

    private bool HasHeadroom()
    {
        float radius = controller.radius * 0.95f;
        Vector3 bottom = transform.position + Vector3.up * (radius + 0.05f);
        Vector3 top = transform.position + Vector3.up * (standingHeight - radius);
        return !Physics.CheckCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore)
               || OnlyHitsSelf(bottom, top, radius);
    }

    private bool OnlyHitsSelf(Vector3 bottom, Vector3 top, float radius)
    {
        foreach (var hit in Physics.OverlapCapsule(bottom, top, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit != controller && !hit.transform.IsChildOf(transform))
                return false;
        }
        return true;
    }
}
