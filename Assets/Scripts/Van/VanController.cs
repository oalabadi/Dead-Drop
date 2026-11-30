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
    [SerializeField] private float revUpRate = 4500f;
    [SerializeField] private float revDownRate = 2500f;

    [Header("Gearbox")]
    [SerializeField] private float[] ratios = { -3.4f, 0f, 3.8f, 2.2f, 1.45f, 1.05f, 0.82f };
    [SerializeField] private float finalDrive = 4.1f;
    [SerializeField] private float clutchNeededToShift = 0.7f;

    [Header("Gearbox wear (0-100)")]
    [SerializeField] private float maxGearHealth = 100f;

    [Header("Engine wear (0-100)")]
    [SerializeField] private float maxEngineHealth = 100f;
    [Tooltip("Engine damage per m/s of a crash.")]
    [SerializeField] private float engineCrashDamage = 4f;
    [Tooltip("Damage per second on the limiter (any gear, neutral too). Less just under it.")]
    [SerializeField] private float engineOverRevPerSec = 1f;
    [Tooltip("Shifting without the clutch.")]
    [SerializeField] private float grindDamage = 4f;
    [Tooltip("Dropping into a gear that would over-rev the engine (per 1000 rpm over the limit), or R while rolling forward.")]
    [SerializeField] private float badShiftDamage = 6f;
    [SerializeField] private float reverseWhileMovingDamage = 15f;
    [Tooltip("Revs above this fraction of max rpm, in gear with the clutch out, wear the gearbox.")]
    [SerializeField] private float redlineStart = 0.9f;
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
    [SerializeField] private float steerSpeed = 3f;

    [Header("Fuel (litres)")]
    [SerializeField] private float tankSize = 40f;
    [SerializeField] private float startFuel = 40f;
    [Tooltip("Litres per second with the engine idling.")]
    [SerializeField] private float idleFuelUse = 0.002f;
    [Tooltip("Extra litres per second at full throttle and max revs.")]
    [SerializeField] private float fullFuelUse = 0.05f;
    [SerializeField] private Transform fuelNeedle;
    [Tooltip("Needle swing from empty to full (degrees), centred on its modelled position.")]
    [SerializeField] private float fuelNeedleSweep = 110f;

    [Header("Inside")]
    [Tooltip("Players and items in here ride along with the van.")]
    [SerializeField] private VanInterior interior;

    [Header("Cab")]
    [SerializeField] private Transform steeringWheel;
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
    private float fuelExact;   // host: precise amount, the synced one updates in small steps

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
    public bool EngineOn => engineOn.Value;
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
    public Vector3 PhysicsPosition => body.position;
    public Quaternion PhysicsRotation => body.rotation;
    public Vector3 PhysicsToLocal(Vector3 worldPoint) => Quaternion.Inverse(body.rotation) * (worldPoint - body.position);
    public Vector3 LocalToPhysics(Vector3 localPoint) => body.position + body.rotation * localPoint;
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

        float deltaV = collision.impulse.magnitude / Mathf.Max(1f, body.mass);
        if (deltaV > crashThreshold)
        {
            DamageEngine((deltaV - crashThreshold) * engineCrashDamage);
            Crashed?.Invoke(deltaV - crashThreshold);
        }
    }

    // The van's colliders sit at the physics pose, while what you see is smoothed between physics
    // steps. At speed they're centimetres apart, so a ray from the player's eyes has to be moved
    // into physics space before testing it against anything in the van.
    public Ray ToPhysicsRay(Ray worldRay)
    {
        Vector3 localOrigin = transform.InverseTransformPoint(worldRay.origin);
        Vector3 localDir = transform.InverseTransformDirection(worldRay.direction);
        return new Ray(body.position + body.rotation * localOrigin, body.rotation * localDir);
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
        if (!clutchIn && index != Neutral)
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
                if (wouldRev > maxRpm)
                    DamageGearbox(badShiftDamage * (1f + (wouldRev - maxRpm) / 1000f), "over-rev shift");
            }
        }
        gear.Value = index;
    }

    // Host only. Positive amount = damage.
    public void DamageGearbox(float amount, string reason)
    {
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
        fuelExact -= (idleFuelUse + fullFuelUse * throttle * (engineRpm / maxRpm)) * dt;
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

        WearGearbox(engineRpm, coupledRpm, throttle, engage, dt);
        WearEngine(engineRpm, dt);
        BurnFuel(throttle, engineRpm, dt);

        float torque = 0f;
        if (engineOn.Value && driven > 0)
        {
            float t = limiter ? 0f : torqueCurve.Evaluate(engineRpm / maxRpm) * peakTorque * throttle;
            float engineBrake = (1f - throttle) * engineBrakeStrength * peakTorque * (engineRpm / maxRpm);
            torque = (t - engineBrake * Mathf.Sign(wheelRpm * ratio)) * ratio * engage * 0.9f / driven;
        }

        smoothedSteer = Mathf.MoveTowards(smoothedSteer, Mathf.Clamp(input.Steer, -1f, 1f), steerSpeed * dt);
        steer.Value = smoothedSteer;

        foreach (var w in wheels)
        {
            w.collider.motorTorque = w.drive ? torque : 0f;
            float b = Mathf.Clamp01(input.Brake) * brakeTorque;
            if (w.handbrake && input.Handbrake) b += handbrakeTorque;
            w.collider.brakeTorque = b;
            if (w.steer) w.collider.steerAngle = smoothedSteer * maxSteerAngle;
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

        bool highGear = gear.Value >= Neutral + 3;   // 3rd and up
        if (highGear && throttle > 0.6f && coupledRpm < idleRpm * 1.2f)
            pendingWear += lugDamagePerSec * dt;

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
            tachometerNeedle.localRotation = tachRest * Quaternion.AngleAxis(rpm.Value / maxRpm * needleSweep, tachAxis);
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
