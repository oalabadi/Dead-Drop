using System;
using Unity.Netcode;
using UnityEngine;

public struct LobbyMember : INetworkSerializable, IEquatable<LobbyMember>
{
    public ulong ClientId;
    public int Costume;   // equipped costume id (-1 = default look)

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref ClientId);
        s.SerializeValue(ref Costume);
    }

    public bool Equals(LobbyMember o) => ClientId == o.ClientId && Costume == o.Costume;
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
        SetCostumeRpc(SaveSystem.LoadCostumes().equipped);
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
    private void SetCostumeRpc(int costume, RpcParams rpcParams = default)
    {
        ulong id = rpcParams.Receive.SenderClientId;
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i].ClientId == id)
            {
                members[i] = new LobbyMember { ClientId = id, Costume = costume };
                return;
            }
        }
        members.Add(new LobbyMember { ClientId = id, Costume = costume });
    }

    private void Add(ulong id)
    {
        for (int i = 0; i < members.Count; i++)
            if (members[i].ClientId == id) return;
        members.Add(new LobbyMember { ClientId = id, Costume = -1 });
    }

    private void Remove(ulong id)
    {
        for (int i = members.Count - 1; i >= 0; i--)
            if (members[i].ClientId == id) members.RemoveAt(i);
    }
}
