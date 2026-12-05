using System;
using Unity.Netcode;
using UnityEngine;

public struct DriverInput : INetworkSerializable
{
    public float Throttle;
    public float Brake;
    public float Steer;
    public float Clutch;      // 0 = released (engaged), 1 = fully pressed
    public bool Handbrake;

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Throttle);
        s.SerializeValue(ref Brake);
        s.SerializeValue(ref Steer);
        s.SerializeValue(ref Clutch);
        s.SerializeValue(ref Handbrake);
    }
}

// The van. Physics only runs on the host; the driver sends inputs, everyone else just sees it move.
// Manual gearbox: R, N, 1-5. Change gear with the clutch pressed or it grinds. Let the clutch out
// too low on revs and the engine stalls.
[RequireComponent(typeof(Rigidbody))]
public class VanController : NetworkBehaviour
{
    [Serializable]
    public class Wheel
    {
        public WheelCollider collider;
        public Transform visual;
        public bool steer;
        public bool drive;
        public bool handbrake;

        [NonSerialized] public Quaternion visualOffset;
        [NonSerialized] public Vector3 axle;      // spin axis in the visual's local space
        [NonSerialized] public Vector3 up;        // steer axis in the visual's local space
        [NonSerialized] public Quaternion restLocal;
        [NonSerialized] public float spin;
    }

    public const int Reverse = 0, Neutral = 1;   // gear index; 2..6 = gears 1..5

    [SerializeField] private Wheel[] wheels;
    [SerializeField] private Vector3 centerOfMass = new Vector3(0f, 0.55f, 0.1f);

    [Header("Engine")]
    [SerializeField] private float idleRpm = 850f;
    [SerializeField] private float maxRpm = 5200f;
    [SerializeField] private float stallRpm = 450f;
    [SerializeField] private float peakTorque = 330f;
    [SerializeField] private AnimationCurve torqueCurve = new AnimationCurve(
        new Keyframe(0f, 0.55f), new Keyframe(0.45f, 1f), new Keyframe(0.8f, 0.9f), new Keyframe(1f, 0.7f));
    [SerializeField] private float revUpRate = 3000f;
    [SerializeField] private float revDownRate = 2500f;

    [Header("Gearbox")]
    [SerializeField] private float[] ratios = { -3.4f, 0f, 3.8f, 2.2f, 1.45f, 1.05f, 0.82f };
    [SerializeField] private float finalDrive = 4.1f;
    [SerializeField] private float clutchNeededToShift = 0.7f;
    [Tooltip("Shift window (fraction of max rpm): the green band on the rev counter. Shifting up in it is smooth, no clutch needed.")]
    [SerializeField] private Vector2 shiftWindow = new Vector2(0.5f, 0.78f);
    [Tooltip("How quickly the rev counter needle follows the revs (lower = calmer).")]
    [SerializeField] private float tachSmoothing = 14f;
    [Tooltip("Width of the blue bonus band (fraction of max rpm). It moves somewhere inside the green band after every shift.")]
    [SerializeField] private float blueWidth = 0.06f;
    [Tooltip("Gearbox health (fraction of max) gained by shifting up inside the blue band.")]
    [SerializeField] private float blueBonus = 0.05f;

    [Header("Gearbox wear (0-100)")]
    [SerializeField] private float maxGearHealth = 100f;

    [Header("Engine wear (0-100)")]
    [SerializeField] private float maxEngineHealth = 100f;
    [Tooltip("Engine damage per m/s of a crash.")]
    [SerializeField] private float engineCrashDamage = 4f;
    [Tooltip("Damage per second on the limiter (any gear, neutral too). Less just under it.")]
    [SerializeField] private float engineOverRevPerSec = 1f;
    [Tooltip("Shifting without the clutch.")]
    [SerializeField] private float grindDamage = 2f;
    [Tooltip("Dropping into a gear that would over-rev the engine (per 1000 rpm over the limit), or R while rolling forward.")]
    [SerializeField] private float badShiftDamage = 6f;
    [SerializeField] private float reverseWhileMovingDamage = 15f;
    [Tooltip("Revs above this fraction of max rpm, in gear with the clutch out, wear the gearbox.")]
    [SerializeField] private float redlineStart = 0.95f;
    [Tooltip("Damage per second sitting on the limiter (less just under it).")]
    [SerializeField] private float overRevDamagePerSec = 2.5f;
    [Tooltip("Flooring it in 3rd or higher with the revs way down (lugging).")]
    [SerializeField] private float lugDamagePerSec = 1f;

    [Header("Easy mode")]
    [Tooltip("Clutch slips by itself when pulling away, so the engine never stalls: put it in gear, let the clutch out, hold W.")]
    [SerializeField] private bool assistedLaunch = true;
    [Tooltip("Gentle crawl when in gear with the clutch out and no gas (like a real van at idle).")]
    [SerializeField] private float idleCreep = 0.06f;

    [Header("Coasting (off the gas)")]
    [Tooltip("How fast the van slows (m/s²) when you're not on the gas: rolling resistance and wind.")]
    [SerializeField] private float coastDecel = 1.2f;
    [Tooltip("Extra slowdown from the engine when in gear with the clutch out (fraction of peak torque).")]
    [SerializeField] private float engineBrakeStrength = 0.3f;
    [Tooltip("Idle creep only pushes below this speed.")]
    [SerializeField] private float creepMaxKmh = 7f;

