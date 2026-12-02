using Unity.Netcode;
using UnityEngine;

// Lives on the main menu's NetworkManager (which then stays loaded for the whole session).
// Host: lets at most 4 players in, and spawns everyone's player once the game scene has loaded
// (in the menu nobody has a player body, they're shown next to the van instead).
// Everyone: shows the loading screen while the host moves the group into the game.
[RequireComponent(typeof(NetworkManager))]
public class GameSession : MonoBehaviour
{
    private NetworkManager nm;
    private bool hooked;

    private void Awake()
    {
        nm = GetComponent<NetworkManager>();
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = Approve;
        nm.OnServerStarted += Hook;
        nm.OnClientStarted += Hook;
        nm.OnClientStopped += _ => { hooked = false; LoadingScreen.Hide(); };
        nm.OnClientConnectedCallback += id => { if (id == nm.LocalClientId) GameLaunch.MarkConnected(); };
    }

    private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        bool full = nm.ConnectedClientsIds.Count >= GameLaunch.MaxPlayers;
        response.Approved = !full;
        response.Reason = full ? "This game is full" : "";
        response.CreatePlayerObject = false;   // spawned in the game scene instead
    }

    private void Hook()
    {
        if (hooked || nm.SceneManager == null) return;
        hooked = true;
        nm.SceneManager.OnSceneEvent += OnSceneEvent;
    }

    private void OnSceneEvent(SceneEvent e)
    {
        bool game = GameLaunch.IsGameScene(e.SceneName);

        // Loading screen on every machine while the group moves into the game.
        if (e.SceneEventType == SceneEventType.Load && game && e.ClientId == nm.LocalClientId)
            LoadingScreen.Show();
        if ((e.SceneEventType == SceneEventType.LoadComplete || e.SceneEventType == SceneEventType.SynchronizeComplete) && e.ClientId == nm.LocalClientId)
            LoadingScreen.Hide();

        if (!nm.IsServer) return;

        // Host: give everyone a body once they're in the game scene.
        if (e.SceneEventType == SceneEventType.LoadEventCompleted && game)
        {
            foreach (var id in nm.ConnectedClientsIds)
                SpawnPlayer(id);
        }
        else if (e.SceneEventType == SceneEventType.SynchronizeComplete &&
                 GameLaunch.IsGameScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name))
        {
            SpawnPlayer(e.ClientId);   // joined while the game was already running
        }
    }

    private void SpawnPlayer(ulong clientId)
    {
        if (!nm.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject != null)
            return;
        var prefab = nm.NetworkConfig.PlayerPrefab;
        if (prefab == null) return;
        var player = Instantiate(prefab).GetComponent<NetworkObject>();
        // Not destroyed with the scene: players ride along when the team moves to another map.
        player.SpawnAsPlayerObject(clientId, false);
    }
}
