using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public struct LobbyMember : INetworkSerializable, IEquatable<LobbyMember>
{
    public ulong ClientId;
    public FixedString128Bytes Costume;   // what they wear (Outfit string, "" = default look)
    public FixedString32Bytes Name;
    public int Ping;   // ms to the host (host = 0)

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref ClientId);
        s.SerializeValue(ref Costume);
        s.SerializeValue(ref Name);
        s.SerializeValue(ref Ping);
    }

    public bool Equals(LobbyMember o) => ClientId == o.ClientId && Costume.Equals(o.Costume) && Name.Equals(o.Name) && Ping == o.Ping;
}

// Who's on the invite page (main menu scene) and what they're wearing. The host keeps the list;
// each player tells the host their equipped costume when they arrive.
public class LobbyState : NetworkBehaviour
{
    public static LobbyState Instance { get; private set; }

    private NetworkList<LobbyMember> members;
    public NetworkList<LobbyMember> Members => members;

    private void Awake()
    {
        Instance = this;
        members = new NetworkList<LobbyMember>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            foreach (var id in NetworkManager.ConnectedClientsIds) Add(id);
            NetworkManager.OnClientConnectedCallback += Add;
            NetworkManager.OnClientDisconnectCallback += Remove;
        }
        SetInfoRpc(new FixedString128Bytes(SaveSystem.LoadCostumes().outfit ?? ""), new FixedString32Bytes(PlayerName.Get()));   // "" = no name typed
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientConnectedCallback -= Add;
            NetworkManager.OnClientDisconnectCallback -= Remove;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SetInfoRpc(FixedString128Bytes costume, FixedString32Bytes name, RpcParams rpcParams = default)
    {
        ulong id = rpcParams.Receive.SenderClientId;
        name = new FixedString32Bytes(PlayerName.Resolve(name.ToString(), id));
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].ClientId == id)
            {
                members[i] = new LobbyMember { ClientId = id, Costume = costume, Name = name, Ping = members[i].Ping };
                return;
            }
        }
        members.Add(new LobbyMember { ClientId = id, Costume = costume, Name = name });
    }

    // Clients tell the host their ping every second; it shows under their name in the lobby.
    private float nextPing;
    private void Update()
    {
        if (!IsSpawned || IsServer || Time.unscaledTime < nextPing) return;
        nextPing = Time.unscaledTime + 1f;
        PingRpc(PingUI.CurrentMs());
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PingRpc(int ms, RpcParams rpcParams = default)
    {
        ulong id = rpcParams.Receive.SenderClientId;
        for (int i = 0; i < members.Count; i++)
            if (members[i].ClientId == id && members[i].Ping != ms)
            {
                var m = members[i]; m.Ping = ms; members[i] = m;
            }
    }

    // Local player: changed clothes in the locker / shop.
    public void SetMyOutfit()
    {
        if (IsSpawned) SetInfoRpc(new FixedString128Bytes(SaveSystem.LoadCostumes().outfit ?? ""), new FixedString32Bytes(PlayerName.Get()));
    }

    // Local player: show a new name to everyone right away (typed on the invite page).
    public void SetMyName(string typed)
    {
        if (IsSpawned) SetInfoRpc(new FixedString128Bytes(SaveSystem.LoadCostumes().outfit ?? ""), new FixedString32Bytes(PlayerName.Clean(typed)));
    }

    private void Add(ulong id)
    {
        for (int i = 0; i < members.Count; i++)
            if (members[i].ClientId == id) return;
        members.Add(new LobbyMember { ClientId = id, Name = new FixedString32Bytes(PlayerName.Resolve("", id)) });
    }

    private void Remove(ulong id)
    {
        for (int i = members.Count - 1; i >= 0; i--)
            if (members[i].ClientId == id) members.RemoveAt(i);
    }
}
