using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Placeholder sounds, synthesised as foley (filtered noise, resonances, room tails), written to
// Assets/Sounds as plain WAVs. Replace any of them with a real recording of the same name
// (any format Unity reads) and the game picks it up. "Generate Missing" never overwrites a file.
public static class SoundSynth
{
    private const int SR = 44100;
    public const string Dir = "Assets/Sounds";

    [MenuItem("Tools/Dead Drop/Sounds/Generate Missing Sounds")]
    public static void GenerateMissing() => Generate(false);

    public static void Generate(bool overwrite)
    {
        Directory.CreateDirectory(Dir);
        var jobs = new List<KeyValuePair<string, Func<float[]>>>();
        for (int i = 0; i < 4; i++)
        {
            int k = i;
            jobs.Add(Job("Footstep_Walk_0" + (k + 1), () => Footstep(100 + k, false)));
            jobs.Add(Job("Footstep_Run_0" + (k + 1), () => Footstep(200 + k, true)));
        }
        jobs.Add(Job("Van_Idle", () => Engine(850f, false, 7)));
        jobs.Add(Job("Van_Engine", () => Engine(2000f, true, 8)));
        jobs.Add(Job("Van_GearShift", () => GearShift(9)));
        for (int i = 0; i < 3; i++) { int k = i; jobs.Add(Job("Van_Crash_0" + (k + 1), () => Crash(300 + k))); }
        jobs.Add(Job("Mission_Accept", MissionAccept));
        jobs.Add(Job("Mission_Abandon", MissionAbandon));
        jobs.Add(Job("Mission_Complete", MissionComplete));
        jobs.Add(Job("Shop_Buy", ShopBuy));
        jobs.Add(Job("Upgrade_Buy", UpgradeBuy));

        int made = 0;
        foreach (var j in jobs)
        {
            if (!overwrite && Exists(j.Key)) continue;
            WriteWav(Path.Combine(Dir, j.Key + ".wav"), Normalize(j.Value(), 0.89f));
            made++;
        }
        AssetDatabase.Refresh();
        SoundLibraryLinker.Relink();
        Debug.Log("Sounds: wrote " + made + " placeholder clip(s) to " + Dir);
    }

    private static KeyValuePair<string, Func<float[]>> Job(string n, Func<float[]> f) => new KeyValuePair<string, Func<float[]>>(n, f);

    private static bool Exists(string name)
    {
        foreach (var f in Directory.GetFiles(Dir))
            if (Path.GetFileNameWithoutExtension(f) == name && !f.EndsWith(".meta")) return true;
        return false;
    }

    // ================= sounds =================

    // A boot on gritty ground: heel thump, toe, and a scatter of grit.
    private static float[] Footstep(int seed, bool run)
    {
        var g = new Rng(seed);
        float len = run ? 0.34f : 0.4f;
        var o = new float[Samples(len)];
        float heel = run ? 1f : 0.8f;
        Thump(o, 0f, run ? 230f : 180f, heel, run ? 0.03f : 0.038f, g, 85f);
        float toeT = run ? g.R(0.035f, 0.055f) : g.R(0.075f, 0.1f);
        Thump(o, toeT, 320f, heel * 0.45f, 0.025f, g, 110f);
        var bank = Band(g, Samples(0.5f), 1800f, 6500f);
        int grains = run ? 75 : 45;
        for (int k = 0; k < grains; k++)
        {
            float t0 = Mathf.Pow(g.U(), 1.7f) * (run ? 0.15f : 0.19f) + (g.U() < 0.35f ? toeT : 0f);
            float amp = g.R(0.04f, 0.2f) * Mathf.Exp(-t0 / 0.13f) * (run ? 1.2f : 1f);
            Grain(o, bank, g, t0, g.R(0.0008f, 0.0045f), amp);
        }
        // a little scuff on the run
        if (run) Scuff(o, g, 0.0f, 0.06f, 0.08f);
        o = Hp(o, 45f);
        return Reverb(o, 0.07f, 0.55f, 0.4f, 0.15f);
    }