    [Header("Brakes and steering")]
    [SerializeField] private float brakeTorque = 5000f;
    [SerializeField] private float handbrakeTorque = 9000f;
    [SerializeField] private float maxSteerAngle = 34f;
    [SerializeField] private float steerSpeed = 1.8f;
    [Tooltip("Fraction of the steering lock left at high speed (80 km/h and up).")]
    [SerializeField] private float highSpeedSteer = 0.45f;
    [Tooltip("How fast the wheels straighten / swap sides (faster than turning in).")]
    [SerializeField] private float steerReturnSpeed = 4.5f;

    [Header("Fuel (litres)")]
    [SerializeField] private float tankSize = 40f;
    [SerializeField] private float startFuel = 40f;
    [Tooltip("Litres per second with the engine idling.")]
    [SerializeField] private float idleFuelUse = 0.007f;
    [Tooltip("Extra litres per second at full throttle and max revs.")]
    [SerializeField] private float fullFuelUse = 0.155f;
    [SerializeField] private Transform fuelNeedle;
    [Tooltip("Needle swing from empty to full (degrees), centred on its modelled position.")]
    [SerializeField] private float fuelNeedleSweep = 110f;

    [Header("Inside")]
    [Tooltip("Players and items in here ride along with the van.")]
    [SerializeField] private VanInterior interior;

    [Header("Cab")]
    [SerializeField] private Transform steeringWheel;
    public Transform SteeringWheel => steeringWheel;
    [SerializeField] private float steeringWheelMaxAngle = 450f;
    [Tooltip("How quickly the steering wheel follows the steering (lower = smoother, slower).")]
    [SerializeField] private float steeringWheelSmoothing = 4f;
    private float shownWheelSteer;
    [SerializeField] private Transform tachometerNeedle;
    [SerializeField] private Transform speedometerNeedle;
    [SerializeField] private float needleSweep = 270f;
    [SerializeField] private float speedometerMaxKmh = 140f;

    private readonly NetworkVariable<float> rpm = new NetworkVariable<float>();
    private readonly NetworkVariable<int> gear = new NetworkVariable<int>(Neutral);
    private readonly NetworkVariable<bool> engineOn = new NetworkVariable<bool>(false);
    private readonly NetworkVariable<float> steer = new NetworkVariable<float>();
    private readonly NetworkVariable<float> gearHealth = new NetworkVariable<float>(100f);
    private readonly NetworkVariable<float> engineHealth = new NetworkVariable<float>(100f);
    private readonly NetworkVariable<float> fuel = new NetworkVariable<float>(40f);
    public float fuelExact;   // host: precise amount, the synced one updates in small steps

    private Rigidbody body;
    private DriverInput input;
    private bool hasDriver;
    private float smoothedSteer;
    private float freeRpm;
    private float lastWheelRpm;

    private Vector3 wheelAxisLocal = Vector3.up, tachAxis = Vector3.up, speedoAxis = Vector3.up;
    private Quaternion wheelRest, tachRest, speedoRest, fuelRest;
    private Vector3 fuelAxis = Vector3.up;

    public float Rpm => rpm.Value;
    public float Rpm01 => maxRpm > 0f ? rpm.Value / maxRpm : 0f;
    public int Gear => gear.Value;
    public Vector2 ShiftWindow => shiftWindow;
    public float MaxRpm => maxRpm;
    // Revs are in the green band and there is a higher gear to go to.
    public bool InShiftWindow => engineOn.Value && SpeedKmh > 12f && gear.Value >= 2 && gear.Value < ratios.Length - 1 && Rpm01 >= shiftWindow.x && Rpm01 <= shiftWindow.y;
    private float shownRpm;
    // Centre of the blue bonus band (fraction of max rpm), picked by the host after each shift.
    private readonly NetworkVariable<float> blueCentre = new NetworkVariable<float>(0.64f);
    public float BlueCentre => blueCentre.Value;
    public float BlueWidth => blueWidth;
    public bool InBlueWindow => InShiftWindow && Mathf.Abs(Rpm01 - blueCentre.Value) <= blueWidth * 0.5f;

    private void RollBlueWindow()
    {
        if (!IsServer) return;
        float lo = shiftWindow.x + blueWidth * 0.5f, hi = shiftWindow.y - blueWidth * 0.5f;
        blueCentre.Value = UnityEngine.Random.Range(lo, Mathf.Max(lo, hi));
    }
    public bool EngineOn => engineOn.Value;

    // Driver's H key. The lights only shine while the engine runs.
    private readonly NetworkVariable<bool> headlights = new NetworkVariable<bool>(true);
    public bool HeadlightsOn => headlights.Value;
    public void ToggleHeadlights() { if (IsServer) headlights.Value = !headlights.Value; }
    public float SpeedKmh => IsServer ? body.linearVelocity.magnitude * 3.6f : clientSpeedKmh;
    private float clientSpeedKmh;

    // Fuel, synced to everyone.
    public float FuelLiters => fuel.Value;
    public float TankSize => tankSize;
    public float Fuel01 => tankSize > 0f ? fuel.Value / tankSize : 0f;
    public bool OutOfFuel => fuel.Value <= 0f;
    // Fired on the host when the tank runs dry (the engine dies).
    public event Action RanOutOfFuel;
    // Fired on the host after fuel is added.
    public event Action Refueled;

    // Host only.
    public void AddFuel(float liters)
    {
        if (!IsServer || liters <= 0f) return;
        fuelExact = Mathf.Min(tankSize, fuelExact + liters);
        fuel.Value = fuelExact;
        Refueled?.Invoke();
    }

