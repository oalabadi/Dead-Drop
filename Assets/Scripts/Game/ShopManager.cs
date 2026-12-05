using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// One bought item on its way to the factory's pickup platform.
public struct PickupOrder : INetworkSerializable, IEquatable<PickupOrder>
{
    public int Item;
    public double ReadyAt;   // server time
    public bool AtStore;     // bought out on a map: goes to the store table there

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref Item);
        s.SerializeValue(ref ReadyAt);
        s.SerializeValue(ref AtStore);
    }

    public bool Equals(PickupOrder o) => Item == o.Item && ReadyAt == o.ReadyAt && AtStore == o.AtStore;
}

// The van computer's shop. The controller buys with the team's money; the host checks the price
// and limits (only one gun). Bought items are shipped to the factory: after a delay they appear on
// the PICKUP platform there (if the team is out on a map, they're waiting when it gets back).
public class ShopManager : NetworkBehaviour
{
    [Serializable]
    public class ShopItem
    {
        public string name;
        public int price;
        [Tooltip("How many the team can own at once (0 = no limit).")]
        public int maxOwned;
        [Tooltip("Picture on the shop card (leave empty for the placeholder).")]
        public Sprite photo;
        [Tooltip("What appears on the pickup platform (empty = not built yet, only counted).")]
        public NetworkObject prefab;
        [Tooltip("How many of the prefab one purchase gives.")]
        public int amount = 1;
        [Tooltip("Each one the team owns multiplies the price by this (0 = fixed price).")]
        public float priceGrowth;
        [Tooltip("The price never goes above this, before the away fee (0 = no cap).")]
        public int maxPrice;
    }

    public static ShopManager Instance { get; private set; }

    [SerializeField] private ShopItem[] items =
    {
        new ShopItem { name = "Axe", price = 180 },
        new ShopItem { name = "Shovel", price = 99 },
        new ShopItem { name = "Flash Light", price = 55 },
        new ShopItem { name = "Pistol", price = 500, priceGrowth = 1.5f, maxPrice = 5000 },
        new ShopItem { name = "Food Cans", price = 36 },
        new ShopItem { name = "Pistol Ammo (3x)", price = 50 },
        new ShopItem { name = "Engine", price = 600 },
        new ShopItem { name = "Gearbox", price = 400 },
        new ShopItem { name = "Revive Machine", price = 1500, maxOwned = 1 },
    };
    [Tooltip("Bought away from the factory: seconds until it is on the store table (not shown to players).")]
    [SerializeField] private float storeDelay = 60f;
    [Tooltip("Extra cost for buying while out on a map (0.15 = 15%).")]
    [SerializeField] private float awayFee = 0.15f;

    private NetworkList<int> owned;
    private NetworkList<PickupOrder> orders;
    private readonly NetworkVariable<FixedString128Bytes> lastMessage = new NetworkVariable<FixedString128Bytes>();

    public ShopItem[] Items => items;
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
    public int Owned(int index) => owned != null && index >= 0 && index < owned.Count ? owned[index] : 0;
    public NetworkList<PickupOrder> Orders => orders;

    private void Awake()
    {
        Instance = this;
        owned = new NetworkList<int>();
        orders = new NetworkList<PickupOrder>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        var saved = GameLaunch.CurrentSave != null ? GameLaunch.CurrentSave.shopOwned : null;
        while (owned.Count < items.Length)
            owned.Add(saved != null && owned.Count < saved.Length ? saved[owned.Count] : 0);
    }

    public int[] OwnedCounts()
    {
        var result = new int[owned != null ? owned.Count : 0];
        for (int i = 0; i < result.Length; i++) result[i] = owned[i];
        return result;
    }

    // Price right now: some items (the pistol) cost more for each one the team owns, and buying
    // away from the factory adds the delivery fee.
    public int Price(int index)
    {
        if (index < 0 || index >= items.Length) return 0;
        var item = items[index];
        float p = item.price;
        if (item.priceGrowth > 1f) p *= Mathf.Pow(item.priceGrowth, Owned(index));
        if (item.maxPrice > 0) p = Mathf.Min(p, item.maxPrice);
        if (!VanController.InFactory) p *= 1f + awayFee;
        return Mathf.RoundToInt(p);
    }

    public float AwayFee => awayFee;

    // A sound for everyone (Assets/Sounds/<name>).
    [Rpc(SendTo.Everyone)]
    private void SoundRpc(FixedString32Bytes name) => Sfx.Play2D(name.ToString(), 0.8f);

    public void Buy(int index)
    {
        if (IsSpawned) BuyRpc(index);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void BuyRpc(int index, RpcParams rpcParams = default)
    {
        if (index < 0 || index >= items.Length || !MissionManager.IsController(rpcParams.Receive.SenderClientId))
            return;

        var item = items[index];
        var game = GameState.Instance;
        int price = Price(index);
        if (item.maxOwned > 0 && owned[index] >= item.maxOwned)
        {
            Message = item.maxOwned == 1 ? "You can only own one " + item.name.ToLower() : "Can't carry more of that";
            return;
        }
        if (game == null || game.Money < price)
        {
            Message = "Not enough money for the " + item.name.ToLower();
            return;
        }

        game.AddMoney(-price);
        owned[index] = owned[index] + 1;
        if (item.prefab != null)
        {
            // At the factory it's on the platform right away; out on a map it's brought to the
            // store after a while (how long isn't shown).
            bool atFactory = VanController.InFactory;
            orders.Add(new PickupOrder { Item = index, AtStore = !atFactory, ReadyAt = NetworkManager.ServerTime.Time + (atFactory ? 0f : storeDelay) });
            Message = atFactory ? "Bought " + item.name + ": it's on the pickup platform"
                                          : "Bought " + item.name + ": pick it up at the store";
        }
        else
        {
            Message = "Bought " + item.name + " (-" + GameState.FormatMoney(price) + ")";
        }
        SoundRpc("Shop_Buy");
        game.SaveNow();
    }

    // Host: the gun was lost/destroyed (it can be bought again).
    public void Lost(ItemKind kind)
    {
        if (!IsServer) return;
        for (int i = 0; i < items.Length; i++)
        {
            var p = items[i].prefab != null ? items[i].prefab.GetComponent<CarryItem>() : null;
            if (p != null && p.Kind == kind && owned[i] > 0) owned[i] = owned[i] - 1;
        }
    }

    // Host: put ready orders on the factory's pickup platform.
    private void Update()
    {
        if (!IsSpawned || !IsServer || orders.Count == 0 || MapTravel.Traveling) return;
        double now = NetworkManager.ServerTime.Time;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            var order = orders[i];
            if (order.ReadyAt > now) continue;
            // Store orders go to the store table on this map; back at the factory (or on a map
            // without a store) they wait on the factory platform instead.
            var platform = order.AtStore && PickupPlatform.Store != null ? PickupPlatform.Store : PickupPlatform.Current;
            if (platform == null) continue;
            var item = items[Mathf.Clamp(order.Item, 0, items.Length - 1)];
            orders.RemoveAt(i);
            for (int k = 0; k < Mathf.Max(1, item.amount); k++)
            {
                var spot = platform.NextSpot();
                var obj = Instantiate(item.prefab, spot.position, spot.rotation);
                obj.Spawn(false);
            }
        }
    }
}