    // An engine loop at a fixed rpm: 4 cylinders, 2 firings per turn, crossfaded to loop cleanly.
    private static float[] Engine(float rpm, bool load, int seed)
    {
        var g = new Rng(seed);
        float fire = rpm / 60f * 2f;
        int interval = Mathf.RoundToInt(SR / fire);
        int firings = Mathf.CeilToInt(2.4f * fire / 4f) * 4;
        int L = interval * firings, X = interval * 8;
        var buf = new float[L + X + interval * 4];
        float[] cyl = { 1f, 0.84f, 0.95f, 0.78f };
        var noise = Band(g, buf.Length, 60f, load ? 2200f : 1100f);
        for (int f = 0; f * interval < buf.Length; f++)
        {
            int start = f * interval + Mathf.RoundToInt(g.R(-0.015f, 0.015f) * interval);
            if (start < 0) start = 0;
            float a = cyl[f % 4] * g.R(0.92f, 1.08f);
            float t0 = start / (float)SR;
            Mode(buf, t0, load ? 105f : 88f, a * 0.9f, load ? 0.016f : 0.022f);
            Mode(buf, t0, load ? 300f : 230f, a * 0.35f, load ? 0.009f : 0.01f);
            if (load) Mode(buf, t0, 620f * g.R(0.97f, 1.03f), a * 0.12f, 0.006f);
            // the exhaust breath of each firing
            int n = Samples(load ? 0.014f : 0.009f);
            for (int i = 0; i < n * 4 && start + i < buf.Length; i++)
                buf[start + i] += noise[start + i] * a * (load ? 0.55f : 0.3f) * Mathf.Exp(-i / (float)n);
            // valve tick
            if (!load && f % 2 == 0) Mode(buf, t0 + 0.004f, 3800f * g.R(0.95f, 1.05f), 0.025f, 0.0015f);
        }
        // turning mass: a soft tone at the rev rate
        float rev = rpm / 60f;
        for (int i = 0; i < buf.Length; i++) buf[i] += Mathf.Sin(2f * Mathf.PI * rev * i / SR) * (load ? 0.08f : 0.12f);
        if (load)
        {
            // intake roar, pumping with the firings
            var roar = Band(g, buf.Length, 250f, 900f);
            for (int i = 0; i < buf.Length; i++)
            {
                float ph = (i % interval) / (float)interval;
                buf[i] += roar[i] * 0.22f * (0.55f + 0.45f * Mathf.Exp(-ph * 4f));
            }
        }
        buf = Lp(buf, load ? 2600f : 1500f);
        buf = Hp(buf, 32f);
        for (int i = 0; i < buf.Length; i++) buf[i] = (float)Math.Tanh(buf[i] * (load ? 1.6f : 1.2f));
        // loop: skip the start-up, crossfade the end into the beginning
        int off = interval * 4;
        var o = new float[L];
        for (int i = 0; i < L; i++)
        {
            float v = buf[off + i];
            if (i < X)
            {
                float k = i / (float)X;
                v = v * k + buf[off + L + i] * (1f - k);
            }
            o[i] = v;
        }
        return o;
    }

    // A heavy lever dropping into gear: clunk, metal click, then the gate settling.
    private static float[] GearShift(int seed)
    {
        var g = new Rng(seed);
        var o = new float[Samples(0.5f)];
        Thump(o, 0f, 260f, 0.9f, 0.05f, g, 60f);
        Metal(o, g, 0.004f, new[] { 1870f, 2930f, 3320f, 4410f }, 0.28f, 0.02f, 0.06f);
        Thump(o, 0.085f, 320f, 0.5f, 0.035f, g, 75f);
        Metal(o, g, 0.088f, new[] { 1650f, 2610f, 3900f }, 0.16f, 0.015f, 0.045f);
        var bank = Band(g, Samples(0.3f), 1000f, 3200f);
        for (int k = 0; k < 14; k++) Grain(o, bank, g, g.R(0.01f, 0.16f), g.R(0.001f, 0.004f), g.R(0.02f, 0.07f));
        o = Hp(o, 40f);
        return Reverb(o, 0.1f, 0.5f, 0.45f, 0.2f);
    }

