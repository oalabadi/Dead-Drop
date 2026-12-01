using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Temporary test menu: Host / Join by IP / Leave.
// Will be replaced by Steam lobbies later.
public class NetworkMenu : MonoBehaviour
{
    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    [Tooltip("Editor testing: Multiplayer Play Mode virtual players (Player 2-4) join the host by themselves.")]
    [SerializeField] private bool autoJoinVirtualPlayers = true;

    private float nextJoinAttempt;

#if UNITY_EDITOR
    private void Update()
    {
        if (!autoJoinVirtualPlayers || Unity.Multiplayer.PlayMode.CurrentPlayer.IsMainEditor)
            return;

        var nm = NetworkManager.Singleton;
        if (nm == null || nm.IsListening || Time.unscaledTime < nextJoinAttempt)
            return;

        // Keep trying until the main editor has started hosting.
        nextJoinAttempt = Time.unscaledTime + 3f;
        SetConnection(address);
        nm.StartClient();
    }
#endif

    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        // Only for testing the game scene directly; a real game starts from the main menu.
        if (nm == null || GameLaunch.FromMenu || LoadingScreen.IsShowing)
            return;

        GUILayout.BeginArea(new Rect(10, 10, 260, 200), GUI.skin.box);

        if (!nm.IsClient && !nm.IsServer)
        {
            GUILayout.Label("Dead Drop - test lobby");
            GUILayout.Label("Address");
            address = GUILayout.TextField(address);

            if (GUILayout.Button("Host"))
            {
                SetConnection("0.0.0.0");
                nm.StartHost();
            }
            if (GUILayout.Button("Join"))
            {
                SetConnection(address);
                nm.StartClient();
            }
        }
        else
        {
            string mode = nm.IsHost ? "Host" : nm.IsServer ? "Server" : "Client";
            GUILayout.Label($"{mode} | players: {(nm.IsServer ? nm.ConnectedClients.Count.ToString() : "-")}");
            if (GUILayout.Button("Leave"))
                nm.Shutdown();
        }

        GUILayout.EndArea();
    }

    private void SetConnection(string ip)
    {
        var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        transport.SetConnectionData(ip, port, "0.0.0.0");
    }
}
