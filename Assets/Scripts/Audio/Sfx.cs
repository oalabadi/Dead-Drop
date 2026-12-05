using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

// Plays the game's sounds by name. Clips come from Assets/Sounds: "Footstep_Walk" picks one of
// Footstep_Walk_01, _02... at random, so variants can be added just by dropping in more files.
public static class Sfx
{
    private static Dictionary<string, List<AudioClip>> map;
    private static Transform root;
    private static readonly List<AudioSource> pool = new List<AudioSource>();
    private static readonly Regex Variant = new Regex(@"_\d+$");

    private static void Load()
    {
        if (map != null) return;
        map = new Dictionary<string, List<AudioClip>>();
        var lib = Resources.Load<SoundLibrary>("SoundLibrary");
        if (lib == null) return;
        foreach (var c in lib.clips)
        {
            if (c == null) continue;
            Add(c.name, c);
            string group = Variant.Replace(c.name, "");
            if (group != c.name) Add(group, c);
        }
    }

    private static void Add(string key, AudioClip c)
    {
        if (!map.TryGetValue(key, out var list)) map[key] = list = new List<AudioClip>();
        list.Add(c);
    }

    public static AudioClip Clip(string name)
    {
        Load();
        return map.TryGetValue(name, out var l) && l.Count > 0 ? l[Random.Range(0, l.Count)] : null;
    }

    // Flat (same loudness everywhere): menus, money, missions.
    public static AudioSource Play2D(string name, float volume = 1f, float pitch = 1f)
    {
        var clip = Clip(name);
        if (clip == null) return null;
        var s = Source();
        s.transform.position = Vector3.zero;
        s.spatialBlend = 0f;
        return Fire(s, clip, volume, pitch);
    }

    // In the world: fades with distance.
    public static AudioSource PlayAt(string name, Vector3 pos, float volume = 1f, float minDist = 2f, float maxDist = 30f, float pitchJitter = 0.05f)
    {
        var clip = Clip(name);
        if (clip == null) return null;
        var s = Source();
        s.transform.position = pos;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = minDist;
        s.maxDistance = maxDist;
        return Fire(s, clip, volume, 1f + Random.Range(-pitchJitter, pitchJitter));
    }

    private static AudioSource Fire(AudioSource s, AudioClip clip, float volume, float pitch)
    {
        s.clip = clip;
        s.volume = Mathf.Clamp01(volume);
        s.pitch = pitch;
        s.Play();
        return s;
    }

    private static AudioSource Source()
    {
        if (root == null)
        {
            var go = new GameObject("Sfx");
            Object.DontDestroyOnLoad(go);
            root = go.transform;
            pool.Clear();
        }
        AudioSource oldest = null;
        foreach (var s in pool)
        {
            if (s == null) continue;
            if (!s.isPlaying) return s;
            if (oldest == null || s.time / Mathf.Max(0.01f, s.clip.length) > oldest.time / Mathf.Max(0.01f, oldest.clip.length)) oldest = s;
        }
        if (pool.Count >= 40 && oldest != null) { oldest.Stop(); return oldest; }
        var o = new GameObject("Sound");
        o.transform.SetParent(root, false);
        var src = o.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.dopplerLevel = 0f;
        src.spread = 30f;
        pool.Add(src);
        return src;
    }
}