    // Host: throw the van up and spin it (explosion). Engine dies.
    public void Blast(float upSpeed)
    {
        if (!IsServer) return;
        engineOn.Value = false;
        body.AddForce(Vector3.up * upSpeed, ForceMode.VelocityChange);
        body.AddTorque(new Vector3(UnityEngine.Random.Range(-1f, 1f), 0f, UnityEngine.Random.Range(-1f, 1f)) * 1.5f, ForceMode.VelocityChange);
    }

    // Host only (debug / pickups).
    public void SetFuel(float liters)
    {
        if (!IsServer) return;
        fuelExact = Mathf.Clamp(liters, 0f, tankSize);
        fuel.Value = fuelExact;
    }

    // Gearbox health, synced to everyone. 100 = new, 0 = wrecked.
    public float GearHealth => gearHealth.Value;
    public float MaxGearHealth => maxGearHealth;
    public float GearHealth01 => maxGearHealth > 0f ? gearHealth.Value / maxGearHealth : 0f;
    // Fired on the host every time the gearbox takes a hit (amount, reason). Good for sounds / UI shake.
    public event Action<float, string> GearDamaged;
    // At 0 health the van is stuck in neutral until RepairGearbox is called.
    public bool GearboxBroken => gearHealth.Value <= 0f;

    // Engine health, synced. At 0 the engine dies and won't start until repaired.
    public float EngineHealth => engineHealth.Value;
    public float EngineHealth01 => maxEngineHealth > 0f ? engineHealth.Value / maxEngineHealth : 0f;
    public bool EngineBroken => engineHealth.Value <= 0f;

    // Host only.
    public void DamageEngine(float amount)
    {
        if (InFactory) return;   // nothing breaks at the factory
        if (!IsServer || amount <= 0f || engineHealth.Value <= 0f)
            return;
        engineHealth.Value = Mathf.Max(0f, engineHealth.Value - amount);
        if (engineHealth.Value <= 0f)
            engineOn.Value = false;
    }

    // Host: the engine / gearbox was taken out or put back (VanPartSlot).
    // No engine: it won't run. No gearbox: stuck in neutral.
    public void SetPartInstalled(ItemKind part, bool installed)
    {
        if (!IsServer) return;
        if (part == ItemKind.EngineUnit)
        {
            engineInstalled = installed;
            if (!installed) engineOn.Value = false;
        }
        else if (part == ItemKind.GearboxUnit)
        {
            gearboxInstalled = installed;
            if (!installed) gear.Value = Neutral;
        }
    }

    private bool engineInstalled = true;
    private bool gearboxInstalled = true;

    // Host: condition (0..1) of the engine / gearbox, e.g. when an old part is put back in.
    public float PartHealth01(ItemKind part) => part == ItemKind.EngineUnit ? EngineHealth01 : GearHealth01;

    public void SetPartHealth01(ItemKind part, float value01)
    {
        if (!IsServer) return;
        value01 = Mathf.Clamp01(value01);
        if (part == ItemKind.EngineUnit) engineHealth.Value = value01 * maxEngineHealth;
        else gearHealth.Value = value01 * maxGearHealth;
    }

    // Host: a finished day is rewarded with a fresh engine and gearbox (whatever is fitted in the van).
    public void RestorePartsForNewDay()
    {
        if (!IsServer) return;
        if (engineInstalled) engineHealth.Value = maxEngineHealth;
        if (gearboxInstalled) gearHealth.Value = maxGearHealth;
    }

    // Host only. For a repair kit / garage later.
    public void RepairEngine(float amount)
    {
        if (IsServer)
            engineHealth.Value = Mathf.Min(maxEngineHealth, engineHealth.Value + amount);
    }
    // Fired on the host the moment the gearbox gives out.
    public event Action GearboxBrokeDown;

    // Fired on the host when someone shifts without the clutch (hook a grind sound / gearbox damage here).
    public event Action GearGrind;
    // Fired on the host when the engine stalls.
    public event Action Stalled;

    public static VanController Main { get; private set; }
    public Rigidbody Body => body;

    // Where the van physically is (colliders), vs transform = where it's drawn this frame.
    // Only the host simulates the van. On the other machines the body just follows the drawn pose
    // (a frame behind), so there the drawn pose IS the physics pose: mixing the two made riders drift.
    private bool Simulated => IsSpawned && IsServer;
    // The van can't be damaged at the factory (engine or gearbox).
    public static bool InFactory => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameLaunch.GameScene;
    public Vector3 PhysicsPosition => Simulated ? body.position : transform.position;
    public Quaternion PhysicsRotation => Simulated ? body.rotation : transform.rotation;
    public Vector3 PhysicsToLocal(Vector3 worldPoint) => Quaternion.Inverse(PhysicsRotation) * (worldPoint - PhysicsPosition);
    public Vector3 LocalToPhysics(Vector3 localPoint) => PhysicsPosition + PhysicsRotation * localPoint;
    // Is this van-space point inside the cab/room/cargo?
    public bool IsInside(Vector3 localPoint) => interior != null && interior.Contains(transform.TransformPoint(localPoint));
    // Host: how fast a point on the van is moving (for things dropped inside it).
    public Vector3 PointVelocity(Vector3 worldPoint) => body.GetPointVelocity(worldPoint);

    // Fired on the host when the van hits something hard. Value = speed lost in the hit (m/s), minus the threshold.
    public event Action<float> Crashed;

    [Header("Crashes")]
    [Tooltip("Hits that change the van's speed by less than this (m/s) don't count as a crash.")]
    [SerializeField] private float crashThreshold = 2.5f;

