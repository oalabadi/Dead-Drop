using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Shows what you're up to on your Discord profile ("Playing Dead Drop"): menu / lobby / which map,
// the day and the quota, how many of you are playing and for how long. Starts by itself with the
// game, lives across scenes, and does nothing if Discord isn't open.
public class DiscordPresence : MonoBehaviour
{
    // Dead Drop's app on the Discord developer portal (public id, not a secret).
    private const string ApplicationId = "1577721407692083281";
    // Name of the picture uploaded under Rich Presence > Art Assets.
    private const string LargeImage = "icon";

    private static DiscordPresence instance;
    private DiscordIpc ipc;
    private string lastSent;
    private float nextUpdate;
    private long gameStart;
    private long sessionStart;
    private bool wasInSession;
    private string partyId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null || Application.isBatchMode) return;
        var go = new GameObject("Discord Presence");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<DiscordPresence>();
    }

    private void Awake()
    {
        gameStart = Now();
        ipc = new DiscordIpc(ApplicationId);
        ipc.Start();
    }

    private void OnDestroy()
    {
        ipc?.Dispose();
        ipc = null;
        if (instance == this) instance = null;
    }

    private void OnApplicationQuit() => ipc?.Dispose();

    private void Update()
    {
        if (ipc == null || Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + 2f;

        string json = BuildActivity();
        if (json == lastSent) return;
        lastSent = json;
        ipc.SetActivity(json);
    }

    private string BuildActivity()
    {
        string scene = SceneManager.GetActiveScene().name;
        bool inSession = GameLaunch.InSession;

        if (inSession && !wasInSession)
        {
            sessionStart = Now();
            partyId = "deaddrop-" + System.Guid.NewGuid().ToString("N").Substring(0, 12);
        }
        wasInSession = inSession;

        string details, state = null;
        int partySize = 0;
        long start = inSession ? sessionStart : gameStart;

        if (!inSession)
        {
            details = GameLaunch.Busy ? "Connecting..." : "In the main menu";
        }
        else if (scene == GameLaunch.MenuScene)
        {
            details = "In the lobby";
            state = "Waiting for the crew";
            partySize = LobbyCount();
        }
        else
        {
            var gs = GameState.Instance;
            bool ready = gs != null && gs.IsSpawned;
            partySize = PlayerCount();

            if (ready && gs.IsGameOver) details = "Fired. Game over";
            else if (MapTravel.Traveling) details = "On the road";
            else if (MapTravel.SummaryOpen) details = "Reading the day report";
            else if (scene == GameLaunch.GameScene) details = "At the factory";
            else if (scene == GameLaunch.ForestScene) details = "Delivering in the Forest";
            else details = "Delivering packages";

            var me = PlayerHealth.Local;
            if (me != null && me.IsSpawned && me.IsDead && !(ready && gs.IsGameOver)) details += " (dead)";

            if (ready)
            {
                state = "Day " + gs.Day;
                if (gs.Quota > 0)
                    state += gs.QuotaMet ? " · Quota met" : " · Quota " + GameState.FormatMoney(gs.QuotaProgress) + " / " + GameState.FormatMoney(gs.Quota);
            }
        }

        var sb = new System.Text.StringBuilder(256);
        sb.Append("{\"type\":0,\"details\":").Append(DiscordIpc.Str(Clip(details)));
        if (!string.IsNullOrEmpty(state)) sb.Append(",\"state\":").Append(DiscordIpc.Str(Clip(state)));
        sb.Append(",\"timestamps\":{\"start\":").Append(start).Append('}');
        sb.Append(",\"assets\":{\"large_image\":").Append(DiscordIpc.Str(LargeImage))
          .Append(",\"large_text\":").Append(DiscordIpc.Str("Dead Drop " + Application.version)).Append('}');
        if (inSession && partySize > 0)
            sb.Append(",\"party\":{\"id\":").Append(DiscordIpc.Str(partyId))
              .Append(",\"size\":[").Append(partySize).Append(',').Append(GameLaunch.MaxPlayers).Append("]}");
        sb.Append('}');
        return sb.ToString();
    }

    private static int PlayerCount()
    {
        int n = 0;
        foreach (var p in PlayerHealth.All) if (p != null && p.IsSpawned) n++;
        if (n == 0)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer) n = nm.ConnectedClientsIds.Count;
        }
        return Mathf.Clamp(n, 1, GameLaunch.MaxPlayers);
    }

    private static int LobbyCount()
    {
        var lobby = LobbyState.Instance;
        int n = lobby != null && lobby.IsSpawned ? lobby.Members.Count : 1;
        return Mathf.Clamp(n, 1, GameLaunch.MaxPlayers);
    }

    // Discord wants 2..128 characters.
    private static string Clip(string s)
    {
        if (s == null) return "  ";
        if (s.Length < 2) s = s.PadRight(2);
        return s.Length > 128 ? s.Substring(0, 128) : s;
    }

    private static long Now() => System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}
