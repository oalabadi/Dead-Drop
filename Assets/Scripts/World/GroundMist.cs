using UnityEngine;

// Slow drifting puffs of mist low over the ground, always around whoever is looking (the main
// camera). Purely visual and local, every player sees their own. Put one in a map scene.
public class GroundMist : MonoBehaviour
{
    [SerializeField] private Material material;
    [Tooltip("Mist fills a square this far out from the camera on each side (m).")]
    [SerializeField] private float radius = 40f;
    [SerializeField] private int maxPuffs = 90;
    [Tooltip("Puff size range (m).")]
    [SerializeField] private Vector2 size = new Vector2(7f, 13f);
    [Tooltip("Height of the puffs above the ground under the camera (m).")]
    [SerializeField] private Vector2 height = new Vector2(-0.5f, 1.6f);
    [SerializeField] private Vector3 wind = new Vector3(0.35f, 0f, 0.15f);
    [SerializeField] private Color tint = new Color(0.55f, 0.6f, 0.72f, 1f);

    private ParticleSystem ps;
    private Transform cam;
    private ParticleSystem.Particle[] buf;
    private float lastGround;

    private void Awake()
    {
        var go = new GameObject("Mist Particles");
        go.transform.SetParent(transform, false);
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 28f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = tint;
        main.maxParticles = maxPuffs;
        main.prewarm = true;

        var emission = ps.emission;
        emission.rateOverTime = maxPuffs / 23f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(radius * 2f, Mathf.Max(0.01f, height.y - height.x), radius * 2f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(wind.x * 0.6f, wind.x * 1.4f);
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0.03f);
        vel.z = new ParticleSystem.MinMaxCurve(wind.z * 0.6f, wind.z * 1.4f);

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);

        // fade in, hang around, fade out
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortMode = ParticleSystemSortMode.Distance;
        r.maxParticleSize = 1.2f;
    }

    private void LateUpdate()
    {
        if (cam == null)
        {
            var c = Camera.main;
            if (c == null) return;
            cam = c.transform;
            lastGround = GroundUnder(cam.position);
            ps.transform.position = new Vector3(cam.position.x, lastGround + (height.x + height.y) * 0.5f, cam.position.z);
            ps.Play();
            return;
        }

        var p = cam.position;
        float ground = Mathf.Lerp(lastGround, GroundUnder(p), Time.deltaTime * 3f);
        float dy = ground - lastGround;
        lastGround = ground;
        ps.transform.position = new Vector3(p.x, ground + (height.x + height.y) * 0.5f, p.z);

        // Puffs that fall out of the square around the camera come back in on the other side,
        // so the mist stays just as thick when you drive fast. They follow the ground height too.
        if (buf == null || buf.Length < ps.main.maxParticles) buf = new ParticleSystem.Particle[ps.main.maxParticles];
        int n = ps.GetParticles(buf);
        float side = radius * 2f;
        for (int i = 0; i < n; i++)
        {
            var q = buf[i].position;
            float dx = q.x - p.x, dz = q.z - p.z;
            if (dx > radius) q.x -= side; else if (dx < -radius) q.x += side;
            if (dz > radius) q.z -= side; else if (dz < -radius) q.z += side;
            q.y += dy;
            buf[i].position = q;
        }
        ps.SetParticles(buf, n);

        FeedLights(p);
    }

    // ---- lights the mist glows with (nearest lamps, headlights, flashlights) ----

    private const int MaxLights = 12;
    private static readonly int LightPosId = Shader.PropertyToID("_MistLightPos");
    private static readonly int LightColorId = Shader.PropertyToID("_MistLightColor");
    private static readonly int LightDirId = Shader.PropertyToID("_MistLightDir");
    private static readonly int LightCountId = Shader.PropertyToID("_MistLightCount");
    private static readonly int AmbientId = Shader.PropertyToID("_MistAmbient");
    private readonly Vector4[] lPos = new Vector4[MaxLights];
    private readonly Vector4[] lColor = new Vector4[MaxLights];
    private readonly Vector4[] lDir = new Vector4[MaxLights];
    private readonly System.Collections.Generic.List<Light> pick = new System.Collections.Generic.List<Light>();
    private Light[] allLights = new Light[0];
    private float nextScan;

    private void FeedLights(Vector3 camPos)
    {
        // lights come and go (players, vans, flashlights), so look for them again now and then
        if (Time.time >= nextScan)
        {
            nextScan = Time.time + 1f;
            allLights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        }

        pick.Clear();
        float reach = radius + 20f;
        foreach (var l in allLights)
        {
            if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;
            if (l.type != LightType.Spot && l.type != LightType.Point) continue;
            if (l.range < 4f) continue; // tiny cab/screen lights don't matter
            if ((l.transform.position - camPos).sqrMagnitude > reach * reach) continue;
            pick.Add(l);
        }
        pick.Sort((a, b) => (a.transform.position - camPos).sqrMagnitude.CompareTo((b.transform.position - camPos).sqrMagnitude));

        int n = Mathf.Min(MaxLights, pick.Count);
        for (int i = 0; i < n; i++)
        {
            var l = pick[i];
            var c = l.color.linear * l.intensity;
            lPos[i] = new Vector4(l.transform.position.x, l.transform.position.y, l.transform.position.z, l.range);
            lColor[i] = new Vector4(c.r, c.g, c.b, 0f);
            var f = l.transform.forward;
            float cosOuter = l.type == LightType.Spot ? Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad) : -2f;
            lDir[i] = new Vector4(f.x, f.y, f.z, cosOuter);
        }
        Shader.SetGlobalVectorArray(LightPosId, lPos);
        Shader.SetGlobalVectorArray(LightColorId, lColor);
        Shader.SetGlobalVectorArray(LightDirId, lDir);
        Shader.SetGlobalFloat(LightCountId, n);

        var amb = RenderSettings.ambientSkyColor.linear;
        var sun = RenderSettings.sun;
        if (sun != null) amb += sun.color.linear * (sun.intensity * 0.15f);
        Shader.SetGlobalVector(AmbientId, new Vector4(amb.r, amb.g, amb.b, 0f));
    }

    private static float GroundUnder(Vector3 p)
    {
        if (Physics.Raycast(p, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return p.y - 1.6f;
    }
}