    private void OnCollisionEnter(Collision collision)
    {
        if (!IsServer) return;
        // Ignore stuff bouncing around inside (boxes, players).
        if (collision.rigidbody != null && collision.rigidbody.GetComponent<CarryItem>() != null) return;
        if (collision.collider.GetComponent<CharacterController>() != null) return;
        if (collision.collider.GetComponentInParent<PlayerHealth>() != null) return;   // running someone over hurts them, not the engine
        // Rolling into the tunnel while the screen fades home: no damage to the van or the cargo.
        if (MapTravel.FadingHome || MapTravel.SummaryOpen || MapTravel.Traveling) return;

        float deltaV = collision.impulse.magnitude / Mathf.Max(1f, body.mass);
        if (deltaV > crashThreshold)
        {
            DamageEngine((deltaV - crashThreshold) * engineCrashDamage);
            Crashed?.Invoke(deltaV - crashThreshold);
            if (Time.time - lastCrashSound > 0.4f) { lastCrashSound = Time.time; CrashSoundRpc(deltaV - crashThreshold); }
        }
    }

    // ---- running people over (host) ----
    [Header("Hitting players")]
    [SerializeField] private float hitMinSpeed = 3f;
    [SerializeField] private float hitDamagePerMs = 12f;
    [SerializeField] private Vector3 hitBoxSize = new Vector3(2.3f, 2.4f, 6.4f);
    [SerializeField] private Vector3 hitBoxCentre = new Vector3(0f, 1.2f, 0f);
    private readonly System.Collections.Generic.Dictionary<PlayerHealth, float> lastHit = new System.Collections.Generic.Dictionary<PlayerHealth, float>();
    private readonly Collider[] hitBuffer = new Collider[8];

    private void CheckRunOver()
    {
        float speed = body.linearVelocity.magnitude;
        if (speed < hitMinSpeed || PlayerHitbox.Mask == 0) return;
        int n = Physics.OverlapBoxNonAlloc(transform.TransformPoint(hitBoxCentre), hitBoxSize * 0.5f + Vector3.one * 0.15f, hitBuffer, transform.rotation, PlayerHitbox.Mask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var p = hitBuffer[i].GetComponentInParent<PlayerHealth>();
            if (p == null || p.IsDead) continue;
            if (IsInside(PhysicsToLocal(p.transform.position + Vector3.up * 0.5f))) continue;   // riding, not hit
            if (lastHit.TryGetValue(p, out float t) && Time.time - t < 1f) continue;
            lastHit[p] = Time.time;
            p.Damage((speed - hitMinSpeed) * hitDamagePerMs + 10f, body.linearVelocity * 0.8f + Vector3.up * 3f, "van");
        }
    }

    // The van's colliders sit at the physics pose, while what you see is smoothed between physics
    // steps. At speed they're centimetres apart, so a ray from the player's eyes has to be moved
    // into physics space before testing it against anything in the van.
    public Ray ToPhysicsRay(Ray worldRay)
    {
        Vector3 localOrigin = transform.InverseTransformPoint(worldRay.origin);
        Vector3 localDir = transform.InverseTransformDirection(worldRay.direction);
        return new Ray(PhysicsPosition + PhysicsRotation * localOrigin, PhysicsRotation * localDir);
    }

    public static string GearName(int index) => index == Reverse ? "R" : index == Neutral ? "N" : (index - 1).ToString();

    private void Awake()
    {
        Main = this;
        body = GetComponent<Rigidbody>();
        body.centerOfMass = centerOfMass;

        foreach (var w in wheels)
        {
            w.visualOffset = Quaternion.Inverse(w.collider.transform.rotation) * w.visual.rotation;
            w.restLocal = w.visual.localRotation;
            var toVisual = Quaternion.Inverse(w.visual.rotation);
            w.axle = toVisual * w.collider.transform.right;
            w.up = toVisual * w.collider.transform.up;
        }

        wheelAxisLocal = ThinAxis(steeringWheel);
        tachAxis = ThinAxis(tachometerNeedle != null ? tachometerNeedle.parent : null);
        speedoAxis = ThinAxis(speedometerNeedle != null ? speedometerNeedle.parent : null);
        if (steeringWheel) wheelRest = steeringWheel.localRotation;
        if (tachometerNeedle) tachRest = tachometerNeedle.localRotation;
        if (speedometerNeedle) speedoRest = speedometerNeedle.localRotation;
        fuelAxis = ThinAxis(fuelNeedle != null ? fuelNeedle.parent : null);
        if (fuelNeedle) fuelRest = fuelNeedle.localRotation;
    }

    // ---------------- inputs (called by the seat) ----------------

    public void SetDriverInput(DriverInput value)
    {
        if (!IsServer) return;
        input = value;
        hasDriver = true;
    }

    public void ClearDriver()
    {
        if (!IsServer) return;
        input = default;
        hasDriver = false;
    }

