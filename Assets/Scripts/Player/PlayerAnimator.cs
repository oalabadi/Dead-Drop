using Unity.Netcode;
using UnityEngine;

// Drives the player's Animator on every machine: idle / walk / run from how fast the body moves
// (measured relative to the van when riding in it), and the arms' hold pose from what's carried
// (gun, shovel, axe). HoldPose then puts the hands exactly on the item.
public class PlayerAnimator : NetworkBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private float smoothing = 10f;

    private static readonly int SpeedId = Animator.StringToHash("Speed");
    private static readonly int HoldId = Animator.StringToHash("Hold");
    private static readonly int CrouchId = Animator.StringToHash("Crouch");
    private static readonly int SeatedId = Animator.StringToHash("Seated");

    // Where the owner is looking (x = head turn while seated, y = pitch) and whether they hold the
    // gear stick: everyone turns the head and places the hands from these.
    private readonly NetworkVariable<Vector2> look = new NetworkVariable<Vector2>(Vector2.zero,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> grabbingGear = new NetworkVariable<bool>(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private PlayerLook playerLook;
    private Transform head, neck;

    public bool GrabbingGear => IsSpawned && grabbingGear.Value;
    // The van seat this player sits in (works on every machine), or null.
    public VanSeat Seat => net != null && net.IsSpawned ? VanSeat.SeatOf(net.OwnerClientId) : null;

    // The owner says whether they're crouching; everyone plays the crouch pose from it.
    private readonly NetworkVariable<bool> crouching = new NetworkVariable<bool>(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private PlayerMovement movement;

    private NetworkObject net;
    private Vector3 lastPos;
    private bool lastInVan;
    private float speed;
    public float Speed => speed;   // smoothed ground speed (m/s), riding in the van doesn't count
    public bool Crouching => IsSpawned && crouching.Value;

    private void Awake()
    {
        net = GetComponent<NetworkObject>();
        if (animator != null) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        lastPos = transform.position;
        movement = GetComponent<PlayerMovement>();
        playerLook = GetComponent<PlayerLook>();
        if (animator != null)
            foreach (var t in animator.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Head") head = t;
                else if (t.name == "Neck") neck = t;
            }
    }

    private void Update()
    {
        if (animator == null || Time.deltaTime <= 0f) return;

        // Where we are, in the van's space if we're inside it (so riding doesn't count as walking).
        var van = VanController.Main;
        bool inVan = van != null && van.IsInside(van.transform.InverseTransformPoint(transform.position));
        var pos = inVan ? van.transform.InverseTransformPoint(transform.position) : transform.position;
        float measured = 0f;
        if (inVan == lastInVan)
        {
            var d = pos - lastPos; d.y = 0f;
            measured = d.magnitude / Time.deltaTime;
        }
        lastPos = pos;
        lastInVan = inVan;

        bool seated = Seat != null;   // from the seats themselves, so it's right on every machine
        if (seated || measured > 20f) measured = 0f;   // sitting, or a teleport
        speed = Mathf.Lerp(speed, measured, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
        animator.SetFloat(SpeedId, speed < 0.15f ? 0f : speed);
        int hold = HoldIndex();
        animator.SetInteger(HoldId, hold);
        // The arms layer only while holding a tool: its empty state would snap the arms to the
        // model's rest pose (out to the sides), e.g. right after throwing the axe.
        if (animator.layerCount > 1)
            animator.SetLayerWeight(1, Mathf.MoveTowards(animator.GetLayerWeight(1), hold > 0 ? 1f : 0f, Time.deltaTime * 6f));
        animator.SetBool(SeatedId, seated);

        if (IsSpawned && IsOwner && movement != null)
        {
            bool c = movement.IsCrouching && !seated;
            if (crouching.Value != c) crouching.Value = c;
        }
        animator.SetBool(CrouchId, IsSpawned && crouching.Value && !seated);

        if (IsSpawned && IsOwner)
        {
            var l = playerLook != null ? new Vector2(playerLook.HeadYaw, playerLook.Pitch) : Vector2.zero;
            if ((look.Value - l).sqrMagnitude > 1f) look.Value = l;
            bool g = GearShifter.IsGrabbing && seated;
            if (grabbingGear.Value != g) grabbingGear.Value = g;
        }
    }

    // After the animation: turn the head (and a bit of the neck) where the player looks.
    private void LateUpdate()
    {
        if (!IsSpawned || head == null) return;
        var health = GetComponent<PlayerHealth>();
        if (health != null && health.IsDead) return;
        var l = look.Value;
        float yaw = Mathf.Clamp(l.x, -85f, 85f), pitch = Mathf.Clamp(l.y, -60f, 60f);
        var up = transform.up; var right = transform.right;
        if (neck != null) neck.rotation = Quaternion.AngleAxis(yaw * 0.35f, up) * Quaternion.AngleAxis(pitch * 0.3f, right) * neck.rotation;
        head.rotation = Quaternion.AngleAxis(yaw * 0.65f, up) * Quaternion.AngleAxis(pitch * 0.5f, right) * head.rotation;
    }

    private int HoldIndex()
    {
        if (net == null || !net.IsSpawned) return 0;
        foreach (var item in CarryItem.All)
        {
            if (item == null || !item.IsSpawned || item.State != ItemState.Carried || item.Carrier != net.OwnerClientId) continue;
            switch (item.Kind)
            {
                case ItemKind.Pistol: return 1;
                case ItemKind.Shovel: return 2;
                case ItemKind.Axe: return 3;
                default: return 0;
            }
        }
        return 0;
    }
}
