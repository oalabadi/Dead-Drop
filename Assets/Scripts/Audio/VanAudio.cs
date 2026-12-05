using UnityEngine;

// The van's engine: an idle loop and a working loop, pitched by the rpm and blended as it revs,
// plus a clunk on every gear change. Runs on every machine from the synced rpm/gear.
// Clips: Assets/Sounds/Van_Idle, Van_Engine (loops), Van_GearShift.
[RequireComponent(typeof(VanController))]
public class VanAudio : MonoBehaviour
{
    [SerializeField] private Vector3 engineLocal = new Vector3(-0.08f, 0.8f, 2.42f);   // used if the model has no Engine_SoundPoint
    [SerializeField] private Vector3 gearboxLocal = new Vector3(-0.2f, 0.9f, 1.2f);
    [Tooltip("The rpm the Van_Idle clip was recorded at.")]
    [SerializeField] private float idleClipRpm = 850f;
    [Tooltip("The rpm the Van_Engine clip was recorded at.")]
    [SerializeField] private float engineClipRpm = 2000f;
    [SerializeField, Range(0f, 1f)] private float volume = 0.55f;

    private VanController van;
    private AudioSource idle, load;
    private float fade, rpm;
    private int lastGear = int.MinValue;

    private void Start()
    {
        van = GetComponent<VanController>();
        var go = new GameObject("EngineAudio");
        Transform point = null;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Engine_SoundPoint") { point = t; break; }
        go.transform.SetParent(transform, false);   // the van, not the engine: the engine can be pulled out
        go.transform.localPosition = point != null ? transform.InverseTransformPoint(point.position) : engineLocal;
        idle = Make(go, "Van_Idle");
        load = Make(go, "Van_Engine");
    }

    private static AudioSource Make(GameObject go, string clip)
    {
        var s = go.AddComponent<AudioSource>();
        s.clip = Sfx.Clip(clip);
        s.loop = true;
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = 4f;
        s.maxDistance = 70f;
        s.dopplerLevel = 0f;
        s.volume = 0f;
        return s;
    }

    private void Update()
    {
        if (van == null || !van.IsSpawned || idle == null) return;
        bool on = van.EngineOn;
        fade = Mathf.MoveTowards(fade, on ? 1f : 0f, Time.deltaTime * (on ? 3f : 1.2f));
        // smooth the synced rpm (it only updates on network ticks)
        float target = on ? Mathf.Max(van.Rpm, idleClipRpm * 0.95f) : Mathf.Max(0f, rpm - Time.deltaTime * 1500f);
        rpm = Mathf.Lerp(rpm <= 0f ? target : rpm, target, 1f - Mathf.Exp(-12f * Time.deltaTime));

        float t = Mathf.InverseLerp(idleClipRpm * 1.1f, 2400f, rpm);
        float iv = 0.6f * (1f - 0.85f * t);
        float lv = Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(900f, 4800f, rpm)) * Mathf.SmoothStep(0f, 1f, t * 1.4f);
        idle.volume = iv * fade * volume;
        load.volume = lv * fade * volume;
        idle.pitch = Mathf.Clamp(rpm / idleClipRpm, 0.45f, 2.6f);
        load.pitch = Mathf.Clamp(rpm / engineClipRpm, 0.4f, 2.9f);
        Run(idle); Run(load);

        int g = van.Gear;
        if (lastGear != int.MinValue && g != lastGear)
            Sfx.PlayAt("Van_GearShift", transform.TransformPoint(gearboxLocal), 0.75f, 2f, 22f);
        lastGear = g;
    }

    private void Run(AudioSource s)
    {
        if (s.clip == null) return;
        if (s.volume > 0.001f) { if (!s.isPlaying) s.Play(); }
        else if (s.isPlaying) s.Stop();
    }
}
