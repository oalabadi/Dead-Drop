using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// Proximity voice chat over the game's own connection (works through Relay and LAN, no extra service).
// Your mic is read at 16 kHz, cut into 20 ms frames, squeezed to 8 bits (mu-law) and sent to the host,
// who plays it and passes it on to everyone else. In game each voice comes from that player's head,
// so it fades with distance; in the lobby everyone hears everyone.
// Open mic sends while you're talking (a simple loudness gate); push to talk sends while the key is held.
public class VoiceChat : MonoBehaviour
{
    public const int Rate = 16000;
    private const int Frame = 320;              // 20 ms
    private const int FramesPerPacket = 2;      // 40 ms per message
    private const string Message = "DD.Voice";
    private const float Gate = 0.012f;          // open mic: RMS above this counts as talking
    private const float Hangover = 0.35f;       // keep sending a bit after you stop

    public static VoiceChat Instance { get; private set; }

    // Settings > AUDIO > TEST: hear yourself (works outside a game too).
    public static bool TestMode { get; set; }
    // The chat box is open: keys are text, not push to talk / mute.
    public static bool KeysBlocked { get; set; }

    public float LocalLevel { get; private set; }   // 0..1 meter (loudness, after mic volume)
    public bool LocalSpeaking { get; private set; } // sending your voice right now
    public bool MicBlocked => VoiceSettings.Muted || (VoiceSettings.Mode == VoiceSettings.VoiceMode.PushToTalk && !pttHeld);
    public bool HasMic => Microphone.devices.Length > 0;

    private AudioClip mic;
    private string micDevice;
    private int micRate, readPos;
    private readonly List<float> pending = new List<float>();
    private float[] scratch = new float[Rate];
    private readonly List<byte> outgoing = new List<byte>();
    private int outgoingFrames;
    private byte outgoingLevel;
    private float lastLoud = -10f;
    private bool pttHeld;
    private InputAction ptt, mute;

