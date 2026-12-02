using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

// Main menu -> lobby -> game -> back.
// CREATE (with a save slot) hosts an online room through Unity Relay right in the menu and gets a
// join code. JOIN takes that code (or an IP for LAN). Everyone waits on the invite page next to the
// van until the host presses START, which loads the game scene for all of them (GameSession).
public static class GameLaunch
{
    public const string MenuScene = "MainMenu";
    // Where every game starts (and each day ends): the factory.
    public const string GameScene = "Factory";
    public const string ForestScene = "Forest";

    // Scenes the team plays in (not the menu). Add new maps here.
    public static bool IsGameScene(string scene) => scene == GameScene || scene == ForestScene;
    public const ushort Port = 7777;
    public const int MaxPlayers = 4;

    // True when the session came from the main menu (the old test box in the game scene stays hidden).
    public static bool FromMenu { get; private set; }
    // The code friends type in to join (null when hosting by IP).
    public static string JoinCode { get; private set; }
    // Shown on the menu after a failed join / dropped connection, then cleared.
    public static string LastError { get; set; }
    // Creating or joining right now (signing in / contacting Relay).
    public static bool Busy { get; private set; }

    // The host's save slot for this session (-1 when joining someone else).
    public static int CurrentSlot { get; private set; } = -1;
    public static GameSave CurrentSave { get; private set; }

    private static bool leaving;
    private static string joiningWhat;

    public static bool InSession => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    // ---------------- create / join (in the menu) ----------------

    public static async void Create(int slot)
    {
        if (Busy || InSession) return;
        if (SaveSystem.Peek(slot, out var save) != SaveSystem.SlotState.Ok)
        {
            LastError = "That save can't be loaded";
            return;
        }
        CurrentSlot = slot;
        CurrentSave = save;
        FromMenu = true;
        JoinCode = null;
        Busy = true;

        var nm = NetworkManager.Singleton;
        var transport = Transport(nm);
        if (transport == null) { Busy = false; return; }

        try
        {
            await SignIn();
            var allocation = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
            JoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
        }
        catch (Exception e)
        {
            // No internet / services down: still host; friends on the same network can join by IP.
            Debug.LogWarning("Unity Relay unavailable, hosting by IP instead. " + e.Message);
            JoinCode = null;
            transport.SetConnectionData("0.0.0.0", Port, "0.0.0.0");
        }

        Busy = false;
        if (nm == null) return;
        nm.OnClientStopped -= OnStopped;
        nm.OnClientStopped += OnStopped;
        PlayerName.ResetOrder();   // default names count from the host (Player 1)
        if (!nm.StartHost()) LastError = "Couldn't start the game";
    }

    // Accepts a join code (e.g. K7Q2XP) or an IP address (e.g. 192.168.1.23).
    public static async void Join(string codeOrAddress)
    {
        if (Busy || InSession) return;
        string input = (codeOrAddress ?? "").Trim();
        if (input.Length == 0) { LastError = "Type the host's join code first"; return; }

        CurrentSlot = -1;
        CurrentSave = null;
        FromMenu = true;
        JoinCode = null;
        Busy = true;

        var nm = NetworkManager.Singleton;
        var transport = Transport(nm);
        if (transport == null) { Busy = false; return; }

        bool isAddress = input.Contains(".") || input.Contains(":") || input == "localhost";
        if (isAddress)
        {
            transport.SetConnectionData(input, Port, "0.0.0.0");
            joiningWhat = input;
        }
        else
        {
            string code = input.ToUpperInvariant();
            try
            {
                await SignIn();
                var join = await RelayService.Instance.JoinAllocationAsync(code);
                transport.SetRelayServerData(AllocationUtils.ToRelayServerData(join, "dtls"));
                JoinCode = code;
                joiningWhat = "code " + code;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Couldn't join code " + code + ": " + e.Message);
                LastError = "No game found for code " + code;
                Busy = false;
                return;
            }
        }

        Busy = false;
        if (nm == null) return;
        nm.OnClientStopped -= OnStopped;
        nm.OnClientStopped += OnStopped;
        if (!nm.StartClient()) LastError = "Couldn't connect";
    }

