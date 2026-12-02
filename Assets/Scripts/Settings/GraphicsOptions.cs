using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Graphics settings: a preset (Low / Medium / High / Ultra) or any mix of the single options
// (Custom). Saved in PlayerPrefs and applied to the render pipeline, every camera and every
// post-processing volume, including ones that appear later (a new map, your own camera).
public static class GraphicsOptions
{
    public enum Preset { Low, Medium, High, Ultra, Custom }

    public static readonly string[] PresetNames = { "LOW", "MEDIUM", "HIGH", "ULTRA", "CUSTOM" };
    public static readonly int[] FrameLimits = { 30, 60, 120, 144, 0 };          // 0 = unlimited
    public static readonly string[] FrameLimitNames = { "30", "60", "120", "144", "UNLIMITED" };
    public static readonly string[] ShadowNames = { "OFF", "LOW", "MEDIUM", "HIGH", "ULTRA" };
    public static readonly string[] AntiAliasNames = { "OFF", "FXAA", "SMAA" };
    public static readonly string[] TextureNames = { "QUARTER", "HALF", "FULL" };

    [Serializable]
    private class Data
    {
        public int preset = (int)Preset.High;
        public bool vsync = true;
        public int frameLimit = 1;          // index into FrameLimits
        public float renderScale = 1f;      // 0.5 - 1
        public int shadows = 3;             // ShadowNames
        public int antiAlias = 1;           // AntiAliasNames
        public int textures = 2;            // TextureNames
        public float drawDistance = 600f;   // metres
        public bool bloom = true;
        public bool motionBlur = true;
    }

    private const string Key = "settings.graphics";
    public const float MinDrawDistance = 150f, MaxDrawDistance = 1200f;
    private static Data d = new Data();

    public static event Action Changed;