    private CustomMessagingManager registeredOn;
    private readonly Dictionary<ulong, VoiceStream> streams = new Dictionary<ulong, VoiceStream>();
    private VoiceStream loopback;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("Voice Chat");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<VoiceChat>();
    }

    private void Awake()
    {
        var map = InputSystem.actions != null ? InputSystem.actions.FindActionMap("Comms") : null;
        if (map != null)
        {
            map.Enable();
            ptt = map.FindAction("PushToTalk");
            mute = map.FindAction("ToggleMute");
        }
        VoiceSettings.Changed += () => { if (mic != null && micDevice != VoiceSettings.Device) StopMic(); };
    }

    // ---------------- per frame ----------------

    private void Update()
    {
        var nm = NetworkManager.Singleton;
        bool inSession = nm != null && nm.IsListening && (nm.IsServer || nm.IsConnectedClient);
        Register(inSession ? nm : null);

        pttHeld = !KeysBlocked && ptt != null && ptt.IsPressed();
        if (!KeysBlocked && mute != null && mute.WasPressedThisFrame() && !RebindButton.IsRebinding)
            VoiceSettings.SetMuted(!VoiceSettings.Muted);

        bool wantMic = (inSession || TestMode) && HasMic;
        if (wantMic && mic == null) StartMic();
        if (!wantMic && mic != null) StopMic();
        if (mic != null) ReadMic(inSession);
        else { LocalLevel = Mathf.MoveTowards(LocalLevel, 0f, Time.unscaledDeltaTime * 3f); LocalSpeaking = false; }

        if (!TestMode && loopback != null) { loopback.Dispose(); loopback = null; }
        if (!inSession && streams.Count > 0) ClearStreams();
        PlaceStreams();
    }

    private void OnDestroy() { StopMic(); ClearStreams(); }

    // ---------------- microphone ----------------

    private void StartMic()
    {
        micDevice = VoiceSettings.Device;
        if (!string.IsNullOrEmpty(micDevice) && System.Array.IndexOf(Microphone.devices, micDevice) < 0) micDevice = "";
        string dev = string.IsNullOrEmpty(micDevice) ? null : micDevice;
        Microphone.GetDeviceCaps(dev, out int min, out int max);
        micRate = (min == 0 && max == 0) ? Rate : Mathf.Clamp(Rate, min, max);
        mic = Microphone.Start(dev, true, 1, micRate);
        readPos = 0;
        pending.Clear();
    }

    private void StopMic()
    {
        if (mic == null) return;
        Microphone.End(string.IsNullOrEmpty(micDevice) ? null : micDevice);
        Destroy(mic);
        mic = null;
        pending.Clear();
    }

    private void ReadMic(bool inSession)
    {
        string dev = string.IsNullOrEmpty(micDevice) ? null : micDevice;
        int pos = Microphone.GetPosition(dev);
        int len = mic.samples;
        int count = (pos - readPos + len) % len;
        if (count <= 0) return;
        if (scratch.Length < count) scratch = new float[count];
        // read up to the end of the clip, then from the start
        int first = Mathf.Min(count, len - readPos);
        var part = new float[first];
        mic.GetData(part, readPos);
        AddResampled(part);
        if (count > first)
        {
            var rest = new float[count - first];
            mic.GetData(rest, 0);
            AddResampled(rest);
        }
        readPos = pos;

        var frame = new float[Frame];
        while (pending.Count >= Frame)
        {
            pending.CopyTo(0, frame, 0, Frame);
            pending.RemoveRange(0, Frame);
            HandleFrame(frame, inSession);
        }
    }

    // The mic may not run at 16 kHz; bring it there (nearest sample is plenty for voice).
    private void AddResampled(float[] data)
    {
        float gain = VoiceSettings.MicGain;
        if (micRate == Rate) { foreach (var s in data) pending.Add(s * gain); return; }
        float step = micRate / (float)Rate;
        for (float i = 0; i < data.Length; i += step) pending.Add(data[(int)i] * gain);
    }

    private void HandleFrame(float[] frame, bool inSession)
    {
        float sum = 0f;
        for (int i = 0; i < Frame; i++) { frame[i] = Mathf.Clamp(frame[i], -1f, 1f); sum += frame[i] * frame[i]; }
        float rms = Mathf.Sqrt(sum / Frame);
        // meter: -50 dB .. 0 dB
        float meter = Mathf.Clamp01((20f * Mathf.Log10(rms + 1e-6f) + 50f) / 50f);
        LocalLevel = Mathf.Max(meter, LocalLevel - 0.06f);
        bool loud = rms > Gate;
        if (loud) lastLoud = Time.unscaledTime;
        bool talking = Time.unscaledTime - lastLoud < Hangover;

        if (TestMode)
        {
            if (loopback == null) loopback = new VoiceStream(transform, "Test");
            loopback.Push(frame);
        }

        bool send = inSession && !VoiceSettings.Muted && (VoiceSettings.Mode == VoiceSettings.VoiceMode.PushToTalk ? pttHeld : talking);
        LocalSpeaking = send && talking;
        if (!send) { outgoing.Clear(); outgoingFrames = 0; return; }

        for (int i = 0; i < Frame; i++) outgoing.Add(MuLaw.Encode(frame[i]));
        outgoingLevel = (byte)Mathf.Max(outgoingLevel, talking ? 255 : 0);
        if (++outgoingFrames >= FramesPerPacket)
        {
            Send(outgoing, outgoingLevel);
            outgoing.Clear();
            outgoingFrames = 0;
            outgoingLevel = 0;
        }
    }

    // ---------------- network ----------------

    private void Register(NetworkManager nm)
    {
        var cmm = nm != null ? nm.CustomMessagingManager : null;
        if (cmm == registeredOn) return;
        if (registeredOn != null) { try { registeredOn.UnregisterNamedMessageHandler(Message); } catch { } }
        registeredOn = cmm;
        if (cmm != null) cmm.RegisterNamedMessageHandler(Message, OnMessage);
    }

    private void Send(List<byte> samples, byte level)
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || registeredOn == null) return;
        using (var w = new FastBufferWriter(samples.Count + 16, Allocator.Temp))
        {
            w.WriteValueSafe(nm.LocalClientId);
            w.WriteValueSafe(level);
            w.WriteValueSafe((ushort)samples.Count);
            for (int i = 0; i < samples.Count; i++) w.WriteByteSafe(samples[i]);
            if (nm.IsServer) SendToOthers(w, nm.LocalClientId);
            else registeredOn.SendNamedMessage(Message, NetworkManager.ServerClientId, w, NetworkDelivery.UnreliableSequenced);
        }
    }

    private void SendToOthers(FastBufferWriter w, ulong except)
    {
        var nm = NetworkManager.Singleton;
        var targets = new List<ulong>();
        foreach (var id in nm.ConnectedClientsIds)
            if (id != except && id != nm.LocalClientId) targets.Add(id);
        if (targets.Count > 0) registeredOn.SendNamedMessage(Message, targets, w, NetworkDelivery.UnreliableSequenced);
    }

    private void OnMessage(ulong from, FastBufferReader r)
    {
        var nm = NetworkManager.Singleton;
        r.ReadValueSafe(out ulong speaker);
        r.ReadValueSafe(out byte level);
        r.ReadValueSafe(out ushort count);
        if (count == 0 || count > 4096) return;
        var bytes = new byte[count];
        for (int i = 0; i < count; i++) r.ReadByteSafe(out bytes[i]);
        if (nm.IsServer)
        {
            speaker = from;   // the host trusts the connection, not the packet
            using (var w = new FastBufferWriter(count + 16, Allocator.Temp))
            {
                w.WriteValueSafe(speaker); w.WriteValueSafe(level); w.WriteValueSafe(count);
                for (int i = 0; i < count; i++) w.WriteByteSafe(bytes[i]);
                SendToOthers(w, from);
            }
        }
        if (speaker == nm.LocalClientId) return;
        if (!streams.TryGetValue(speaker, out var s)) { s = new VoiceStream(transform, "Voice " + speaker); streams[speaker] = s; }
        var samples = new float[count];
        for (int i = 0; i < count; i++) samples[i] = MuLaw.Decode(bytes[i]);
        s.Push(samples);
        if (level > 0) s.LastVoice = Time.unscaledTime;
    }

    // ---------------- playback ----------------

    // Is this player talking right now? (for the mic icon over their name)
    public bool IsSpeaking(ulong clientId)
    {
        var nm = NetworkManager.Singleton;
        if (nm != null && clientId == nm.LocalClientId) return LocalSpeaking;
        return streams.TryGetValue(clientId, out var s) && Time.unscaledTime - s.LastVoice < 0.3f;
    }

    private void PlaceStreams()
    {
        float vol = VoiceSettings.Volume;
        foreach (var kv in streams)
        {
            var s = kv.Value;
            var player = PlayerHealth.PlayerOf(kv.Key);
            var head = player != null ? player.transform : null;
            s.Follow(head, vol);
        }
        if (loopback != null) loopback.Follow(null, vol);
    }

    private void ClearStreams()
    {
        foreach (var s in streams.Values) s.Dispose();
        streams.Clear();
    }

    // One voice: a ring buffer fed from the network and read by an AudioSource on the audio thread.
    private class VoiceStream
    {
        private readonly AudioSource source;
        private readonly float[] ring = new float[Rate * 2];
        private int write, read, buffered;
        private bool started;
        private readonly object gate = new object();
        public float LastVoice = -10f;

        public VoiceStream(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            source = go.AddComponent<AudioSource>();
            source.clip = AudioClip.Create(name, Rate, 1, Rate, true, OnRead);
            source.loop = true;
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 28f;
            source.Play();
        }

        public void Push(float[] samples)
        {
            lock (gate)
            {
                foreach (var v in samples)
                {
                    if (buffered == ring.Length) { read = (read + 1) % ring.Length; buffered--; }   // too far behind: drop the oldest
                    ring[write] = v;
                    write = (write + 1) % ring.Length;
                    buffered++;
                }
                // never lag more than ~0.4 s behind
                while (buffered > Rate * 2 / 5) { read = (read + 1) % ring.Length; buffered--; }
            }
        }

        private void OnRead(float[] data)
        {
            lock (gate)
            {
                if (!started && buffered >= Rate / 12) started = true;   // ~80 ms cushion
                for (int i = 0; i < data.Length; i++)
                {
                    if (started && buffered > 0)
                    {
                        data[i] = ring[read];
                        read = (read + 1) % ring.Length;
                        buffered--;
                    }
                    else { data[i] = 0f; started = false; }
                }
            }
        }

        // In game: on the player's head, heard in 3D. Lobby / test: everywhere.
        public void Follow(Transform player, float volume)
        {
            if (source == null) return;
            source.volume = volume;
            if (player != null)
            {
                source.transform.position = player.position + Vector3.up * 1.6f;
                source.spatialBlend = 1f;
            }
            else source.spatialBlend = 0f;
        }

        public void Dispose()
        {
            if (source == null) return;
            var clip = source.clip;
            Object.Destroy(source.gameObject);
            if (clip != null) Object.Destroy(clip);
        }
    }

    // 8-bit mu-law (G.711), plenty for voice and a quarter of the size.
    private static class MuLaw
    {
        private const int Bias = 0x84, Clip = 32635;

        public static byte Encode(float f)
        {
            int s = (int)(f * 32767f);
            int sign = (s >> 8) & 0x80;
            if (sign != 0) s = -s;
            if (s > Clip) s = Clip;
            s += Bias;
            int exp = 7;
            for (int mask = 0x4000; (s & mask) == 0 && exp > 0; mask >>= 1) exp--;
            int mant = (s >> (exp + 3)) & 0x0F;
            return (byte)~(sign | (exp << 4) | mant);
        }

        public static float Decode(byte b)
        {
            int u = ~b;
            int sign = u & 0x80, exp = (u >> 4) & 0x07, mant = u & 0x0F;
            int s = ((mant << 3) + Bias) << exp;
            s -= Bias;
            return (sign != 0 ? -s : s) / 32768f;
        }
    }
}
