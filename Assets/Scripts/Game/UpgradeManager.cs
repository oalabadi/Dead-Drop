using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Van upgrades bought on the computer's UPGRADES tab. Each track starts at tier 0 (stock) and
// goes up one tier per purchase. The controller buys with the team's money; the host checks it.
//   Fuel economy  3 tiers  less fuel burned
//   Storage       3 tiers  unlocks more shelves (set "Unlock Tier" on each ItemShelf)
//   Radar         3 tiers  blips are placed more accurately and update faster
//   Stamina       3 tiers  everyone: more stamina and faster sprint (totals per tier below)
//   Health        3 tiers  everyone: more max health (% of base, totals per tier below)
public class UpgradeManager : NetworkBehaviour
{
    public enum Track { Fuel, Storage, Radar, Stamina, Health }
    public const int TrackCount = 5;

    [Serializable]
    public class UpgradeTrack
    {
        public string name;
        [Tooltip("Price of each tier, in order. The number of entries is the number of tiers.")]
        public int[] prices;
        [Tooltip("What each level does, stock first (one more entry than prices). Shown on the computer.")]
        public string[] effects;
        public int MaxTier => prices != null ? prices.Length : 0;
    }

    public static UpgradeManager Instance { get; private set; }

    [SerializeField] private UpgradeTrack fuel = new UpgradeTrack
    {
        name = "Fuel Economy",
        prices = new[] { 150, 300, 450 },
        effects = new[] { "Stock engine", "-15% fuel use", "-30% fuel use", "-45% fuel use" },
    };
    [Tooltip("Fuel use multiplier per tier, stock first.")]
    [SerializeField] private float[] fuelUse = { 1f, 0.85f, 0.7f, 0.55f };

    [SerializeField] private UpgradeTrack storage = new UpgradeTrack
    {
        name = "Storage Room",
        prices = new[] { 250, 350, 500 },
        effects = new[] { "4 shelves", "6 shelves", "7 shelves", "All 8 shelves" },
    };

    [SerializeField] private UpgradeTrack radar = new UpgradeTrack
    {
        name = "Radar Accuracy",
        prices = new[] { 199, 399, 599 },
        effects = new[] { "Rough blips", "Better blips", "Sharp blips", "Pinpoint blips" },
    };
    [Tooltip("How far off (metres) a radar blip can be, per tier, stock first.")]
    [SerializeField] private float[] radarError = { 12f, 6f, 2.5f, 0.5f };
    [Tooltip("Seconds between radar updates, per tier, stock first.")]
    [SerializeField] private float[] radarInterval = { 3f, 2f, 1.2f, 0.6f };

    [SerializeField] private UpgradeTrack stamina = new UpgradeTrack
    {
        name = "Stamina",
        prices = new[] { 300, 400, 699 },
        effects = new[] { "Normal stamina", "+10% stamina, +5% sprint", "+30% stamina, +10% sprint", "+40% stamina, +20% sprint" },
    };
    [Tooltip("Total extra stamina per tier, stock first (0.3 = +30%).")]
    [SerializeField] private float[] staminaBonus = { 0f, 0.1f, 0.3f, 0.4f };
    [Tooltip("Total extra sprint speed per tier, stock first (0.1 = +10%).")]
    [SerializeField] private float[] sprintBonus = { 0f, 0.05f, 0.1f, 0.2f };

    [SerializeField] private UpgradeTrack health = new UpgradeTrack
    {
        name = "Health",
        prices = new[] { 200, 321, 1 },
        effects = new[] { "Base health", "+25% health", "+50% health", "+100% health" },
    };
    [Tooltip("Total extra max health per tier, stock first, as a share of base health (0.5 = +50%).")]
    [SerializeField] private float[] healthBonus = { 0f, 0.25f, 0.5f, 1f };

    private readonly NetworkVariable<int> fuelTier = new NetworkVariable<int>();
    private readonly NetworkVariable<int> storageTier = new NetworkVariable<int>();
    private readonly NetworkVariable<int> radarTier = new NetworkVariable<int>();
    private readonly NetworkVariable<int> staminaTier = new NetworkVariable<int>();
    private readonly NetworkVariable<int> healthTier = new NetworkVariable<int>();
    private readonly NetworkVariable<FixedString128Bytes> lastMessage = new NetworkVariable<FixedString128Bytes>();

    // Fired on everyone when any tier changes (shelves listen to this to lock/unlock).
    public static event Action Changed;

    // The line at the bottom of the computer screen. Gone 10 s after it was set (same for everyone).
    public string LastMessage => IsSpawned && NetworkManager.ServerTime.Time - messageTime.Value <= MessageSeconds ? lastMessage.Value.ToString() : "";
    private const double MessageSeconds = 10.0;
    private readonly NetworkVariable<double> messageTime = new NetworkVariable<double>(-100.0);
    // Host.
    private string Message
    {
        set
        {
            if (value != null && value.Length > 120) value = value.Substring(0, 120);
            lastMessage.Value = value;
            messageTime.Value = NetworkManager.ServerTime.Time;
        }
    }