    // Metal on something solid: the hit, the boom, panels ringing and bits falling.
    private static float[] Crash(int seed)
    {
        var g = new Rng(seed);
        var o = new float[Samples(2.6f)];
        // the hit: broadband, darkening fast
        var hit = new float[Samples(0.4f)];
        for (int i = 0; i < hit.Length; i++) hit[i] = g.N() * Mathf.Exp(-i / (float)Samples(0.07f)) * Mathf.Min(1f, i / 30f);
        var lp = new Biquad();
        for (int i = 0; i < hit.Length; i++)
        {
            if (i % 32 == 0) lp.SetLp(Mathf.Lerp(9000f, 900f, Mathf.Min(1f, i / (float)Samples(0.18f))), 0.7f);
            o[i] += lp.Run(hit[i]) * 1.1f;
        }
        // boom
        float ph = 0f;
        for (int i = 0; i < Samples(1f); i++)
        {
            float t = i / (float)SR;
            ph += 2f * Mathf.PI * Mathf.Lerp(52f, 33f, Mathf.Min(1f, t / 0.3f)) / SR;
            o[i] += Mathf.Sin(ph) * 0.9f * Mathf.Exp(-t / 0.3f);
        }
        Thump(o, 0f, 140f, 1.2f, 0.18f, g, 0f);
        // panels ringing (inharmonic, slightly detuned pairs so they beat)
        for (int k = 0; k < 9; k++)
        {
            float f = Mathf.Exp(g.R(Mathf.Log(160f), Mathf.Log(2600f)));
            float a = g.R(0.06f, 0.22f), d = g.R(0.18f, 0.9f);
            Mode(o, g.R(0f, 0.012f), f, a, d);
            Mode(o, g.R(0f, 0.012f), f * 1.004f, a * 0.7f, d);
        }
        // crunch
        var bank = Band(g, Samples(0.6f), 900f, 6500f);
        for (int k = 0; k < 160; k++)
        {
            float t0 = Mathf.Pow(g.U(), 2f) * 0.35f;
            Grain(o, bank, g, t0, g.R(0.001f, 0.008f), g.R(0.05f, 0.35f) * Mathf.Exp(-t0 / 0.15f));
        }
        // bits landing: glass tinkles and small thuds
        for (int k = 0; k < 26; k++)
        {
            float t0 = g.R(0.15f, 1.3f);
            Mode(o, t0, g.R(3000f, 8000f), g.R(0.02f, 0.08f) * Mathf.Exp(-(t0 - 0.15f) / 0.6f), g.R(0.02f, 0.07f));
        }
        for (int k = 0; k < 6; k++) Thump(o, g.R(0.25f, 1f), 400f, g.R(0.08f, 0.2f), 0.03f, g, 0f);
        for (int i = 0; i < o.Length; i++) o[i] = (float)Math.Tanh(o[i] * 1.3f);
        o = Hp(o, 28f);
        return Reverb(o, 0.22f, 0.82f, 0.35f, 0.8f);
    }

    // A rubber stamp on paper, then a low, dark bell.
    private static float[] MissionAccept()
    {
        var g = new Rng(11);
        var o = new float[Samples(2.4f)];
        Thump(o, 0f, 420f, 0.6f, 0.03f, g, 115f);
        Scuff(o, g, 0f, 0.04f, 0.05f);
        Bell(o, 0.05f, 293.7f, 0.5f, 1.4f);
        o = Hp(o, 40f);
        return Reverb(o, 0.3f, 0.84f, 0.35f, 1.2f);
    }

