using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// The day's numbers shown on the summary screen when the team gets back to the factory.
public struct DaySummary : INetworkSerializable, IEquatable<DaySummary>
{
    public int Day;
    public int Deliveries;
    public int Profit;
    public int Deaths;
    public float Seconds;
    public int Players;       // players in the game when the day ended
    public int CreditCents;   // each player's personal credit (10% of the profit, split evenly), in cents

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Day);
        s.SerializeValue(ref Deliveries);
        s.SerializeValue(ref Profit);
        s.SerializeValue(ref Deaths);
        s.SerializeValue(ref Seconds);
        s.SerializeValue(ref Players);
        s.SerializeValue(ref CreditCents);
    }

    public bool Equals(DaySummary o) => Day == o.Day && Deliveries == o.Deliveries && Profit == o.Profit && Deaths == o.Deaths && Seconds == o.Seconds && Players == o.Players && CreditCents == o.CreditCents;
}

// Moving the whole team to another map (Factory -> Forest and back). Lives on the GameManager,
// which, like the van and its cargo, is spawned once per session and survives scene changes.
// Host: freezes the van, loads the new scene for everyone, then puts the van (with everything
// in it) at the new map's MapSpawn. Players riding in the van stay where they are inside it;
// anyone left outside is placed next to the van. Leaving the factory, packages that aren't on a
// shelf are removed (no cheesing by piling boxes loose in the trunk), and the day's run starts.
// Coming back (quota met): the van stops, everyone sees the day summary, the host presses CONTINUE,
// then the factory loads and the next day starts ("DAY X" on screen).
public class MapTravel : NetworkBehaviour
{
    public static MapTravel Instance { get; private set; }

    // Raised on every machine once the van is at the new map.
    public static event Action Arrived;
    // Raised on every machine when a day starts at the factory (game start and every return).
    public static event Action<int> DayStarted;

    public static bool Traveling => Instance != null && Instance.IsSpawned && Instance.traveling.Value;
    public static bool SummaryOpen => Instance != null && Instance.IsSpawned && Instance.summaryOpen.Value;
    public DaySummary Summary => summary.Value;

    private readonly NetworkVariable<bool> traveling = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> summaryOpen = new NetworkVariable<bool>();
    private readonly NetworkVariable<DaySummary> summary = new NetworkVariable<DaySummary>();

    private string returnScene;

    private struct Passenger
    {
        public CarryItem Item;
        public Vector3 LocalPos;
        public Quaternion LocalRot;
    }