    public static Preset CurrentPreset => (Preset)d.preset;
    public static bool VSync => d.vsync;
    public static int FrameLimit => d.frameLimit;
    public static float RenderScale => d.renderScale;
    public static int Shadows => d.shadows;
    public static int AntiAlias => d.antiAlias;
    public static int Textures => d.textures;
    public static float DrawDistance => d.drawDistance;
    public static bool Bloom => d.bloom;
    public static bool MotionBlur => d.motionBlur;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        string json = PlayerPrefs.GetString(Key, "");
        if (!string.IsNullOrEmpty(json))
        {
            try { d = JsonUtility.FromJson<Data>(json) ?? new Data(); } catch { d = new Data(); }
        }
        else SetPresetValues(Preset.High);
        var runner = new GameObject("Graphics Options");
        UnityEngine.Object.DontDestroyOnLoad(runner);
        runner.hideFlags = HideFlags.HideInHierarchy;
        runner.AddComponent<Runner>();
        SceneManager.sceneLoaded += (s, m) => ApplyToScene();
        Apply();
    }

    // ---- presets ----

    public static void SetPreset(Preset p)
    {
        if (p == Preset.Custom) { d.preset = (int)p; Save(); return; }
        SetPresetValues(p);
        Save();
    }

    private static void SetPresetValues(Preset p)
    {
        d.preset = (int)p;
        switch (p)
        {
            case Preset.Low:
                d.renderScale = 0.7f; d.shadows = 0; d.antiAlias = 0; d.textures = 1; d.drawDistance = 250f; d.bloom = false; d.motionBlur = false; break;
            case Preset.Medium:
                d.renderScale = 0.85f; d.shadows = 2; d.antiAlias = 1; d.textures = 2; d.drawDistance = 400f; d.bloom = true; d.motionBlur = false; break;
            case Preset.High:
                d.renderScale = 1f; d.shadows = 3; d.antiAlias = 1; d.textures = 2; d.drawDistance = 600f; d.bloom = true; d.motionBlur = true; break;
            case Preset.Ultra:
                d.renderScale = 1f; d.shadows = 4; d.antiAlias = 2; d.textures = 2; d.drawDistance = 1000f; d.bloom = true; d.motionBlur = true; break;
        }
    }

    // ---- single options (switch the preset to Custom) ----

    public static void SetVSync(bool v) { d.vsync = v; Save(); }   // not part of the presets
    public static void SetFrameLimit(int i) { d.frameLimit = Mathf.Clamp(i, 0, FrameLimits.Length - 1); Save(); }
    public static void SetRenderScale(float v) { d.renderScale = Mathf.Clamp(v, 0.5f, 1f); Custom(); }
    public static void SetShadows(int i) { d.shadows = Mathf.Clamp(i, 0, ShadowNames.Length - 1); Custom(); }
    public static void SetAntiAlias(int i) { d.antiAlias = Mathf.Clamp(i, 0, AntiAliasNames.Length - 1); Custom(); }
    public static void SetTextures(int i) { d.textures = Mathf.Clamp(i, 0, TextureNames.Length - 1); Custom(); }
    public static void SetDrawDistance(float v) { d.drawDistance = Mathf.Clamp(v, MinDrawDistance, MaxDrawDistance); Custom(); }
    public static void SetBloom(bool v) { d.bloom = v; Custom(); }
    public static void SetMotionBlur(bool v) { d.motionBlur = v; Custom(); }

    private static void Custom()
    {
        d.preset = (int)Preset.Custom;
        Save();
    }

    private static void Save()
    {
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(d));
        Apply();
        Changed?.Invoke();
    }

    // ---- applying ----

    private static void Apply()
    {
        QualitySettings.vSyncCount = d.vsync ? 1 : 0;
        Application.targetFrameRate = d.vsync ? -1 : (FrameLimits[d.frameLimit] > 0 ? FrameLimits[d.frameLimit] : -1);
        QualitySettings.globalTextureMipmapLimit = 2 - d.textures;   // FULL = 0

        // The pipeline asset is a project file: only change it in a build, never while editing.
#if !UNITY_EDITOR
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null)
        {
            urp.renderScale = d.renderScale;
            urp.shadowDistance = new[] { 0f, 30f, 60f, 100f, 150f }[d.shadows];
            urp.mainLightShadowmapResolution = new[] { 1024, 1024, 2048, 2048, 4096 }[d.shadows];
            urp.shadowCascadeCount = new[] { 1, 1, 2, 2, 4 }[d.shadows];
        }
#endif
        ApplyToScene();
    }

    // Cameras and post-processing (run again whenever new ones show up).
    public static void ApplyToScene()
    {
        foreach (var cam in Camera.allCameras) ApplyToCamera(cam);
        foreach (var vol in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (!vol.isGlobal || vol.sharedProfile == null) continue;
            var profile = Application.isPlaying ? vol.profile : vol.sharedProfile;   // a per-volume copy while playing
            if (profile.TryGet<UnityEngine.Rendering.Universal.Bloom>(out var bloom)) bloom.active = d.bloom;
            if (profile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var blur)) blur.active = d.motionBlur;
        }
    }

    private static void ApplyToCamera(Camera cam)
    {
        if (cam == null || cam.targetTexture != null) return;   // leave render-to-texture cameras (portraits, maps) alone
        cam.farClipPlane = d.drawDistance;
        var data = cam.GetComponent<UniversalAdditionalCameraData>();
        if (data != null)
        {
            data.antialiasing = d.antiAlias == 0 ? AntialiasingMode.None
                              : d.antiAlias == 1 ? AntialiasingMode.FastApproximateAntialiasing
                              : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.renderShadows = d.shadows > 0;
        }
    }

    // Keeps new cameras (your player camera after spawning, the spectator camera...) in line.
    private class Runner : MonoBehaviour
    {
        private float next;
        private void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1f;
            foreach (var cam in Camera.allCameras) ApplyToCamera(cam);
        }
    }
}
