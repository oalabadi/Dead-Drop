using Unity.Netcode;
using UnityEngine;

// Carries players along with the van.
// While you're inside, your position is kept in the van's own space: you walk and collide
// against where the van physically is, and you're drawn where the van is drawn, so it can
// drive off without leaving you behind. Your van-space position is also what other players
// get, so they see you glued to the van instead of trailing behind it.
[DefaultExecutionOrder(-50)]
public class VanRider : NetworkBehaviour
{
    public static VanRider Local { get; private set; }

    [SerializeField] private float remoteSmoothing = 18f;

    private readonly NetworkVariable<bool> riding = new NetworkVariable<bool>(false,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<Vector3> syncedPos = new NetworkVariable<Vector3>(Vector3.zero,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<float> syncedYaw = new NetworkVariable<float>(0f,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private VanController van;
    private Vector3 localPos;   // feet position in the van's space
    private float localYaw;     // facing relative to the van
    private bool wasSeated;
    private Vector3 placedPos;
    private Quaternion placedRot = Quaternion.identity;
    private int placedFrame = -1;

    [Tooltip("Getting out / falling off faster than this (m/s) hurts.")]
    [SerializeField] private float safeExitSpeed = 4f;
    [SerializeField] private float exitDamagePerMs = 6f;

    private Vector3 shownPos;
    private float shownYaw;
    private bool shownReady;

    // The van the local player is standing or sitting in (null when outside).
    public VanController Van => van;

    private void Awake()
    {
        // Players still bump into the van and boxes when they walk (CharacterController.Move),
        // but physics objects ignore player capsules. A rider's capsule is re-placed every frame
        // with the van, and without this it would launch boxes and shove the van around.
        var cc = GetComponent<CharacterController>();
        if (cc != null)
            cc.detectCollisions = false;
    }

    public override void OnNetworkSpawn()
    {
        if (IsOwner)
            Local = this;
    }

    public override void OnNetworkDespawn()
    {
        if (Local == this)
            Local = null;
    }

    private static bool IsSeated => PlayerSeating.Local != null && PlayerSeating.Local.IsSeated;

    private void Update()
    {
        if (!IsSpawned || !IsOwner || van == null || IsSeated)
            return;
        // Just got out of a seat: the exit point is the new spot, don't pull back to the seat.
        if (wasSeated)
        {
            wasSeated = false;
            return;
        }

        // Before moving this frame, put the body back at its spot in the van where the van
        // physically is now, so walking collides with the van's real walls and floor.
        transform.SetPositionAndRotation(van.LocalToPhysics(localPos), Upright(van.PhysicsRotation, localYaw));
        Physics.SyncTransforms();
        // Remember the van pose we placed against: on clients the van's transform is moved by the
        // network later this frame, and measuring against the new pose dragged riders backwards.
        placedPos = van.PhysicsPosition;
        placedRot = van.PhysicsRotation;
        placedFrame = Time.frameCount;
    }

    private void LateUpdate()
    {
        if (!IsSpawned)
            return;

        if (IsOwner)
            OwnerLateUpdate();
        else
            RemoteLateUpdate();
    }

    private void OwnerLateUpdate()
    {
        var seating = PlayerSeating.Local;
        if (seating != null && seating.IsSeated)
        {
            // The seat places the body; just report where that is in the van.
            van = seating.Seat.Van;
            var vt = van.transform;
            localPos = vt.InverseTransformPoint(seating.Seat.SitPoint.position) - Vector3.up * seating.Seat.FeetBelowSitPoint;
            localYaw = seating.SeatLocalYaw;
            wasSeated = true;
        }
        else
        {
            if (van == null)
            {
                var main = VanController.Main;
                if (main != null && main.IsInside(main.PhysicsToLocal(transform.position)))
                    van = main;
            }

            if (van != null)
            {
                bool placed = placedFrame == Time.frameCount;
                var basePos = placed ? placedPos : van.PhysicsPosition;
                var baseRot = placed ? placedRot : van.PhysicsRotation;
                localPos = Quaternion.Inverse(baseRot) * (transform.position - basePos);
                localYaw = Mathf.DeltaAngle(Yaw(baseRot), Yaw(transform.rotation));

                if (!van.IsInside(localPos))
                {
                    // Stepped (or fell) out, stay where we are. Out of a moving van, that hurts.
                    float speed = van.SpeedKmh / 3.6f;
                    if (speed > safeExitSpeed && PlayerHealth.Local != null)
                        PlayerHealth.Local.HurtFromVan((speed - safeExitSpeed) * exitDamagePerMs);
                    van = null;
                }
                else
                    transform.SetPositionAndRotation(van.transform.TransformPoint(localPos), Upright(van.transform.rotation, localYaw));
            }
        }

        bool isRiding = van != null;
        if (riding.Value != isRiding)
            riding.Value = isRiding;
        if (isRiding)
        {
            if ((syncedPos.Value - localPos).sqrMagnitude > 0.000025f)
                syncedPos.Value = localPos;
            if (Mathf.Abs(Mathf.DeltaAngle(syncedYaw.Value, localYaw)) > 0.5f)
                syncedYaw.Value = localYaw;
        }
    }

    private void RemoteLateUpdate()
    {
        var main = VanController.Main;
        if (!riding.Value || main == null)
        {
            shownReady = false;
            return;   // NetworkTransform handles it
        }

        if (!shownReady)
        {
            shownPos = syncedPos.Value;
            shownYaw = syncedYaw.Value;
            shownReady = true;
        }

        float k = 1f - Mathf.Exp(-remoteSmoothing * Time.deltaTime);
        shownPos = Vector3.Lerp(shownPos, syncedPos.Value, k);
        shownYaw = Mathf.LerpAngle(shownYaw, syncedYaw.Value, k);

        var vt = main.transform;
        transform.SetPositionAndRotation(vt.TransformPoint(shownPos), Upright(vt.rotation, shownYaw));
    }

    private static float Yaw(Quaternion q)
    {
        var f = q * Vector3.forward;
        return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
    }

    // Players stay upright; they only take the van's heading.
    private static Quaternion Upright(Quaternion vanRotation, float yaw) => Quaternion.Euler(0f, Yaw(vanRotation) + yaw, 0f);
}