    private readonly List<Passenger> looseInVan = new List<Passenger>();

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        if (IsServer && NetworkManager.SceneManager != null)
            NetworkManager.SceneManager.OnLoadEventCompleted += OnLoaded;
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null && NetworkManager.SceneManager != null)
            NetworkManager.SceneManager.OnLoadEventCompleted -= OnLoaded;
    }

    // ---------------- coming back to the factory ----------------

    // True while everyone's screen fades to black on the way home (before the day summary).
    public static bool FadingHome => Instance != null && Instance.IsSpawned && Instance.fadingHome.Value;
    private readonly NetworkVariable<bool> fadingHome = new NetworkVariable<bool>();

    [Tooltip("Seconds the screen takes to fade to black before the day summary shows.")]
    [SerializeField] private float homeFadeTime = 1.4f;

    // Host: the van reached the way back with the quota met. The screens fade to black while the
    // van keeps rolling; only once it's dark is the van parked and the day summary shown.
    public void RequestReturn(string scene)
    {
        if (!IsServer || traveling.Value || summaryOpen.Value || fadingHome.Value) return;
        returnScene = scene;
        fadingHome.Value = true;
        StartCoroutine(SummaryAfterFade());
    }

    private System.Collections.IEnumerator SummaryAfterFade()
    {
        yield return new WaitForSeconds(homeFadeTime);
        var van = VanController.Main;
        if (van != null) van.HoldForTravel(true);   // nobody sees it stop: the screen is black now

        var gs = GameState.Instance;
        int players = Mathf.Max(1, NetworkManager.ConnectedClientsIds.Count);
        summary.Value = new DaySummary
        {
            Day = gs != null ? gs.Day : 1,
            Deliveries = gs != null ? gs.DeliveriesToday : 0,
            Profit = gs != null ? gs.DayProfit : 0,
            Deaths = gs != null ? gs.DeathsToday : 0,
            Seconds = gs != null ? (float)gs.DaySeconds : 0f,
            Players = players,
            CreditCents = players > 0 && gs != null && gs.DayProfit > 0 ? (gs.DayProfit * 100 / 10) / players : 0,
        };
        summaryOpen.Value = true;
        fadingHome.Value = false;
    }

    // Host: CONTINUE on the summary screen.
    public void Ready()
    {
        if (!IsServer || !summaryOpen.Value) return;
        summaryOpen.Value = false;
        Travel(string.IsNullOrEmpty(returnScene) ? GameLaunch.GameScene : returnScene);
    }

    // Host: show "DAY X" to everyone (game start in the factory).
    public void AnnounceDay()
    {
        if (IsServer && GameState.Instance != null)
            DayStartedRpc(GameState.Instance.Day);
    }

    // ---------------- travel ----------------

    // Host: take everyone to another map.
    public void Travel(string scene)
    {
        if (!IsServer || traveling.Value || string.IsNullOrEmpty(scene) || NetworkManager.SceneManager == null)
            return;
        if (SceneManager.GetActiveScene().name == scene)
            return;

        var van = VanController.Main;
        traveling.Value = true;
        if (van != null)
            van.HoldForTravel(true);

        // Leaving the factory: only packages that are properly on a shelf go out. Packages thrown on
        // the floor, left loose in the trunk or still in someone's hands are taken back.
        bool leavingFactory = SceneManager.GetActiveScene().name == GameLaunch.GameScene;
        if (leavingFactory && GameState.Instance != null)
            GameState.Instance.BeginRun();

        // Loose things inside the van come along (kept in van space); loose things outside stay behind.
        looseInVan.Clear();
        foreach (var item in CarryItem.All.ToArray())
        {
            if (item == null || !item.IsSpawned)
                continue;
            if (leavingFactory && item.Kind == ItemKind.Package && item.State != ItemState.Stowed)
            {
                item.Despawn();
                continue;
            }
            if (item.State != ItemState.Loose)
                continue;
            if (van != null && van.IsInside(van.PhysicsToLocal(item.transform.position)))
            {
                looseInVan.Add(new Passenger
                {
                    Item = item,
                    LocalPos = van.PhysicsToLocal(item.transform.position),
                    LocalRot = Quaternion.Inverse(van.PhysicsRotation) * item.transform.rotation,
                });
                item.HoldForTravel(true);
            }
            else
            {
                item.Despawn();
            }
        }

        // Leaving the factory (shopping done): this is where RESTART DAY comes back to.
        if (leavingFactory && GameState.Instance != null)
        {
            GameState.Instance.SaveNow();
            GameLaunch.MarkDayStart();
        }

        var status = NetworkManager.SceneManager.LoadScene(scene, LoadSceneMode.Single);
        if (status != SceneEventProgressStatus.Started)
        {
            Debug.LogWarning("Couldn't load " + scene + ": " + status);
            Finish(van);
        }
    }

    private void OnLoaded(string scene, LoadSceneMode mode, List<ulong> done, List<ulong> timedOut)
    {
        if (!traveling.Value || !GameLaunch.IsGameScene(scene))
            return;

        var van = VanController.Main;
        var spawn = MapSpawn.Current;
        if (van != null && spawn != null)
            van.TeleportTo(spawn.Position, spawn.Rotation);

        // Made it back to the factory: the day is over, the next one starts.
        bool backHome = scene == GameLaunch.GameScene && GameState.Instance != null;
        if (backHome)
        {
            GameState.Instance.EndDay();
            if (van != null) van.RestorePartsForNewDay();   // reward: engine and gearbox back to 100%
        }

        Finish(van, keepSpeed: !backHome);
        if (backHome) PlayerHealth.ReviveAll();

        if (backHome)
            DayStartedRpc(GameState.Instance.Day);
    }

    private void Finish(VanController van, bool keepSpeed = false)
    {
        // The van drives on at the speed it left with (normal map changes); back home it's parked.
        if (van != null)
            van.ResumeAfterTravel(keepSpeed);

        foreach (var p in looseInVan)
        {
            if (p.Item == null || !p.Item.IsSpawned) continue;
            var velocity = Vector3.zero;
            if (van != null)
            {
                var pos = van.LocalToPhysics(p.LocalPos);
                p.Item.TravelPlace(pos, van.PhysicsRotation * p.LocalRot);
                velocity = van.Body.linearVelocity;   // moving with the van, not left behind (not GetPointVelocity: right after the teleport it reads the jump as speed)
            }
            p.Item.HoldForTravel(false, velocity);
        }
        looseInVan.Clear();
        traveling.Value = false;
        ArrivedRpc();
    }

    [Rpc(SendTo.Everyone)]
    private void ArrivedRpc() => Arrived?.Invoke();

    [Rpc(SendTo.Everyone)]
    private void DayStartedRpc(int day) => DayStarted?.Invoke(day);
}
