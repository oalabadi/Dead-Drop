using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Text chat for the lobby and the game. Messages go to the host, who stamps the sender's name and
// sends them to everyone. Also carries "is typing" so the others see the jumping dots.
public class ChatService : MonoBehaviour
{
    public const int MaxLength = 120;
    private const string Message = "DD.Chat";
    private const byte KindText = 0, KindTyping = 1;

    public struct Line { public ulong Sender; public string Name; public string Text; public float Time; }

    public static ChatService Instance { get; private set; }

    public readonly List<Line> Lines = new List<Line>();
    public event Action<Line> Received;

    // who is typing right now (client id -> their name)
    private readonly Dictionary<ulong, string> typing = new Dictionary<ulong, string>();
    public IEnumerable<KeyValuePair<ulong, string>> Typing => typing;

    private CustomMessagingManager registeredOn;
    private bool sentTyping;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (Instance != null) return;
        var go = new GameObject("Chat");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ChatService>();
    }

    private void Update()
    {
        var nm = NetworkManager.Singleton;
        bool inSession = nm != null && nm.IsListening && (nm.IsServer || nm.IsConnectedClient);
        var cmm = inSession ? nm.CustomMessagingManager : null;
        if (cmm != registeredOn)
        {
            if (registeredOn != null) { try { registeredOn.UnregisterNamedMessageHandler(Message); } catch { } }
            registeredOn = cmm;
            if (cmm != null) cmm.RegisterNamedMessageHandler(Message, OnMessage);
            // new game / left: start clean
            Lines.Clear();
            typing.Clear();
            sentTyping = false;
        }
        // anyone who left stops typing
        if (inSession && nm.IsServer && typing.Count > 0)
        {
            var gone = new List<ulong>();
            foreach (var id in typing.Keys) if (!nm.ConnectedClientsIds.Contains(id)) gone.Add(id);
            foreach (var id in gone) { typing.Remove(id); Broadcast(KindTyping, id, "", "0"); }
        }
    }

    public bool InSession => registeredOn != null;

    // ---------------- sending ----------------

    public void Say(string text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0 || registeredOn == null) return;
        if (text.Length > MaxLength) text = text.Substring(0, MaxLength);
        Send(KindText, text);
    }

    public void SetTyping(bool on)
    {
        if (registeredOn == null || on == sentTyping) return;
        sentTyping = on;
        Send(KindTyping, on ? "1" : "0");
    }

    private void Send(byte kind, string text)
    {
        var nm = NetworkManager.Singleton;
        if (nm.IsServer) { HandleOnServer(nm.LocalClientId, kind, text); return; }
        using (var w = new FastBufferWriter(1100, Allocator.Temp))
        {
            w.WriteValueSafe(kind);
            w.WriteValueSafe(new FixedString512Bytes(text));
            registeredOn.SendNamedMessage(Message, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
        }
    }

    // ---------------- receiving ----------------

    private void OnMessage(ulong from, FastBufferReader r)
    {
        var nm = NetworkManager.Singleton;
        r.ReadValueSafe(out byte kind);
        if (nm.IsServer)
        {
            r.ReadValueSafe(out FixedString512Bytes text);
            HandleOnServer(from, kind, text.ToString());
            return;
        }
        // from the host: kind, sender, name, text
        r.ReadValueSafe(out ulong sender);
        r.ReadValueSafe(out FixedString64Bytes name);
        r.ReadValueSafe(out FixedString512Bytes body);
        Apply(kind, sender, name.ToString(), body.ToString());
    }

    private void HandleOnServer(ulong from, byte kind, string text)
    {
        if (kind == KindText)
        {
            text = text.Trim();
            if (text.Length == 0) return;
            if (text.Length > MaxLength) text = text.Substring(0, MaxLength);
        }
        Broadcast(kind, from, NameOf(from), text);
    }

    private void Broadcast(byte kind, ulong sender, string name, string text)
    {
        var nm = NetworkManager.Singleton;
        Apply(kind, sender, name, text);   // the host itself
        var targets = new List<ulong>();
        foreach (var id in nm.ConnectedClientsIds) if (id != nm.LocalClientId) targets.Add(id);
        if (targets.Count == 0) return;
        using (var w = new FastBufferWriter(1200, Allocator.Temp))
        {
            w.WriteValueSafe(kind);
            w.WriteValueSafe(sender);
            w.WriteValueSafe(new FixedString64Bytes(name));
            w.WriteValueSafe(new FixedString512Bytes(text));
            registeredOn.SendNamedMessage(Message, targets, w, NetworkDelivery.ReliableSequenced);
        }
    }

    private void Apply(byte kind, ulong sender, string name, string text)
    {
        if (kind == KindTyping)
        {
            if (text == "1") typing[sender] = name; else typing.Remove(sender);
            return;
        }
        typing.Remove(sender);
        var line = new Line { Sender = sender, Name = name, Text = text, Time = UnityEngine.Time.unscaledTime };
        Lines.Add(line);
        if (Lines.Count > 40) Lines.RemoveAt(0);
        Received?.Invoke(line);
    }

    // The name everyone sees: in game the name tag, in the lobby the invite list.
    public static string NameOf(ulong id)
    {
        string n = PlayerNameTag.Of(id);
        if (!string.IsNullOrEmpty(n)) return n;
        var lobby = LobbyState.Instance;
        if (lobby != null && lobby.IsSpawned)
            foreach (var m in lobby.Members) if (m.ClientId == id) return m.Name.ToString();
        return PlayerName.Resolve("", id);
    }

    // A steady colour per player, so lines are easy to tell apart.
    public static Color ColorOf(ulong id)
    {
        Color[] colors =
        {
            new Color(1f, 0.78f, 0.3f), new Color(0.45f, 0.8f, 1f), new Color(0.6f, 0.95f, 0.5f), new Color(1f, 0.55f, 0.75f),
            new Color(0.8f, 0.65f, 1f), new Color(1f, 0.6f, 0.35f), new Color(0.5f, 1f, 0.85f), new Color(0.95f, 0.95f, 0.5f),
        };
        return colors[(int)(id % (ulong)colors.Length)];
    }
}
