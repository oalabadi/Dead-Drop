using UnityEngine;

// Put on the sun light. Keeps the dawn skybox's sun disk where the light comes from,
// so rotating the light in the editor moves the sun in the sky too.
[ExecuteAlways]
[RequireComponent(typeof(Light))]
public class SunSkyLink : MonoBehaviour
{
    private static readonly int SunDir = Shader.PropertyToID("_SunDir");

    private void OnEnable() => Apply();
    private void Update()
    {
        if (transform.hasChanged) { Apply(); transform.hasChanged = false; }
    }

    private void Apply()
    {
        var sky = RenderSettings.skybox;
        if (sky != null && sky.HasProperty(SunDir))
            sky.SetVector(SunDir, -transform.forward);
    }
}