    public void RequestGear(int index)
    {
        if (!IsServer || index < 0 || index >= ratios.Length || index == gear.Value)
            return;

        // Wrecked or missing gearbox: nothing goes in except neutral.
        if ((GearboxBroken || !gearboxInstalled) && index != Neutral)
        {
            GearGrind?.Invoke();
            return;
        }

        bool clutchIn = input.Clutch >= clutchNeededToShift;
        // Up one gear inside the green band: goes in smoothly without the clutch.
        bool windowShift = index == gear.Value + 1 && InShiftWindow;
        if (!clutchIn && index != Neutral && !windowShift)
        {
            GearGrind?.Invoke();
            DamageGearbox(grindDamage, "grind");
            return;
        }

        if (index != Neutral)
        {
            float forwardKmh = Vector3.Dot(body.linearVelocity, transform.forward) * 3.6f;
            if (index == Reverse && forwardKmh > 5f)
            {
                DamageGearbox(reverseWhileMovingDamage, "reverse while moving");
            }
            else
            {
                // How hard the engine would be spun if this gear went in at the current speed.
                float wouldRev = Mathf.Abs(lastWheelRpm * ratios[index] * finalDrive);
                if (wouldRev > maxRpm * 1.08f)
                    DamageGearbox(badShiftDamage * (1f + (wouldRev - maxRpm) / 1000f), "over-rev shift");
            }
        }
        // A perfect shift (up one, in the blue band) fixes the gearbox a little.
        if (index == gear.Value + 1 && InBlueWindow && !GearboxBroken)
            RepairGearbox(maxGearHealth * blueBonus);
        gear.Value = index;
        RollBlueWindow();
    }

    // Host only. Positive amount = damage.
    public void DamageGearbox(float amount, string reason)
    {
        if (InFactory) return;   // nothing breaks at the factory
        if (!IsServer || amount <= 0f || gearHealth.Value <= 0f)
            return;
        gearHealth.Value = Mathf.Max(0f, gearHealth.Value - amount);
        GearDamaged?.Invoke(amount, reason);

        if (GearboxBroken)
        {
            gear.Value = Neutral;   // pops out of gear and won't go back in until repaired
            GearboxBrokeDown?.Invoke();
        }
    }

    // Host only. For a repair kit / garage later.
    public void RepairGearbox(float amount)
    {
        if (!IsServer)
            return;
        gearHealth.Value = Mathf.Min(maxGearHealth, gearHealth.Value + amount);
    }

    // ---- map travel (host) ----

    // Freezes the van while the next map loads (the old ground is gone for a moment).
    public void HoldForTravel(bool hold)
    {
        if (!IsServer) return;
        if (hold && !body.isKinematic)
        {
            // Remember how it was moving (in its own space), so it can drive on at the same speed
            // on the next map.
            travelLocalVelocity = Quaternion.Inverse(body.rotation) * body.linearVelocity;
            travelLocalSpin = Quaternion.Inverse(body.rotation) * body.angularVelocity;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = hold;
    }

    private Vector3 travelLocalVelocity, travelLocalSpin;
    private CollisionDetectionMode ccdMode = CollisionDetectionMode.ContinuousDynamic;
    private float restoreCcdAt = -1f;

    // Host, after arriving on a new map: carry on at the speed it had when it left (or stop).
    public void ResumeAfterTravel(bool keepSpeed)
    {
        if (!IsServer) return;
        // Continuous collision would sweep from where the van was on the old map and plough
        // through everything riding inside it: plain collision for the first moment.
        if (body.collisionDetectionMode != CollisionDetectionMode.Discrete)
        {
            ccdMode = body.collisionDetectionMode;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            restoreCcdAt = Time.time + 0.5f;
        }
        body.isKinematic = false;
        if (keepSpeed)
        {
            // Only the forward/backward motion: no sideways drift or spin carried over.
            var v = new Vector3(0f, 0f, travelLocalVelocity.z);
            body.linearVelocity = body.rotation * v;
            body.angularVelocity = Vector3.zero;
            // The wheels and the engine pick up where they were, so it doesn't lurch. (Wheels
            // standing still at speed would grab the road and stop the van dead, throwing the cargo.)
            freeRpm = rpm.Value;
            foreach (var w in wheels)
                if (w.collider != null) w.collider.rotationSpeed = v.z / Mathf.Max(0.1f, w.collider.radius) * Mathf.Rad2Deg;
        }
        else
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        travelLocalVelocity = travelLocalSpin = Vector3.zero;
    }

    // Host: wheels caught in the road / stuck on something: lift the van a little, set it upright
    // (same heading) and stop it. Loose things inside come along. Only when it's barely moving.
    private float nextUnstuck;
    public bool TryUnstuck()
    {
        if (!IsServer || Time.time < nextUnstuck || body.linearVelocity.magnitude > 2.5f || MapTravel.Traveling) return false;
        nextUnstuck = Time.time + 4f;
        var oldRot = body.rotation;
        MoveWithCargo(body.position + Vector3.up * 0.8f, Quaternion.Euler(0f, oldRot.eulerAngles.y, 0f));
        return true;
    }

    // ---- fell off the map: back to the map's start (while anyone is still alive) ----
    [Tooltip("This far below the map's van spawn (m) for a few seconds counts as fallen off the mountain.")]
    [SerializeField] private float fallenBelow = 35f;
    private float fallenFor;

    private void CheckFallen()
    {
        var spawn = MapSpawn.Current;
        if (spawn == null || MapTravel.Traveling) { fallenFor = 0f; return; }
        fallenFor = body.position.y < spawn.Position.y - fallenBelow ? fallenFor + Time.fixedDeltaTime : 0f;
        if (fallenFor < 2.5f) return;
        fallenFor = 0f;
        bool anyoneAlive = false;
        foreach (var p in PlayerHealth.All) if (p != null && p.IsSpawned && !p.IsDead) anyoneAlive = true;
        if (!anyoneAlive) return;
        // Next to the closest living player who's still on the map; the map's spawn otherwise.
        if (SpotNearClosestPlayer(spawn.Position.y - fallenBelow, out var pos, out var rot)) MoveWithCargo(pos, rot);
        else MoveWithCargo(spawn.Position + Vector3.up * 0.3f, spawn.Rotation);
        RecoveredRpc();
    }

    // A flat, clear spot a few metres beside the living player closest to the van (not one who's
    // in it or fell with it).
    private bool SpotNearClosestPlayer(float fallLine, out Vector3 pos, out Quaternion rot)
    {
        pos = default; rot = default;
        PlayerHealth best = null; float bestDist = float.MaxValue;
        foreach (var p in PlayerHealth.All)
        {
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            var at = p.transform.position;
            if (at.y < fallLine || IsInside(PhysicsToLocal(at))) continue;
            float d = (at - body.position).sqrMagnitude;
            if (d < bestDist) { bestDist = d; best = p; }
        }
        if (best == null) return false;

        var player = best.transform;
        var yaw = Quaternion.Euler(0f, player.eulerAngles.y, 0f);
        Vector3[] offsets = { Vector3.right * 4.5f, Vector3.left * 4.5f, Vector3.forward * 6f, Vector3.back * 6f,
                              new Vector3(4.5f, 0f, 5f), new Vector3(-4.5f, 0f, 5f), Vector3.right * 8f, Vector3.left * 8f };
        int mask = ~(1 << PlayerHitbox.Layer);
        foreach (var o in offsets)
        {
            var guess = player.position + yaw * o;
            if (!Physics.Raycast(guess + Vector3.up * 30f, Vector3.down, out var hit, 60f, mask, QueryTriggerInteraction.Ignore)) continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > 15f) continue;             // too steep
            if (Mathf.Abs(hit.point.y - player.position.y) > 3f) continue;           // a ledge or a roof
            var centre = hit.point + Vector3.up * 1.6f;
            if (Physics.CheckBox(centre, new Vector3(1.3f, 1.1f, 3.2f), yaw, mask, QueryTriggerInteraction.Ignore)) continue;   // a house, tree, player...
            pos = hit.point + Vector3.up * 0.3f;
            rot = yaw;
            return true;
        }
        return false;
    }

