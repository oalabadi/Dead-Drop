using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Player options, saved in PlayerPrefs. Anything that cares listens to Changed.
public static class GameSettings
{
    private const string SensitivityKey = "settings.sensitivity";
    private const string FovKey = "settings.fov";
    private const string VolumeKey = "settings.volume";
    private const string FullscreenKey = "settings.fullscreen";
    private const string BindingsKey = "settings.bindings";
    private const string ShowFpsKey = "settings.showFps";
    private const string ShowPingKey = "settings.showPing";

    public const float MinSensitivity = 0.1f, MaxSensitivity = 3f;
    public const float MinFov = 60f, MaxFov = 100f;

    public static float Sensitivity { get; private set; } = 1f;   // multiplier on the base look speed
    public static float Fov { get; private set; } = 70f;
    public static float Volume { get; private set; } = 1f;
    public static bool Fullscreen { get; private set; } = true;
    public static bool ShowFps { get; private set; } = true;    // "FPS: 60" at the top right
    public static bool ShowPing { get; private set; } = true;   // "PING: 42ms" under it (players who joined)

    public static event Action Changed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Load()
    {
        Sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        Fov = PlayerPrefs.GetFloat(FovKey, 70f);
        Volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        Fullscreen = PlayerPrefs.GetInt(FullscreenKey, 1) == 1;
        ShowFps = PlayerPrefs.GetInt(ShowFpsKey, 1) == 1;
        ShowPing = PlayerPrefs.GetInt(ShowPingKey, 1) == 1;
        Apply();
    }

    public static void SetSensitivity(float value)
    {
        Sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
        PlayerPrefs.SetFloat(SensitivityKey, Sensitivity);
        Changed?.Invoke();
    }

    public static void SetFov(float value)
    {
        Fov = Mathf.Clamp(value, MinFov, MaxFov);
        PlayerPrefs.SetFloat(FovKey, Fov);
        Changed?.Invoke();
    }

    public static void SetVolume(float value)
    {
        Volume = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(VolumeKey, Volume);
        Apply();
        Changed?.Invoke();
    }

    public static void SetFullscreen(bool value)
    {
        Fullscreen = value;
        PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
        Apply();
        Changed?.Invoke();
    }

    public static void SetShowFps(bool value)
    {
        ShowFps = value;
        PlayerPrefs.SetInt(ShowFpsKey, value ? 1 : 0);
        Changed?.Invoke();
    }

    public static void SetShowPing(bool value)
    {
        ShowPing = value;
        PlayerPrefs.SetInt(ShowPingKey, value ? 1 : 0);
        Changed?.Invoke();
    }

    public static void SaveBindings(InputActionAsset actions)
    {
        PlayerPrefs.SetString(BindingsKey, actions.SaveBindingOverridesAsJson());
        PlayerPrefs.Save();
    }

    public static void LoadBindings(InputActionAsset actions)
    {
        string json = PlayerPrefs.GetString(BindingsKey, string.Empty);
        if (!string.IsNullOrEmpty(json))
            actions.LoadBindingOverridesFromJson(json);
    }

    public static void ResetBindings(InputActionAsset actions)
    {
        actions.RemoveAllBindingOverrides();
        PlayerPrefs.DeleteKey(BindingsKey);
    }

    private static void Apply()
    {
        AudioListener.volume = Volume;
#if !UNITY_EDITOR
        Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
#endif
    }
}
