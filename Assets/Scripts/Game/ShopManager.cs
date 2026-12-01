using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// The van computer's shop. The controller buys with the team's money; the host checks the price
// and limits (only one gun). The items themselves don't exist yet, so buying just adds to the
// "owned" count; hook the real item spawning up later in BuyRpc.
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
    }

    public static ShopManager Instance { get; private set; }

    [SerializeField] private ShopItem[] items =
    {
        new ShopItem { name = "Axe", price = 150 },
        new ShopItem { name = "Shovel", price = 90 },
        new ShopItem { name = "Flash Light", price = 40 },
        new ShopItem { name = "Gun", price = 400, maxOwned = 1 },
        new ShopItem { name = "Food", price = 25 },
    };

    private NetworkList<int> owned;
    private readonly NetworkVariable<FixedString128Bytes> lastMessage = new NetworkVariable<FixedString128Bytes>();

    public ShopItem[] Items => items;
    public string LastMessage => lastMessage.Value.ToString();
    public int Owned(int index) => owned != null && index >= 0 && index < owned.Count ? owned[index] : 0;

    private void Awake()
    {
        Instance = this;
        owned = new NetworkList<int>();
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
        if (item.maxOwned > 0 && owned[index] >= item.maxOwned)
        {
            lastMessage.Value = item.maxOwned == 1 ? "You can only own one " + item.name.ToLower() : "Can't carry more of that";
            return;
        }
        if (game == null || game.Money < item.price)
        {
            lastMessage.Value = "Not enough money for the " + item.name.ToLower();
            return;
        }

        game.AddMoney(-item.price);
        owned[index] = owned[index] + 1;
        lastMessage.Value = "Bought " + item.name + " (-" + GameState.FormatMoney(item.price) + ")";
        game.SaveNow();
    }
}
