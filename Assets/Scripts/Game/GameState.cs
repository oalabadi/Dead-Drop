using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Team-wide state everyone sees: money, day, deliveries done, game over. The host changes it.
// When the game was created from a save slot, it starts from that save and writes back to it
// (progress only between deliveries; time played always).
public class GameState : NetworkBehaviour
{
    public static GameState Instance { get; private set; }

    [Tooltip("Money when there's no save slot (testing the game scene directly).")]
    [SerializeField] private int startMoney = 250;

    private readonly NetworkVariable<int> money = new NetworkVariable<int>();
    private readonly NetworkVariable<int> day = new NetworkVariable<int>(1);
    [Header("Daily quota (profit)")]
    [Tooltip("Day 1's quota is a random amount in this range (profit needed before driving back).")]
    [SerializeField] private Vector2Int day1Quota = new Vector2Int(90, 150);
    [Tooltip("Every new day the quota grows by a random share in this range (0.1 = +10%).")]
    [SerializeField] private Vector2 dailyGrowth = new Vector2(0.10f, 0.20f);
    [SerializeField] private int quotaMax = 1000000;
    private readonly NetworkVariable<int> quota = new NetworkVariable<int>();
    [Tooltip("Testing: the highway back to the factory never blows the van up.")]
    [SerializeField] private bool ignoreQuota;

    private readonly NetworkVariable<int> deliveries = new NetworkVariable<int>();
    // This run (from leaving the factory until coming back): what the day summary shows.
    private readonly NetworkVariable<int> deliveriesToday = new NetworkVariable<int>();
    private readonly NetworkVariable<int> deathsToday = new NetworkVariable<int>();
    private readonly NetworkVariable<int> dayStartMoney = new NetworkVariable<int>();
    // Delivery pay earned since leaving the factory: what the quota counts. Only goes up (buying
    // things or paying a penalty mid-day doesn't take it away).
    private readonly NetworkVariable<int> dayEarned = new NetworkVariable<int>();
    private readonly NetworkVariable<double> dayStartTime = new NetworkVariable<double>();
    private readonly NetworkVariable<bool> runStarted = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> gameOver = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString128Bytes> gameOverReason = new NetworkVariable<FixedString128Bytes>();
    private readonly NetworkVariable<FixedString32Bytes> joinCode = new NetworkVariable<FixedString32Bytes>();

    private double unsavedSeconds;

    // The Relay join code for this game, so everyone can share it ("" when hosting by IP).
    public string JoinCode => joinCode.Value.ToString();

    public int Money => money.Value;
    public int Day => day.Value;
    public int Deliveries => deliveries.Value;
    public int DeliveriesToday => deliveriesToday.Value;
    public int DeathsToday => deathsToday.Value;
    // Money made (or lost) since the team left the factory today.
    public int DayProfit => runStarted.Value ? money.Value - dayStartMoney.Value : 0;
    public double DaySeconds => runStarted.Value && IsSpawned ? System.Math.Max(0.0, NetworkManager.ServerTime.Time - dayStartTime.Value) : 0.0;
    // Profit the team must make today before it may drive back to the factory (which ends the day).
    // Rolled at random for day 1, then grows by a random 10-20% every day (saved in the slot).
    public int Quota => quota.Value;
    public int QuotaProgress => runStarted.Value ? dayEarned.Value : 0;
    public bool QuotaMet => ignoreQuota || QuotaProgress >= Quota;
    public static bool QuotaMetNow => Instance == null || !Instance.IsSpawned || Instance.QuotaMet;
    public bool IsGameOver => gameOver.Value;
    public string GameOverReason => gameOverReason.Value.ToString();

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        var save = GameLaunch.CurrentSave;
        money.Value = save != null ? save.money : startMoney;
        day.Value = save != null ? Mathf.Max(1, save.day) : 1;
        deliveries.Value = save != null ? save.deliveries : 0;
        deliveriesToday.Value = save != null ? save.deliveriesToday : 0;
        quota.Value = save != null && save.quota > 0 ? save.quota : Round10(UnityEngine.Random.Range(day1Quota.x, day1Quota.y + 1));
        joinCode.Value = GameLaunch.JoinCode ?? "";
    }

    private void Update()
    {
        if (IsSpawned && IsServer && !gameOver.Value)
            unsavedSeconds += Time.unscaledDeltaTime;
    }

    private void OnApplicationQuit() => SaveNow();

    // ---- host only ----

    public void AddMoney(int amount)
    {
        if (!IsServer) return;
        money.Value += amount;
        if (amount > 0 && runStarted.Value) dayEarned.Value += amount;
    }

    public void AddDelivery()
    {
        if (IsServer)
        {
            deliveries.Value++;
            deliveriesToday.Value++;
        }
    }

    // A player died (death system not built yet; call this from it).
    public void AddDeath()
    {
        if (IsServer) deathsToday.Value++;
    }

    // The team drove out of the factory: today's run (profit, time, deliveries, deaths) starts now.
    // Money spent at the factory before leaving doesn't count against the quota.
    public void BeginRun()
    {
        if (!IsServer) return;
        dayStartMoney.Value = money.Value;
        dayEarned.Value = 0;
        dayStartTime.Value = NetworkManager.ServerTime.Time;
        deliveriesToday.Value = 0;
        deathsToday.Value = 0;
        runStarted.Value = true;
    }

    // Back at the factory with the quota done: next day.
    public void EndDay()
    {
        if (!IsServer || gameOver.Value) return;
        day.Value++;
        quota.Value = Mathf.Min(quotaMax, Round10(quota.Value * (1f + UnityEngine.Random.Range(dailyGrowth.x, dailyGrowth.y))));
        deliveriesToday.Value = 0;
        deathsToday.Value = 0;
        runStarted.Value = false;
        SaveNow();
        GameLaunch.MarkDayStart();   // RESTART DAY comes back to here
    }

    public void EndGame(string reason)
    {
        if (!IsServer || gameOver.Value)
            return;
        gameOverReason.Value = reason;
        gameOver.Value = true;
    }

    // Writes the save slot. Mid-delivery only the time played is updated (the team's progress is
    // saved before and after deliveries, never halfway through one).
    public void SaveNow()
    {
        var save = GameLaunch.CurrentSave;
        if (!IsSpawned || !IsServer || save == null || GameLaunch.CurrentSlot < 0)
            return;

        save.playSeconds += unsavedSeconds;
        unsavedSeconds = 0;
        save.lastPlayed = DateTime.UtcNow.Ticks;

        bool midDelivery = MissionManager.Instance != null && MissionManager.Instance.HasActive;
        if (!midDelivery)
        {
            save.money = money.Value;
            save.day = day.Value;
            save.deliveries = deliveries.Value;
            save.deliveriesToday = deliveriesToday.Value;
            save.quota = quota.Value;
            if (ShopManager.Instance != null) save.shopOwned = ShopManager.Instance.OwnedCounts();
            if (UpgradeManager.Instance != null) UpgradeManager.Instance.WriteTo(save);
            save.items = TeamItems.Capture();
            save.hasItems = true;
        }
        SaveSystem.Write(GameLaunch.CurrentSlot, save);
    }

    private static int Round10(float v) => Mathf.Max(10, Mathf.RoundToInt(v / 10f) * 10);

    public static string FormatMoney(int amount) => (amount < 0 ? "-$" : "$") + Mathf.Abs(amount).ToString("N0");
}
