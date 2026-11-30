using System;
using UnityEngine;

// One place to tune the lights inside the van (cab, room, cargo, desk lamp, screen glow).
// Change the sliders in the Inspector; it updates live, also outside play mode.
[ExecuteAlways]
public class VanInteriorLights : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public string name;
        public Light light;
        [Range(0f, 10f)] public float intensity = 1f;
    }

    [Tooltip("Multiplies every light below (quick way to make the whole inside brighter or darker).")]
    [Range(0f, 3f)] [SerializeField] private float master = 1f;
    [SerializeField] private Entry[] lights;

    private void OnValidate() => Apply();
    private void OnEnable() => Apply();

    private void Apply()
    {
        if (lights == null) return;
        foreach (var e in lights)
        {
            if (e != null && e.light != null)
                e.light.intensity = e.intensity * master;
        }
    }
}
