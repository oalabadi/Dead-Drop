using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// Axe / shovel. Hold it and left click to swing: everyone sees the swing, and whatever is in front
// of you at the hit moment takes damage (players too: friendly fire is on).
[RequireComponent(typeof(CarryItem))]
[DefaultExecutionOrder(100)]   // after CarryItem has put it in the hand
public class MeleeWeapon : NetworkBehaviour, IHeldHint
{
    [SerializeField] private float damage = 34f;
    [SerializeField] private float reach = 2.2f;
    [SerializeField] private float swingTime = 0.42f;
    [SerializeField] private float cooldown = 0.5f;
    [Tooltip("Where the hand holds it (the swing turns around this point).")]
    [SerializeField] private Transform grip;
    [Tooltip("How many swings it lasts before it breaks.")]
    [SerializeField] private int swingsToBreak = 60;

    // 1 = new, 0 = broken (gone). Shown as a bar on its inventory slot.
    private readonly NetworkVariable<float> condition = new NetworkVariable<float>(1f);
    public float Condition01 => condition.Value;
    public void SetCondition(float value) { if (IsServer) condition.Value = Mathf.Clamp01(value); }

    private CarryItem item;
    private InputAction attack;
    private float swingStart = -10f;
    private float nextSwing;
    private bool hitSent;

    public string Hint => "[" + GameInput.Key("Player/Attack") + "] SWING";

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        attack = GameInput.Find("Player/Attack");
    }

    public override void OnDestroy()
    {
        base.OnDestroy();
    }

    private void Update()
    {
        if (!IsSpawned || !item.IsCarriedByMe || PauseMenu.Blocked || DayScreens.SummaryVisible) return;
        if (PlayerSeating.Local != null && PlayerSeating.Local.IsSeated) return;
        if (attack.WasPressedThisFrame() && Time.time >= nextSwing)
        {
            nextSwing = Time.time + cooldown;
            SwingRpc();
        }
        // The hit lands mid-swing.
        if (!hitSent && Time.time - swingStart >= swingTime * 0.45f && Time.time - swingStart < swingTime)
        {
            hitSent = true;
            var cam = Camera.main;
            if (cam != null) HitRpc(cam.transform.position, cam.transform.forward);
        }
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Everyone)]
    private void SwingRpc()
    {
        swingStart = Time.time;
        hitSent = false;
    }

    [Tooltip("Swing direction: 0 = straight down, -40 = from top right to bottom left, 40 = top left to bottom right.")]
    [SerializeField] private float swingTilt = -55f;
    [Tooltip("How far the hand slides across (to the left) during the cut, in metres.")]
    [SerializeField] private float swingSlide = 0.3f;

    // The swing itself: one smooth motion. A quick wind-up over the right shoulder, a fast diagonal
    // slash down to the left that carries through, then it settles back into the hands.
    private static AnimationCurve angleCurve, slideCurve;

    private static void BuildCurves()
    {
        if (angleCurve != null) return;
        angleCurve = Smooth(new Keyframe(0f, 0f), new Keyframe(0.2f, -42f), new Keyframe(0.36f, 15f),
                            new Keyframe(0.5f, 96f), new Keyframe(0.62f, 104f), new Keyframe(0.82f, 30f), new Keyframe(1f, 0f));
        slideCurve = Smooth(new Keyframe(0f, 0f), new Keyframe(0.2f, -0.08f), new Keyframe(0.5f, 0.95f),
                            new Keyframe(0.62f, 1f), new Keyframe(1f, 0f));
    }

    private static AnimationCurve Smooth(params Keyframe[] keys)
    {
        var c = new AnimationCurve(keys);
        for (int i = 0; i < keys.Length; i++) c.SmoothTangents(i, 0f);
        // start and end at rest
        var first = c.keys[0]; first.outTangent = 0f; c.MoveKey(0, first);
        var last = c.keys[keys.Length - 1]; last.inTangent = 0f; c.MoveKey(keys.Length - 1, last);
        return c;
    }

    private void LateUpdate()
    {
        if (item == null || item.State != ItemState.Carried) return;
        float t = (Time.time - swingStart) / swingTime;
        if (t < 0f || t > 1f) return;
        BuildCurves();
        float angle = angleCurve.Evaluate(t);
        float slide = slideCurve.Evaluate(t);
        var pivot = grip != null ? grip.position : transform.position;
        bool mine = Camera.main != null && item.IsCarriedByMe;
        var right = mine ? Camera.main.transform.right : transform.right;
        var forward = mine ? Camera.main.transform.forward : transform.forward;
        var up = mine ? Camera.main.transform.up : transform.up;
        var axis = Quaternion.AngleAxis(swingTilt, forward) * right;   // tilted: a diagonal cut
        transform.RotateAround(pivot, axis, angle);
        transform.position += (-right * swingSlide - up * 0.1f + forward * 0.06f) * slide;   // the hand travels across too
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void HitRpc(Vector3 origin, Vector3 direction, RpcParams rpcParams = default)
    {
        ulong attacker = rpcParams.Receive.SenderClientId;
        if (item.State != ItemState.Carried || item.Carrier != attacker) return;
        // Every swing wears it a little; worn out, it breaks in your hands.
        condition.Value = Mathf.Max(0f, condition.Value - 1f / Mathf.Max(1, swingsToBreak));
        if (condition.Value <= 0f)
        {
            BrokeRpc(RpcTarget.Single(attacker, RpcTargetUse.Temp));
            item.Despawn();
            return;
        }
        var hits = Physics.SphereCastAll(origin, 0.3f, direction.normalized, reach, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            var health = h.collider.GetComponentInParent<PlayerHealth>();
            if (health == null || health.OwnerClientId == attacker) continue;
            health.Damage(damage, direction.normalized * 4f, "melee");
            break;
        }
    }

    [Rpc(SendTo.SpecifiedInParams)]
    private void BrokeRpc(RpcParams rpcParams = default)
    {
        Toast.Show("Your " + (item != null && item.Kind == ItemKind.Shovel ? "shovel" : "axe") + " broke!", new Color(1f, 0.55f, 0.35f));
    }
}