    // Two detuned tones sinking together, with a dull knock: something went wrong.
    private static float[] MissionAbandon()
    {
        var g = new Rng(12);
        var o = new float[Samples(2.4f)];
        Thump(o, 0f, 200f, 0.7f, 0.06f, g, 70f);
        float p1 = 0f, p2 = 0f;
        for (int i = 0; i < Samples(1.8f); i++)
        {
            float t = i / (float)SR;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t / 0.9f));
            p1 += 2f * Mathf.PI * Mathf.Lerp(196f, 131f, k) / SR;
            p2 += 2f * Mathf.PI * Mathf.Lerp(199f, 128.5f, k) / SR;
            float env = Mathf.Min(1f, t / 0.05f) * (t < 0.7f ? 1f : Mathf.Exp(-(t - 0.7f) / 0.35f));
            o[i] += (Mathf.Sin(p1) + 0.25f * Mathf.Sin(2f * p1) + Mathf.Sin(p2) * 0.8f) * 0.28f * env;
        }
        var rumble = Lp(Noise(g, Samples(1.8f)), 90f);
        for (int i = 0; i < rumble.Length; i++) o[i] += rumble[i] * 4f * Mathf.Exp(-i / (float)Samples(0.6f));
        o = Hp(o, 35f);
        return Reverb(o, 0.35f, 0.86f, 0.4f, 1.3f);
    }

    // The pay coming in: a warm two-note chime over a soft rustle of notes.
    private static float[] MissionComplete()
    {
        var g = new Rng(13);
        var o = new float[Samples(2.4f)];
        EPiano(o, 0f, 440f, 0.55f, 1.1f);
        EPiano(o, 0.15f, 659.3f, 0.5f, 1.3f);
        EPiano(o, 0.15f, 329.6f, 0.2f, 1.3f);
        Scuff(o, g, 0.02f, 0.3f, 0.06f);
        o = Hp(o, 60f);
        return Reverb(o, 0.26f, 0.8f, 0.35f, 1f);
    }

    // An old till: two key clicks, the drawer, and a small bell.
    private static float[] ShopBuy()
    {
        var g = new Rng(14);
        var o = new float[Samples(1.4f)];
        Metal(o, g, 0f, new[] { 2400f, 3700f }, 0.25f, 0.01f, 0.02f);
        Metal(o, g, 0.06f, new[] { 2300f, 3550f }, 0.2f, 0.01f, 0.02f);
        Thump(o, 0.12f, 300f, 0.7f, 0.05f, g, 90f);
        Scuff(o, g, 0.12f, 0.1f, 0.06f);
        Mode(o, 0.14f, 1318f, 0.22f, 0.5f);
        Mode(o, 0.14f, 1318f * 2.76f, 0.08f, 0.2f);
        Mode(o, 0.14f, 1318f * 5.4f, 0.03f, 0.08f);
        o = Hp(o, 50f);
        return Reverb(o, 0.15f, 0.7f, 0.4f, 0.6f);
    }

    // A ratchet tightening, then a wrench set down on metal.
    private static float[] UpgradeBuy()
    {
        var g = new Rng(15);
        var o = new float[Samples(1.4f)];
        for (int k = 0; k < 6; k++)
        {
            float t = k * 0.048f;
            Metal(o, g, t, new[] { 2200f, 3100f, 5000f }, 0.14f, 0.008f, 0.014f);
            Thump(o, t, 900f, 0.12f, 0.008f, g, 0f);
        }
        Metal(o, g, 0.34f, new[] { 520f, 1240f, 1990f, 2870f, 4100f }, 0.3f, 0.12f, 0.5f);
        Thump(o, 0.34f, 350f, 0.5f, 0.04f, g, 95f);
        o = Hp(o, 50f);
        return Reverb(o, 0.16f, 0.72f, 0.4f, 0.6f);
    }

    // ================= building blocks =================

    private static int Samples(float sec) => Mathf.Max(1, Mathf.RoundToInt(sec * SR));

    // A soft low impact: low-passed noise plus a short falling sine.
    private static void Thump(float[] o, float t0, float cutoff, float amp, float decay, Rng g, float sineHz)
    {
        int s = Samples(t0), n = Samples(decay * 6f);
        var f = new Biquad(); f.SetLp(cutoff, 0.8f);
        var f2 = new Biquad(); f2.SetLp(cutoff, 0.8f);
        float gain = 0.6f / Mathf.Sqrt(cutoff / (SR * 0.5f));   // keeps loudness roughly even across cutoffs
        float ph = 0f;
        for (int i = 0; i < n && s + i < o.Length; i++)
        {
            float t = i / (float)SR;
            float env = (t < 0.002f ? t / 0.002f : Mathf.Exp(-(t - 0.002f) / decay));
            o[s + i] += f2.Run(f.Run(g.N())) * gain * 0.35f * env * amp;
            if (sineHz > 0f)
            {
                ph += 2f * Mathf.PI * sineHz * (1f - 0.35f * Mathf.Min(1f, t / 0.05f)) / SR;
                o[s + i] += Mathf.Sin(ph) * 0.4f * amp * Mathf.Exp(-t / (decay * 1.2f));
            }
        }
    }

    // A dry brush of noise (paper, cloth, sole on grit).
    private static void Scuff(float[] o, Rng g, float t0, float len, float amp)
    {
        var bank = Band(g, Samples(len) + 10, 1500f, 7000f);
        int s = Samples(t0), n = Samples(len);
        for (int i = 0; i < n && s + i < o.Length; i++)
        {
            float k = i / (float)n;
            float flutter = 0.6f + 0.4f * Mathf.PerlinNoise(i / 400f, g.U() * 0.01f + 3f);
            o[s + i] += bank[i] * amp * Mathf.Sin(Mathf.PI * k) * flutter;
        }
    }

    // A tiny burst read out of a pre-filtered noise bank.
    private static void Grain(float[] o, float[] bank, Rng g, float t0, float dur, float amp)
    {
        int s = Samples(t0), n = Samples(dur), from = g.I(bank.Length - n * 3 - 1);
        for (int i = 0; i < n * 3 && s + i < o.Length; i++)
            o[s + i] += bank[from + i] * amp * Mathf.Exp(-i / (float)n) * Mathf.Min(1f, i / 8f);
    }

    // A decaying resonance.
    private static void Mode(float[] o, float t0, float freq, float amp, float decay)
    {
        int s = Samples(t0), n = Samples(decay * 7f);
        float w = 2f * Mathf.PI * freq / SR;
        for (int i = 0; i < n && s + i < o.Length; i++)
            o[s + i] += Mathf.Sin(w * i) * amp * Mathf.Exp(-i / (decay * SR)) * Mathf.Min(1f, i / 20f);
    }

    private static void Metal(float[] o, Rng g, float t0, float[] freqs, float amp, float dMin, float dMax)
    {
        foreach (var f in freqs) Mode(o, t0, f * g.R(0.98f, 1.02f), amp * g.R(0.5f, 1f), g.R(dMin, dMax));
    }

    // A struck bell: hum, prime, minor third, fifth, nominal and up, low partials ring longest.
    private static void Bell(float[] o, float t0, float f0, float amp, float decay)
    {
        float[] ratio = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.52f, 3f, 4.05f };
        float[] a = { 0.45f, 1f, 0.55f, 0.3f, 0.45f, 0.18f, 0.14f, 0.06f };
        for (int k = 0; k < ratio.Length; k++)
        {
            Mode(o, t0, f0 * ratio[k], amp * a[k] * 0.4f, decay / Mathf.Pow(ratio[k], 0.7f));
            Mode(o, t0, f0 * ratio[k] * 1.002f, amp * a[k] * 0.15f, decay / Mathf.Pow(ratio[k], 0.7f));
        }
    }

    // A soft electric-piano note (two-operator FM, the brightness fading out).
    private static void EPiano(float[] o, float t0, float f, float amp, float decay)
    {
        int s = Samples(t0), n = Samples(decay * 5f);
        for (int i = 0; i < n && s + i < o.Length; i++)
        {
            float t = i / (float)SR;
            float index = 1.6f * Mathf.Exp(-t / 0.25f);
            float m = Mathf.Sin(2f * Mathf.PI * f * t) * index;
            float c = Mathf.Sin(2f * Mathf.PI * f * t + m) + 0.15f * Mathf.Sin(2f * Mathf.PI * f * 2f * t);
            float env = Mathf.Min(1f, t / 0.006f) * Mathf.Exp(-t / decay);
            o[s + i] += c * amp * 0.5f * env;
        }
    }

    private static float[] Noise(Rng g, int n)
    {
        var o = new float[n];
        for (int i = 0; i < n; i++) o[i] = g.N();
        return o;
    }

    // Band-limited noise scaled to an RMS of ~0.35.
    private static float[] Band(Rng g, int n, float lo, float hi)
    {
        var o = Lp(Lp(Hp(Hp(Noise(g, n), lo), lo), hi), hi);
        double sum = 0; foreach (var v in o) sum += v * v;
        float rms = (float)Math.Sqrt(sum / Math.Max(1, n));
        if (rms > 1e-6f) for (int i = 0; i < n; i++) o[i] *= 0.35f / rms;
        return o;
    }

    private static float[] Lp(float[] x, float f) { var b = new Biquad(); b.SetLp(f, 0.707f); for (int i = 0; i < x.Length; i++) x[i] = b.Run(x[i]); return x; }
    private static float[] Hp(float[] x, float f) { var b = new Biquad(); b.SetHp(f, 0.707f); for (int i = 0; i < x.Length; i++) x[i] = b.Run(x[i]); return x; }

    // A small Schroeder/Freeverb style room, mixed in, with extra length for the tail.
    private static float[] Reverb(float[] dry, float wet, float room, float damp, float tail)
    {
        var o = new float[dry.Length + Samples(tail)];
        int[] combs = { 1116, 1188, 1277, 1356, 1422, 1491 };
        int[] alls = { 556, 441, 341 };
        var cb = new float[combs.Length][]; var ci = new int[combs.Length]; var cs = new float[combs.Length];
        for (int k = 0; k < combs.Length; k++) cb[k] = new float[combs[k]];
        var ab = new float[alls.Length][]; var ai = new int[alls.Length];
        for (int k = 0; k < alls.Length; k++) ab[k] = new float[alls[k]];
        for (int i = 0; i < o.Length; i++)
        {
            float x = i < dry.Length ? dry[i] : 0f;
            float acc = 0f;
            for (int k = 0; k < combs.Length; k++)
            {
                float y = cb[k][ci[k]];
                cs[k] = y * (1f - damp) + cs[k] * damp;
                cb[k][ci[k]] = x * 0.015f + cs[k] * room;
                ci[k] = (ci[k] + 1) % combs[k];
                acc += y;
            }
            for (int k = 0; k < alls.Length; k++)
            {
                float b = ab[k][ai[k]];
                float y = -acc + b;
                ab[k][ai[k]] = acc + b * 0.5f;
                ai[k] = (ai[k] + 1) % alls[k];
                acc = y;
            }
            o[i] = x + acc * wet * 4f;
        }
        // fade the very end
        int fade = Samples(0.05f);
        for (int i = 0; i < fade && i < o.Length; i++) o[o.Length - 1 - i] *= i / (float)fade;
        return o;
    }

    private static float[] Normalize(float[] x, float peak)
    {
        float m = 0f; foreach (var v in x) m = Mathf.Max(m, Mathf.Abs(v));
        if (m > 1e-6f) for (int i = 0; i < x.Length; i++) x[i] *= peak / m;
        return x;
    }

    private static void WriteWav(string path, float[] data)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = data.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            foreach (var v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }

    private class Rng
    {
        private readonly System.Random r;
        public Rng(int seed) { r = new System.Random(seed); }
        public float U() => (float)r.NextDouble();
        public float N() => U() * 2f - 1f;
        public float R(float a, float b) => a + (b - a) * U();
        public int I(int max) => r.Next(Mathf.Max(1, max));
    }

    private class Biquad
    {
        private float b0, b1, b2, a1, a2, z1, z2;
        public void SetLp(float f, float q) { Set(f, q, true); }
        public void SetHp(float f, float q) { Set(f, q, false); }
        private void Set(float f, float q, bool low)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 10f, SR * 0.45f) / SR, cs = Mathf.Cos(w), al = Mathf.Sin(w) / (2f * q), a0 = 1f + al;
            if (low) { b0 = (1f - cs) / 2f / a0; b1 = (1f - cs) / a0; b2 = b0; }
            else { b0 = (1f + cs) / 2f / a0; b1 = -(1f + cs) / a0; b2 = b0; }
            a1 = -2f * cs / a0; a2 = (1f - al) / a0;
        }
        public float Run(float x) { float y = b0 * x + z1; z1 = b1 * x - a1 * y + z2; z2 = b2 * x - a2 * y; return y; }
    }
}

// Keeps Resources/SoundLibrary pointing at everything in Assets/Sounds.
public class SoundLibraryLinker : AssetPostprocessor
{
    private const string LibPath = "Assets/Resources/SoundLibrary.asset";
    private static bool queued;

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (queued) return;
        foreach (var list in new[] { imported, deleted, moved, movedFrom })
            foreach (var p in list)
                if (p.StartsWith(SoundSynth.Dir + "/") && !p.EndsWith(".meta"))
                {
                    queued = true;
                    EditorApplication.delayCall += () => { queued = false; Relink(); };
                    return;
                }
    }

    [MenuItem("Tools/Dead Drop/Sounds/Relink Sounds")]
    public static void Relink()
    {
        var lib = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibPath);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<SoundLibrary>();
            AssetDatabase.CreateAsset(lib, LibPath);
        }
        var clips = new List<AudioClip>();
        if (AssetDatabase.IsValidFolder(SoundSynth.Dir))
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { SoundSynth.Dir }))
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (c != null) clips.Add(c);
            }
        clips.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        lib.clips = clips.ToArray();
        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
    }
}
