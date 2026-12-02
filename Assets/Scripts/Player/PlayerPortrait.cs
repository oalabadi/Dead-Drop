using UnityEngine;

// Takes a small photo of a player's face (with whatever they're wearing) into a texture.
// Used for the MISSING poster and the end-of-day screen. Runs on each machine locally.
public static class PlayerPortrait
{
    private const int Layer = 31;

    public static RenderTexture Capture(GameObject body, int size = 256)
    {
        if (body == null) return null;
        Transform head = null;
        foreach (var t in body.GetComponentsInChildren<Transform>(true))
            if (t.name == "Head") { head = t; break; }
        var renderers = body.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return null;

        // Show the whole body to the photo camera only (own head is normally hidden from your own view).
        var layers = new int[renderers.Length];
        var shadow = new UnityEngine.Rendering.ShadowCastingMode[renderers.Length];
        var enabled = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            layers[i] = r.gameObject.layer; shadow[i] = r.shadowCastingMode; enabled[i] = r.enabled;
            r.gameObject.layer = Layer; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.enabled = true;
        }

        var root = body.transform.root;
        Vector3 face = head != null ? head.position + Vector3.up * 0.06f : root.position + Vector3.up * 1.4f;
        Vector3 fwd = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;

        var camGo = new GameObject("Portrait Camera");
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.cullingMask = 1 << Layer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.16f, 0.17f);
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 5f;
        camGo.transform.position = face + fwd * 0.75f + Vector3.up * 0.03f;
        camGo.transform.LookAt(face);

        var lightGo = new GameObject("Portrait Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 3f;
        light.intensity = 2.2f;
        light.color = new Color(1f, 0.95f, 0.88f);
        lightGo.transform.position = face + fwd * 0.9f + Vector3.up * 0.4f + Vector3.Cross(Vector3.up, fwd) * 0.3f;

        var rt = new RenderTexture(size, size, 24) { name = "Portrait" };
        cam.targetTexture = rt;
        cam.Render();
        cam.targetTexture = null;

        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(lightGo);
        for (int i = 0; i < renderers.Length; i++)
        {
            var r = renderers[i];
            if (r == null) continue;
            r.gameObject.layer = layers[i]; r.shadowCastingMode = shadow[i]; r.enabled = enabled[i];
        }
        return rt;
    }
}
