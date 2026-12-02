using UnityEngine;

// A tall light beam that turns on (for everyone) once the day's quota is met, so players can find
// their way to the factory. Put it on an empty at the factory sign; the beam goes straight up from there.
public class QuotaBeam : MonoBehaviour
{
    [SerializeField] private Material beamMaterial;
    [SerializeField] private float height = 220f;
    [SerializeField] private float width = 3f;

    private GameObject beam;
    private Light glow;

    private void Awake()
    {
        beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beam.name = "Beam";
        Destroy(beam.GetComponent<Collider>());
        beam.transform.SetParent(transform, false);
        // Cylinder is 2 units tall, centred: lift it so it starts at this object.
        beam.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
        beam.transform.localScale = new Vector3(width, height * 0.5f, width);
        var r = beam.GetComponent<MeshRenderer>();
        r.sharedMaterial = beamMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.allowOcclusionWhenDynamic = false;   // seen from across the map

        var l = new GameObject("Glow");
        l.transform.SetParent(transform, false);
        l.transform.localPosition = Vector3.up * 2f;
        glow = l.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.range = 25f;
        glow.intensity = 6f;
        glow.color = beamMaterial != null ? beamMaterial.GetColor("_Color") : new Color(1f, 0.6f, 0.15f);
        glow.shadows = LightShadows.None;
        Show(false);
    }

    private void Update()
    {
        var g = GameState.Instance;
        bool on = g != null && g.IsSpawned && g.QuotaMet;
        if (on != beam.activeSelf) Show(on);
    }

    private void Show(bool on)
    {
        beam.SetActive(on);
        glow.enabled = on;
    }
}