    // ---- what the rest of the game reads ----
    public static float FuelUseMultiplier => Instance != null ? Pick(Instance.fuelUse, Instance.fuelTier.Value, 1f) : 1f;
    public static int StorageTier => Instance != null ? Instance.storageTier.Value : 0;
    public static float RadarError => Instance != null ? Pick(Instance.radarError, Instance.radarTier.Value, 12f) : 12f;
    public static float RadarInterval => Instance != null ? Pick(Instance.radarInterval, Instance.radarTier.Value, 3f) : 3f;
    public static float StaminaMultiplier => Instance != null ? 1f + Pick(Instance.staminaBonus, Instance.staminaTier.Value, 0f) : 1f;
    public static float SprintMultiplier => Instance != null ? 1f + Pick(Instance.sprintBonus, Instance.staminaTier.Value, 0f) : 1f;
    public static float HealthMultiplier => Instance != null ? 1f + Pick(Instance.healthBonus, Instance.healthTier.Value, 0f) : 1f;

    public UpgradeTrack Get(Track t)
    {
        switch (t)
        {
            case Track.Fuel: return fuel;
            case Track.Storage: return storage;
            case Track.Stamina: return stamina;
            case Track.Health: return health;
            default: return radar;
        }
    }

    private NetworkVariable<int> TierVar(Track t)
    {
        switch (t)
        {
            case Track.Fuel: return fuelTier;
            case Track.Storage: return storageTier;
            case Track.Stamina: return staminaTier;
            case Track.Health: return healthTier;
            default: return radarTier;
        }
    }

    public int Tier(Track t) => TierVar(t).Value;

    public bool IsMaxed(Track t) => Tier(t) >= Get(t).MaxTier;
    public int NextPrice(Track t) => IsMaxed(t) ? 0 : Get(t).prices[Tier(t)];

    public string Effect(Track t, int tier)
    {
        var e = Get(t).effects;
        return e != null && tier >= 0 && tier < e.Length ? e[tier] : "";
    }

    private static float Pick(float[] values, int tier, float fallback) =>
        values == null || values.Length == 0 ? fallback : values[Mathf.Clamp(tier, 0, values.Length - 1)];

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        fuelTier.OnValueChanged += OnTierChanged;
        storageTier.OnValueChanged += OnTierChanged;
        radarTier.OnValueChanged += OnTierChanged;
        staminaTier.OnValueChanged += OnTierChanged;
        healthTier.OnValueChanged += OnTierChanged;

        if (IsServer)
        {
            var save = GameLaunch.CurrentSave;
            if (save != null)
            {
                fuelTier.Value = Mathf.Clamp(save.fuelTier, 0, fuel.MaxTier);
                storageTier.Value = Mathf.Clamp(save.storageTier, 0, storage.MaxTier);
                radarTier.Value = Mathf.Clamp(save.radarTier, 0, radar.MaxTier);
                staminaTier.Value = Mathf.Clamp(save.staminaTier, 0, stamina.MaxTier);
                healthTier.Value = Mathf.Clamp(save.healthTier, 0, health.MaxTier);
            }
        }
        Changed?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        fuelTier.OnValueChanged -= OnTierChanged;
        storageTier.OnValueChanged -= OnTierChanged;
        radarTier.OnValueChanged -= OnTierChanged;
        staminaTier.OnValueChanged -= OnTierChanged;
        healthTier.OnValueChanged -= OnTierChanged;
    }

    private void OnTierChanged(int oldTier, int newTier) => Changed?.Invoke();

    // Host: copies the tiers into the save.
    public void WriteTo(GameSave save)
    {
        if (save == null) return;
        save.fuelTier = fuelTier.Value;
        save.storageTier = storageTier.Value;
        save.radarTier = radarTier.Value;
        save.staminaTier = staminaTier.Value;
        save.healthTier = healthTier.Value;
    }

    // A sound for everyone (Assets/Sounds/<name>).
    [Rpc(SendTo.Everyone)]
    private void SoundRpc(FixedString32Bytes name) => Sfx.Play2D(name.ToString(), 0.8f);

    public void Buy(Track t)
    {
        if (IsSpawned) BuyRpc((int)t);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void BuyRpc(int track, RpcParams rpcParams = default)
    {
        if (track < 0 || track >= TrackCount || !MissionManager.IsController(rpcParams.Receive.SenderClientId))
            return;

        var t = (Track)track;
        var up = Get(t);
        if (IsMaxed(t))
        {
            Message = up.name + " is maxed out";
            return;
        }

        int price = NextPrice(t);
        var game = GameState.Instance;
        if (game == null || game.Money < price)
        {
            Message = "Not enough money for " + up.name.ToLower();
            return;
        }

        game.AddMoney(-price);
        var v = TierVar(t);
        v.Value = v.Value + 1;
        // More max health: everyone alive gets the extra right away.
        if (t == Track.Health)
        {
            float added = Pick(healthBonus, v.Value, 0f) - Pick(healthBonus, v.Value - 1, 0f);
            foreach (var p in PlayerHealth.All.ToArray())
                if (p != null && p.IsSpawned && !p.IsDead) p.Heal(p.BaseMaxHealth * added);
        }
        Message = up.name + " tier " + v.Value + " (-" + GameState.FormatMoney(price) + ")";
        SoundRpc("Upgrade_Buy");
        game.SaveNow();
    }
}
