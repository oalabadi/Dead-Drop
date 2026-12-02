using UnityEngine;

// Puts the player's hands on whatever they carry (everyone sees it, you see your own arms too).
// Boxes: both hands on the sides of the box, matched to its size. Tools: the right hand on the
// tool's grip, the left on its second grip if it has one. Simple two-bone arm IK on the rig.
[DefaultExecutionOrder(300)]   // after the item has been placed (and swung) this frame
public class HoldPose : MonoBehaviour
{
    [SerializeField] private Transform leftUpperArm, leftLowerArm, leftHand;
    [SerializeField] private Transform rightUpperArm, rightLowerArm, rightHand;

    private Unity.Netcode.NetworkObject owner;
    private Animator animator;

    private Transform[] bones;
    private CarryItem lastItem;
    private float weight;
    private Quaternion[] rest;

    private void Awake()
    {
        owner = GetComponent<Unity.Netcode.NetworkObject>();
        animator = GetComponentInChildren<Animator>();
        bones = new[] { leftUpperArm, leftLowerArm, leftHand, rightUpperArm, rightLowerArm, rightHand };
        rest = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) if (bones[i] != null) rest[i] = bones[i].localRotation;
    }

    private CarryItem Held()
    {
        if (owner == null || !owner.IsSpawned) return null;
        foreach (var item in CarryItem.All)
            if (item != null && item.IsSpawned && item.State == ItemState.Carried && item.Carrier == owner.OwnerClientId)
                return item;
        return null;
    }

    private void LateUpdate()
    {
        // No Animator driving the arms: put them back to their normal pose first, then reach for the item.
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            for (int i = 0; i < bones.Length; i++) if (bones[i] != null) bones[i].localRotation = rest[i];
        var item = Held();
        // Ease the hands onto a newly held item instead of snapping (and off again when it goes).
        if (item != lastItem) { lastItem = item; weight = 0f; }
        weight = Mathf.MoveTowards(weight, 1f, Time.deltaTime / 0.15f);
        if (leftUpperArm == null || rightUpperArm == null) return;
        var health = GetComponent<PlayerHealth>();
        if (health != null && health.IsDead) return;

        // Driving with empty hands: both hands on the steering wheel (they turn with it); the right
        // hand goes to the gear knob while shifting.
        if (item == null)
        {
            if (anim == null) anim = GetComponent<PlayerAnimator>();
            var seat = anim != null ? anim.Seat : null;
            if (seat != null && seat.IsDriver && seat.Van != null && seat.Van.SteeringWheel != null)
                DriveHands(seat.Van, anim.GrabbingGear);
            return;
        }

        var t = item.transform;
        // A map: hold it by its two lower corners, from behind, so the paper covers the hands.
        if (item.Kind == ItemKind.Map && item.TryGetComponent<MapPaper>(out var map))
        {
            var ps = map.PaperSize;
            Vector3 Corner(float sx) => t.TransformPoint(new Vector3(sx * (ps.x * 0.5f - 0.025f), -0.035f, -(ps.y * 0.5f - 0.03f)));
            Solve(leftUpperArm, leftLowerArm, leftHand, Corner(-1f), 1f);
            Solve(rightUpperArm, rightLowerArm, rightHand, Corner(1f), -1f);
            return;
        }
        if (item.ToolHold)
        {
            // Grip points looked up once per held item, not every frame.
            if (gripItem != item) { gripItem = item; grip = Find(t, "_Grip"); gripL = Find(t, "_GripL"); }
            Solve(rightUpperArm, rightLowerArm, rightHand, grip != null ? grip.position : t.position, -1f);
            if (item.Kind == ItemKind.Pistol)
            {
                // One-handed: the left arm hangs relaxed at the side.
                var body = transform;
                Solve(leftUpperArm, leftLowerArm, leftHand, body.position + body.up * 0.82f - body.right * 0.24f + body.forward * 0.04f, 1f);
            }
            else if (gripL != null) Solve(leftUpperArm, leftLowerArm, leftHand, gripL.position, 1f);
            return;
        }

        // A box: grab its sides near the end closest to you, halfway up.
        var size = item.HeldSize;
        // The holder's frame (the item may be turned in the hands).
        var frame = t.rotation * Quaternion.Euler(0f, -item.HeldYaw, 0f);
        var fwd = frame * Vector3.forward; var right = frame * Vector3.right;
        var centre = t.position + t.up * (size.y * 0.5f);
        var near = centre - fwd * Mathf.Max(0f, size.z * 0.5f - 0.04f);
        float half = size.x * 0.5f + 0.015f;
        Solve(leftUpperArm, leftLowerArm, leftHand, near - right * half, 1f);
        Solve(rightUpperArm, rightLowerArm, rightHand, near + right * half, -1f);
    }

    private PlayerAnimator anim;
    private CarryItem gripItem;
    private Transform grip, gripL;
    private VanController gripVan;
    private Vector3 gripAxisLocal;   // steering wheel's local axis that points to the driver's right at rest
    private float gripRadius;
    private Transform knob;

    private void DriveHands(VanController van, bool shifting)
    {
        var wheel = van.SteeringWheel;
        if (gripVan != van)
        {
            gripVan = van;
            var mf = wheel.GetComponent<MeshFilter>();
            var ext = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.extents : new Vector3(0.2f, 0.2f, 0.2f);
            // Of the wheel's local axes, the one lying most along the van's right is "3 o'clock".
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float best = -1f;
            foreach (var a in axes)
            {
                float d = Mathf.Abs(Vector3.Dot(wheel.TransformDirection(a), van.transform.right));
                if (d > best) { best = d; gripAxisLocal = Vector3.Dot(wheel.TransformDirection(a), van.transform.right) >= 0f ? a : -a; }
            }
            gripRadius = Mathf.Max(Mathf.Abs(Vector3.Dot(ext, gripAxisLocal)), 0.12f) * 0.9f;
            var shifter = van.GetComponentInChildren<GearShifter>(true);
            knob = shifter != null ? shifter.Knob : null;
        }
        // The grip points ride on the wheel, so the hands turn with it.
        var left = wheel.TransformPoint(-gripAxisLocal * gripRadius);
        var right = wheel.TransformPoint(gripAxisLocal * gripRadius);
        Solve(leftUpperArm, leftLowerArm, leftHand, left, 1f);
        Solve(rightUpperArm, rightLowerArm, rightHand, shifting && knob != null ? knob.position : right, -1f);
    }

    private static Transform Find(Transform root, string suffix)
    {
        foreach (var c in root.GetComponentsInChildren<Transform>())
            if (c.name.EndsWith(suffix)) return c;
        return null;
    }

    // Two-bone IK: bend the elbow (outwards and down) so the hand reaches the target.
    // side: +1 left arm, -1 right arm (which way the elbow points).
    private void Solve(Transform upper, Transform lower, Transform hand, Vector3 target, float side)
    {
        Vector3 a = upper.position, b = lower.position, c = hand.position;
        target = Vector3.Lerp(c, target, weight);
        float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c);
        if (ab < 1e-4f || bc < 1e-4f) return;
        Vector3 toTarget = target - a;
        float dist = Mathf.Clamp(toTarget.magnitude, 0.02f, ab + bc - 0.001f);
        Vector3 dir = toTarget.normalized;

        // Elbow hint: down and outwards from the body.
        var body = transform;
        Vector3 hint = -body.up * 0.6f + body.right * (-side) * 0.8f - body.forward * 0.2f;
        Vector3 bendNormal = Vector3.Cross(dir, hint).normalized;
        if (bendNormal.sqrMagnitude < 1e-6f) bendNormal = body.right;

        float cosA = Mathf.Clamp((ab * ab + dist * dist - bc * bc) / (2f * ab * dist), -1f, 1f);
        float sinA = Mathf.Sqrt(1f - cosA * cosA);
        // The elbow always bends towards the hint (no picking between two answers, which flipped
        // the arm back and forth when they were close).
        Vector3 perp = hint - Vector3.Dot(hint, dir) * dir;
        if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(dir, bendNormal);
        perp.Normalize();
        Vector3 elbowDir = dir * cosA + perp * sinA;
        Vector3 elbow = a + elbowDir * ab;

        upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
        Vector3 b2 = lower.position, c2 = hand.position;
        lower.rotation = Quaternion.FromToRotation(c2 - b2, target - b2) * lower.rotation;
    }
}