    [Rpc(SendTo.Everyone)]
    private void RecoveredRpc() => Toast.Show("The van was recovered", new Color(1f, 0.85f, 0.4f));

    private float lastCrashSound = -10f;

    [Rpc(SendTo.Everyone)]
    private void CrashSoundRpc(float severity) =>
        Sfx.PlayAt("Van_Crash", transform.position, Mathf.Clamp01(0.5f + severity * 0.1f), 6f, 90f, 0.08f);

    // Host: put the van somewhere else, stopped; loose things inside keep their spot in it.
    private void MoveWithCargo(Vector3 newPos, Quaternion newRot)
    {
        var oldRot = body.rotation;
        // Loose items in the van keep their spot in it.
        var carried = new System.Collections.Generic.List<CarryItem>();
        var locals = new System.Collections.Generic.List<Vector3>();
        var localRots = new System.Collections.Generic.List<Quaternion>();
        foreach (var item in CarryItem.All)
        {
            if (item == null || !item.IsSpawned || item.State != ItemState.Loose) continue;
            var local = PhysicsToLocal(item.transform.position);
            if (!IsInside(local)) continue;
            carried.Add(item); locals.Add(local); localRots.Add(Quaternion.Inverse(oldRot) * item.transform.rotation);
        }
        TeleportTo(newPos, newRot);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        for (int i = 0; i < carried.Count; i++)
        { carried[i].TravelPlace(newPos + newRot * locals[i], newRot * localRots[i]); carried[i].HoldForTravel(false, Vector3.zero); }
        // No continuous-collision sweep from the old spot for a moment.
        if (body.collisionDetectionMode != CollisionDetectionMode.Discrete)
        {
            ccdMode = body.collisionDetectionMode;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            restoreCcdAt = Time.time + 0.5f;
        }
    }

    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        if (!IsServer) return;
        body.position = position;
        body.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        var nt = GetComponent<Unity.Netcode.Components.NetworkTransform>();
        if (nt != null) nt.Teleport(position, rotation, transform.localScale);
        Physics.SyncTransforms();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            gearHealth.Value = maxGearHealth;
            engineHealth.Value = maxEngineHealth;
            fuelExact = Mathf.Clamp(startFuel, 0f, tankSize);
            fuel.Value = fuelExact;
        }
    }

    private void BurnFuel(float throttle, float engineRpm, float dt)
    {
        if (!engineOn.Value) return;
        fuelExact -= (idleFuelUse + fullFuelUse * throttle * (engineRpm / maxRpm)) * UpgradeManager.FuelUseMultiplier * dt;
        if (fuelExact <= 0f)
        {
            fuelExact = 0f;
            fuel.Value = 0f;
            engineOn.Value = false;
            RanOutOfFuel?.Invoke();
        }
        else if (Mathf.Abs(fuel.Value - fuelExact) >= 0.02f)
        {
            fuel.Value = fuelExact;
        }
    }

    public void RequestStart()
    {
        if (!IsServer || engineOn.Value || fuel.Value <= 0f || engineHealth.Value <= 0f || !engineInstalled)
            return;

        // Like a real manual: neutral or clutch in, otherwise the van lurches and dies.
        if (gear.Value == Neutral || input.Clutch >= clutchNeededToShift)
        {
            engineOn.Value = true;
            rpm.Value = idleRpm;
            freeRpm = idleRpm;
        }
    }

    // ---------------- simulation (host only) ----------------

    private void FixedUpdate()
    {
        if (!IsServer)
            return;
        if (restoreCcdAt > 0f && Time.time >= restoreCcdAt) { body.collisionDetectionMode = ccdMode; restoreCcdAt = -1f; }
        CheckRunOver();
        CheckFallen();

        float dt = Time.fixedDeltaTime;
        if (!hasDriver)
            input = new DriverInput { Handbrake = true, Clutch = 0f };

        float ratio = ratios[gear.Value] * finalDrive;
        float engage = gear.Value == Neutral ? 0f : 1f - Mathf.Clamp01(input.Clutch);

        float wheelRpm = 0f;
        int driven = 0;
        foreach (var w in wheels)
        {
            if (!w.drive) continue;
            wheelRpm += w.collider.rpm;
            driven++;
        }
        wheelRpm = driven > 0 ? wheelRpm / driven : 0f;
        lastWheelRpm = wheelRpm;
        float coupledRpm = Mathf.Abs(wheelRpm * ratio);
        // Spinning wheels don't drag the revs into the red: the engine follows the road speed
        // (plus a little slip), so the rev counter and the gearbox wear match what the driver sees.
        float roadRpm = body.linearVelocity.magnitude / (2f * Mathf.PI * wheels[0].collider.radius) * 60f * Mathf.Abs(ratio);
        coupledRpm = Mathf.Min(coupledRpm, roadRpm * 1.15f + 500f);

        float throttle = engineOn.Value ? Mathf.Clamp01(input.Throttle) : 0f;
        float engineRpm = rpm.Value;

        bool offGas = throttle < 0.05f;
        float speed = body.linearVelocity.magnitude;
        bool inGearClutchOut = gear.Value != Neutral && engage > 0.5f;
        if (assistedLaunch && engineOn.Value && inGearClutchOut && input.Brake < 0.05f && speed * 3.6f < creepMaxKmh)
            throttle = Mathf.Max(throttle, idleCreep);

        // Off the gas the van rolls to a stop on its own (any gear, neutral too).
        if (offGas && speed > 0.05f && IsGrounded())
        {
            float fade = Mathf.Clamp01(speed / 1.5f);   // ease off near a stop so it doesn't jitter
            body.AddForce(-body.linearVelocity.normalized * coastDecel * fade, ForceMode.Acceleration);
        }

        if (engineOn.Value)
        {
            // What the engine would rev to on its own, then pulled toward the wheels as the clutch bites.
            float freeTarget = Mathf.Lerp(idleRpm, maxRpm, throttle);
            freeRpm = Mathf.MoveTowards(freeRpm, freeTarget, (freeTarget > freeRpm ? revUpRate : revDownRate) * dt);
            float bite = engage * engage * engage;
            engineRpm = Mathf.Lerp(freeRpm, coupledRpm, bite);
            freeRpm = Mathf.Lerp(freeRpm, engineRpm, engage * 4f * dt);   // a locked clutch drags the engine with the wheels

            if (assistedLaunch)
            {
                // The clutch slips on its own below idle, so the revs hold up and the van pulls away.
                float floor = Mathf.Lerp(idleRpm, idleRpm * 2.2f, throttle);
                if (gear.Value != Neutral && engineRpm < floor)
                {
                    engineRpm = floor;
                    freeRpm = Mathf.Max(freeRpm, floor);
                }
            }
            else
            {
                // A bit of gas lets the engine pull from lower revs before it dies.
                float stallLimit = throttle > 0.2f ? stallRpm * 0.65f : stallRpm;
                if (engage > 0.9f && coupledRpm < stallLimit)
                {
                    engineOn.Value = false;
                    Stalled?.Invoke();
                }
            }
        }
        else
        {
            freeRpm = 0f;
            engineRpm = Mathf.Lerp(engineRpm, engage > 0.5f ? coupledRpm : 0f, 5f * dt);
        }

        bool limiter = engineRpm >= maxRpm;
        engineRpm = Mathf.Clamp(engineRpm, 0f, maxRpm);
        rpm.Value = engineRpm;

        // No gearbox wear while pulling away (wheelspin at a crawl isn't the driver's fault).
        if (speed * 3.6f > 12f) WearGearbox(engineRpm, coupledRpm, throttle, engage, dt);
        WearEngine(engineRpm, dt);
        BurnFuel(throttle, engineRpm, dt);

        float torque = 0f;
        if (engineOn.Value && driven > 0)
        {
            float t = limiter ? 0f : torqueCurve.Evaluate(engineRpm / maxRpm) * peakTorque * throttle;
            float engineBrake = (1f - throttle) * engineBrakeStrength * peakTorque * (engineRpm / maxRpm);
            torque = (t - engineBrake * Mathf.Sign(wheelRpm * ratio)) * ratio * engage * 0.9f / driven;

            // Traction control: the driven wheels spinning much faster than the van moves (flooring
            // it from a stop) cut the power, instead of bouncing off the limiter and wearing the gearbox.
            float wheelSpeed = Mathf.Abs(wheelRpm) * 2f * Mathf.PI * wheels[0].collider.radius / 60f;
            float slip = (wheelSpeed - speed) / Mathf.Max(speed, 2f);
            if (slip > 0.1f) torque *= Mathf.Max(0.1f, 1f - (slip - 0.1f) * 3f);
        }

        // Turning in is gentle; letting go / steering the other way comes back quickly, so you can
        // straighten up or catch a slide.
        float wantSteer = Mathf.Clamp(input.Steer, -1f, 1f);
        bool returning = Mathf.Abs(wantSteer) < Mathf.Abs(smoothedSteer) || wantSteer * smoothedSteer < 0f;
        smoothedSteer = Mathf.MoveTowards(smoothedSteer, wantSteer, (returning ? steerReturnSpeed : steerSpeed) * dt);
        // Less steering lock the faster you go, so the van doesn't whip around at speed.
        float steerAtSpeed = Mathf.Lerp(1f, highSpeedSteer, Mathf.InverseLerp(15f, 80f, body.linearVelocity.magnitude * 3.6f));
        steer.Value = smoothedSteer;

        foreach (var w in wheels)
        {
            w.collider.motorTorque = w.drive ? torque : 0f;
            float b = Mathf.Clamp01(input.Brake) * brakeTorque;
            if (w.handbrake && input.Handbrake) b += handbrakeTorque;
            w.collider.brakeTorque = b;
            if (w.steer) w.collider.steerAngle = smoothedSteer * maxSteerAngle * steerAtSpeed;
        }
    }

    private bool IsGrounded()
    {
        foreach (var w in wheels)
        {
            if (w.collider.isGrounded)
                return true;
        }
        return false;
    }

    private float pendingWear;

    // Slow wear from driving badly: holding a gear on the redline, or lugging a high gear.
    private float pendingEngineWear;

    // Holding the engine at the redline (any gear) slowly wears it out.
    private void WearEngine(float engineRpm, float dt)
    {
        if (!engineOn.Value) return;
        float redline = maxRpm * redlineStart;
        if (engineRpm > redline)
            pendingEngineWear += engineOverRevPerSec * (0.3f + 0.7f * Mathf.InverseLerp(redline, maxRpm, engineRpm)) * dt;
        if (pendingEngineWear >= 0.1f)
        {
            DamageEngine(pendingEngineWear);
            pendingEngineWear = 0f;
        }
    }

    private void WearGearbox(float engineRpm, float coupledRpm, float throttle, float engage, float dt)
    {
        if (!engineOn.Value || gear.Value == Neutral || engage < 0.5f)
            return;

        float redline = maxRpm * redlineStart;
        if (engineRpm > redline)
        {
            // 0 at the start of the red zone, 1 on the limiter.
            float howDeep = Mathf.InverseLerp(redline, maxRpm, engineRpm);
            pendingWear += overRevDamagePerSec * (0.3f + 0.7f * howDeep) * dt;
        }


        // Apply in small chunks so the synced value isn't sent every physics tick.
        if (pendingWear >= 0.1f)
        {
            DamageGearbox(pendingWear, "wear");
            pendingWear = 0f;
        }
    }

    // ---------------- visuals (everyone) ----------------

    private Vector3 lastPosition;

    private void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        // On clients the body is kinematic (moved by the network), so measure speed from movement.
        Vector3 velocity = IsServer ? body.linearVelocity : (transform.position - lastPosition) / dt;
        lastPosition = transform.position;
        Vector3 localVel = transform.InverseTransformDirection(velocity);
        clientSpeedKmh = velocity.magnitude * 3.6f;

        foreach (var w in wheels)
        {
            if (IsServer)
            {
                w.collider.GetWorldPose(out var pos, out var rot);
                w.visual.SetPositionAndRotation(pos, rot * w.visualOffset);
            }
            else
            {
                // Clients don't simulate wheels: spin from the van's speed, steer from the synced value.
                w.spin += localVel.z / Mathf.Max(0.1f, w.collider.radius) * Mathf.Rad2Deg * dt;
                float steerDeg = w.steer ? steer.Value * maxSteerAngle : 0f;
                w.visual.localRotation = w.restLocal * Quaternion.AngleAxis(steerDeg, w.up) * Quaternion.AngleAxis(w.spin, w.axle);
            }
        }

        if (steeringWheel)
        {
            // Eases toward the real steering so it turns like hands on a wheel, not a snap.
            shownWheelSteer = Mathf.Lerp(shownWheelSteer, steer.Value, 1f - Mathf.Exp(-steeringWheelSmoothing * dt));
            steeringWheel.localRotation = wheelRest * Quaternion.AngleAxis(shownWheelSteer * steeringWheelMaxAngle, wheelAxisLocal);
        }
        if (tachometerNeedle)
        {
            shownRpm = Mathf.Lerp(shownRpm, rpm.Value, 1f - Mathf.Exp(-tachSmoothing * dt));
            tachometerNeedle.localRotation = tachRest * Quaternion.AngleAxis(shownRpm / maxRpm * needleSweep, tachAxis);
        }
        if (speedometerNeedle)
            speedometerNeedle.localRotation = speedoRest * Quaternion.AngleAxis(Mathf.Clamp01(SpeedKmh / speedometerMaxKmh) * needleSweep, speedoAxis);
        if (fuelNeedle)
            fuelNeedle.localRotation = fuelRest * Quaternion.AngleAxis((Fuel01 - 0.5f) * fuelNeedleSweep, fuelAxis);
    }

    // Axis a flat object (steering wheel, gauge face) spins around: its thinnest mesh direction.
    private static Vector3 ThinAxis(Transform t)
    {
        if (t == null) return Vector3.up;
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return Vector3.up;
        var s = mf.sharedMesh.bounds.size;
        if (s.x <= s.y && s.x <= s.z) return Vector3.right;
        return s.y <= s.z ? Vector3.up : Vector3.forward;
    }
}