    // Host: everyone goes from the invite page into the game.
    public static void StartGame()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || nm.SceneManager == null) return;
        if (CurrentSave != null)
        {
            CurrentSave.lastPlayed = DateTime.UtcNow.Ticks;
            SaveSystem.Write(CurrentSlot, CurrentSave);
            MarkDayStart();
        }
        nm.SceneManager.LoadScene(GameScene, LoadSceneMode.Single);
    }

    // The save as it was when the current day started (for RESTART DAY).
    private static string dayStartJson;

    // Host: remember the save as it is now as the start of the day.
    public static void MarkDayStart()
    {
        if (CurrentSave != null) dayStartJson = JsonUtility.ToJson(CurrentSave);
    }

    // Host: back to the factory at the start of this day (money, quota, items as they were then).
    public static void RestartDay()
    {
        if (CurrentSlot >= 0 && !string.IsNullOrEmpty(dayStartJson))
            SaveSystem.Write(CurrentSlot, JsonUtility.FromJson<GameSave>(dayStartJson));
        RestartGame();
    }

    // Host: wipe this slot's progress and start again from day 1.
    public static void RestartWholeGame()
    {
        if (CurrentSlot >= 0)
        {
            var old = CurrentSave;
            var fresh = new GameSave { name = old != null ? old.name : "Slot " + (CurrentSlot + 1), created = old != null ? old.created : DateTime.UtcNow.Ticks, lastPlayed = DateTime.UtcNow.Ticks };
            SaveSystem.Write(CurrentSlot, fresh);
            dayStartJson = JsonUtility.ToJson(fresh);
        }
        RestartGame();
    }

    // Host, after a game over: start again from the last save (this day, at the factory).
    // Everything spawned for the session (van, cargo, game manager, players) is thrown away; the
    // factory scene then builds it all again and everyone gets a new body.
    public static void RestartGame()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || nm.SceneManager == null) return;
        if (CurrentSlot >= 0 && SaveSystem.Peek(CurrentSlot, out var save) == SaveSystem.SlotState.Ok)
            CurrentSave = save;
        foreach (var no in new System.Collections.Generic.List<NetworkObject>(nm.SpawnManager.SpawnedObjectsList))
            if (no != null && no.IsSpawned && !no.InScenePlaced) no.Despawn(true);
        nm.SceneManager.LoadScene(GameScene, LoadSceneMode.Single);
    }

    // Leave the invite page (still in the menu).
    public static void LeaveLobby()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return;
        leaving = true;
        nm.Shutdown();
        JoinCode = null;
        leaving = false;
    }

    // From the game back to the main menu (Leave in the pause menu, or the connection dropped).
    public static void ReturnToMenu()
    {
        if (leaving) return;
        leaving = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (GameState.Instance != null) GameState.Instance.SaveNow();

        var nm = NetworkManager.Singleton;
        if (nm != null)
        {
            if (nm.IsListening) nm.Shutdown();
            // The menu scene brings its own NetworkManager.
            UnityEngine.Object.Destroy(nm.gameObject);
        }

        LoadingScreen.Load(MenuScene, () =>
        {
            JoinCode = null;
            leaving = false;
        });
    }

    // ---------------- helpers ----------------

    private static UnityTransport Transport(NetworkManager nm)
    {
        if (nm == null)
        {
            Debug.LogError("No NetworkManager in this scene.");
            LastError = "Network not ready";
            return null;
        }
        var transport = nm.GetComponent<UnityTransport>();
        // Give up on a host that isn't there after ~10 s instead of a full minute.
        transport.MaxConnectAttempts = 10;
        transport.ConnectTimeoutMS = 1000;
        return transport;
    }

    // Unity's services need a signed-in player; a guest account is made automatically, no login screen.
    private static async Task SignIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            // A separate profile per running copy, so two copies on one PC (testing) don't clash.
            var options = new InitializationOptions().SetProfile("p" + UnityEngine.Random.Range(0, 99999999));
            await UnityServices.InitializeAsync(options);
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    // Couldn't connect, host left, or we left.
    private static void OnStopped(bool wasHost)
    {
        var nm = NetworkManager.Singleton;
        if (nm != null) nm.OnClientStopped -= OnStopped;
        if (leaving) return;

        if (!wasHost)
            LastError = joiningWhat != null && !connectedOnce ? "Couldn't connect to " + joiningWhat : "Lost connection to the host";
        joiningWhat = null;
        connectedOnce = false;
        JoinCode = null;

        // In the game: back to the menu. In the menu: the menu shows the message.
        if (SceneManager.GetActiveScene().name != MenuScene)
            ReturnToMenu();
    }

    private static bool connectedOnce;
    public static void MarkConnected() => connectedOnce = true;
}
