using System;
using UnityEngine;

// Voice chat options (Settings > AUDIO), kept in PlayerPrefs.
public static class VoiceSettings
{
    public enum VoiceMode { OpenMic, PushToTalk }

    private const string VolumeKey = "voice.volume";
    private const string ModeKey = "voice.mode";
    private const string DeviceKey = "voice.device";
    private const string MutedKey = "voice.muted";
    private const string MicGainKey = "voice.micGain";

    public static float Volume { get; private set; } = 1f;      // how loud the others are
    public static float MicGain { get; private set; } = 1f;     // how loud you are
    public static VoiceMode Mode { get; private set; } = VoiceMode.OpenMic;
    public static string Device { get; private set; } = "";      // "" = Windows default
    public static bool Muted { get; private set; }

    public static event Action Changed;

    static VoiceSettings()
    {
        Volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        MicGain = PlayerPrefs.GetFloat(MicGainKey, 1f);
        Mode = (VoiceMode)PlayerPrefs.GetInt(ModeKey, 0);
        Device = PlayerPrefs.GetString(DeviceKey, "");
        Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
    }

    public static void SetVolume(float v) { Volume = Mathf.Clamp(v, 0f, 2f); PlayerPrefs.SetFloat(VolumeKey, Volume); Changed?.Invoke(); }
    public static void SetMicGain(float v) { MicGain = Mathf.Clamp(v, 0f, 3f); PlayerPrefs.SetFloat(MicGainKey, MicGain); Changed?.Invoke(); }
    public static void SetMode(VoiceMode m) { Mode = m; PlayerPrefs.SetInt(ModeKey, (int)m); Changed?.Invoke(); }
    public static void SetDevice(string d) { Device = d ?? ""; PlayerPrefs.SetString(DeviceKey, Device); Changed?.Invoke(); }
    public static void SetMuted(bool m) { Muted = m; PlayerPrefs.SetInt(MutedKey, m ? 1 : 0); Changed?.Invoke(); }
}
