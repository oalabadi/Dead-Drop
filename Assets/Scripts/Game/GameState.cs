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
    [SerializeField] private int startMoney = 1000;

    private readonly NetworkVariable<int> money = new NetworkVariable<int>();
    private readonly NetworkVariable<int> day = new NetworkVariable<int>(1);
    private readonly NetworkVariable<int> deliveries = new NetworkVariable<int>();
    private readonly NetworkVariable<bool> gameOver = new NetworkVariable<bool>();
    private readonly NetworkVariable<FixedString128Bytes> gameOverReason = new NetworkVariable<FixedString128Bytes>();
    private readonly NetworkVariable<FixedString32Bytes> joinCode = new NetworkVariable<FixedString32Bytes>();

    private double unsavedSeconds;

    // The Relay join code for this game, so everyone can share it ("" when hosting by IP).
    public string JoinCode => joinCode.Value.ToString();

    public int Money => money.Value;
    public int Day => day.Value;
    public int Deliveries => deliveries.Value;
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
        if (IsServer)
            money.Value += amount;
    }

    public void AddDelivery()
    {
        if (IsServer)
            deliveries.Value++;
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
            if (ShopManager.Instance != null) save.shopOwned = ShopManager.Instance.OwnedCounts();
        }
        SaveSystem.Write(GameLaunch.CurrentSlot, save);
    }

    public static string FormatMoney(int amount) => (amount < 0 ? "-$" : "$") + Mathf.Abs(amount).ToString("N0");
}
