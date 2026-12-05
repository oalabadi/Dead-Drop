using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The controller's computer: a world-space canvas on the van's monitor.
// Tabs on the left switch between DELIVERIES and SHOP.
// Deliveries: click one to open its page, then ACCEPT DELIVERY (or the back arrow).
// While a delivery is running: timer, PRINT MAP and ABANDON.
// Everyone sees the screen; only whoever sits in the controller chair can click it.
[DefaultExecutionOrder(250)]   // cursor clicks after the seat has placed the camera
public class VanComputer : MonoBehaviour
{
    [Serializable]
    public class JobRow
    {
        public Button button;
        public Image background;
        public TMP_Text title;
        public TMP_Text details;
        public TMP_Text reward;
        [Tooltip("Shown while the cursor is on the row.")]
        public GameObject acceptHint;
    }

    [Serializable]
    public class UpgradeRow
    {
        public TMP_Text name;
        [Tooltip("\"TIER 2 / 5\"")]
        public TMP_Text tier;
        [Tooltip("Now: ... / Next: ...")]
        public TMP_Text effect;
        public Button buy;
        public TMP_Text buyLabel;
        [Tooltip("Optional: one small box per tier, lit up when owned.")]
        public Image[] pips;
    }

    [Serializable]
    public class ShopCard
    {
        public Image photo;
        public GameObject photoPlaceholder;
        public TMP_Text name;
        public TMP_Text price;
        public Button buy;
    }

    private enum Tab { Deliveries, Shop, Upgrades }

    [SerializeField] private VanSeat controllerSeat;
    [SerializeField] private GraphicRaycaster raycaster;

    [Header("Header / footer")]
    [SerializeField] private TMP_Text moneyText;
    [SerializeField] private TMP_Text footerText;

    [Header("Tabs")]
    [SerializeField] private Button deliveriesTab;
    [SerializeField] private Button shopTab;
    [SerializeField] private Button upgradesTab;

    [Header("Delivery list")]
    [SerializeField] private GameObject jobsPanel;
    [SerializeField] private JobRow[] rows;

    [Header("Delivery page (after clicking one)")]
    [SerializeField] private GameObject deliveryPage;
    [SerializeField] private TMP_Text pageTitle;
    [SerializeField] private TMP_Text pageDetails;
    [SerializeField] private TMP_Text pageReward;
    [SerializeField] private Button pageAccept;
    [SerializeField] private Button pageBack;

    [Header("Current delivery")]
    [SerializeField] private GameObject activePanel;
    [SerializeField] private TMP_Text activeTitle;
    [SerializeField] private TMP_Text activeDetails;
    [SerializeField] private TMP_Text activeTimer;
    [SerializeField] private TMP_Text activeReward;
    [SerializeField] private Button abandonButton;
    [SerializeField] private Image abandonBackground;
    [SerializeField] private TMP_Text abandonLabel;
    [SerializeField] private Button printMapButton;
    [SerializeField] private TMP_Text printMapLabel;
    [Tooltip("Placeholder paper that appears at the printer once the map is printed.")]
    [SerializeField] private GameObject printedMap;

    [Header("Shop")]
    [SerializeField] private GameObject shopPanel;
    [SerializeField] private ShopCard[] shopCards;

    [Header("Upgrades (rows in order: Fuel, Storage, Radar, Stamina, Health)")]
    [SerializeField] private GameObject upgradesPanel;
    [SerializeField] private UpgradeRow[] upgradeRows;
    [SerializeField] private Color pipOn = new Color(0.45f, 0.95f, 0.5f);
    [SerializeField] private Color pipOff = new Color(0.1f, 0.2f, 0.11f);

    [Header("Look")]
    [SerializeField] private Color buttonColor = new Color(0.06f, 0.13f, 0.07f);
    [SerializeField] private Color hoverColor = new Color(0.14f, 0.32f, 0.16f);
    [SerializeField] private Color selectedTabColor = new Color(0.1f, 0.24f, 0.12f);
    [SerializeField] private float refreshRate = 5f;

    private readonly int[] rowIds = new int[8];
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private Button hovered;
    private float nextRefresh;
    private Tab tab = Tab.Deliveries;
    private int openOfferId;   // delivery page showing this offer (0 = the list)

    private void Awake()
    {
        for (int i = 0; i < rows.Length; i++)
        {
            int index = i;
            rows[i].button.onClick.AddListener(() => { openOfferId = rowIds[index]; Share(); Refresh(); });
        }
        Listen(pageBack, () => { openOfferId = 0; Share(); Refresh(); });
        Listen(pageAccept, () =>
        {
            if (MissionManager.Instance != null && openOfferId != 0) MissionManager.Instance.Accept(openOfferId);
            openOfferId = 0; Share();
        });
        Listen(abandonButton, () => { if (MissionManager.Instance != null) MissionManager.Instance.Abandon(); });
        Listen(printMapButton, () => { if (MissionManager.Instance != null) MissionManager.Instance.PrintMap(); });
        Listen(deliveriesTab, () => { tab = Tab.Deliveries; Share(); Refresh(); RepaintTabs(); });
        Listen(shopTab, () => { tab = Tab.Shop; Share(); Refresh(); RepaintTabs(); });
        Listen(upgradesTab, () => { tab = Tab.Upgrades; Share(); Refresh(); RepaintTabs(); });
        if (upgradeRows != null)
        {
            for (int i = 0; i < upgradeRows.Length; i++)
            {
                var track = (UpgradeManager.Track)i;
                Listen(upgradeRows[i].buy, () => { if (UpgradeManager.Instance != null) UpgradeManager.Instance.Buy(track); });
            }
        }
        if (shopCards != null)
        {
            for (int i = 0; i < shopCards.Length; i++)
            {
                int index = i;
                Listen(shopCards[i].buy, () => { if (ShopManager.Instance != null) ShopManager.Instance.Buy(index); });
            }
        }
        if (printedMap != null) printedMap.SetActive(false);
        RepaintTabs();
    }

    // ---- the same screen for everyone ----
    // The controller's clicks change the view right away here and are sent to the host; everyone
    // else follows the host's copy (tab + open delivery page).
    private int seenTab = -1, seenOffer = -1;

    private void Share()
    {
        var missions = MissionManager.Instance;
        if (missions == null || !missions.IsSpawned) return;
        seenTab = (int)tab; seenOffer = openOfferId;   // don't jump back while the host catches up
        missions.SetScreen((int)tab, openOfferId);
    }

    private void FollowSharedView(MissionManager missions)
    {
        int nTab = missions.ScreenTab, nOffer = missions.ScreenOffer;
        if (nTab == seenTab && nOffer == seenOffer) return;
        seenTab = nTab; seenOffer = nOffer;
        tab = (Tab)Mathf.Clamp(nTab, 0, 2);
        openOfferId = nOffer;
        RepaintTabs();
    }

    // ---- REFRESH button (bottom right of the deliveries list) ----
    private Button refreshButton;
    private TMP_Text refreshLabel;
    private Vector2 footerPos, footerSize;
    private bool footerSaved;

    private void BuildRefreshButton()
    {
        if (refreshButton != null || pageAccept == null || footerText == null) return;
        var go = Instantiate(pageAccept.gameObject, footerText.transform.parent, false);
        go.name = "Refresh_Button";
        var r = (RectTransform)go.transform;
        var f = (RectTransform)footerText.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(150f, 30f);
        r.anchoredPosition = new Vector2(f.anchoredPosition.x + f.sizeDelta.x * 0.5f - 75f, f.anchoredPosition.y);
        refreshButton = go.GetComponent<Button>();
        refreshButton.onClick = new Button.ButtonClickedEvent();
        refreshButton.onClick.AddListener(() =>
        {
            if (MissionManager.Instance != null) MissionManager.Instance.RefreshBoard();
        });
        refreshLabel = go.GetComponentInChildren<TMP_Text>(true);
        if (refreshLabel != null)
        {
            refreshLabel.fontSize = Mathf.Min(refreshLabel.fontSize, 18f);
            refreshLabel.enableAutoSizing = false;
            ((RectTransform)refreshLabel.transform).sizeDelta = r.sizeDelta;
        }
        footerPos = f.anchoredPosition; footerSize = f.sizeDelta; footerSaved = true;
        go.SetActive(false);
    }

    private void ShowRefresh(bool show, MissionManager missions)
    {
        if (refreshButton == null) BuildRefreshButton();
        if (refreshButton == null) return;
        Show(refreshButton.gameObject, show);
        // The footer message makes room for the button.
        if (footerSaved)
        {
            var f = (RectTransform)footerText.transform;
            f.sizeDelta = show ? new Vector2(footerSize.x - 170f, footerSize.y) : footerSize;
            f.anchoredPosition = show ? new Vector2(footerPos.x - 85f, footerPos.y) : footerPos;
        }
        if (!show) return;
        int left = missions.RefreshesLeft;
        refreshButton.interactable = left > 0;
        if (refreshLabel != null) refreshLabel.text = "REFRESH  " + left + "/" + missions.RefreshesPerDay;
    }

    private static void Listen(Button b, UnityEngine.Events.UnityAction action)
    {
        if (b != null) b.onClick.AddListener(action);
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 1f / refreshRate;
            Refresh();
        }
    }

    // After the seat has moved the camera with the van this frame: otherwise, with the van moving,
    // the click ray comes from last frame's eye position and misses the buttons.
    private void LateUpdate() => HandleCursor();

    private void Refresh()
    {
        var game = GameState.Instance;
        var missions = MissionManager.Instance;
        var shop = ShopManager.Instance;
        bool online = missions != null && missions.IsSpawned;
        if (online) FollowSharedView(missions);

        // Money and today's quota (profit made since leaving the factory / needed).
        moneyText.text = game != null && game.IsSpawned
            ? GameState.FormatMoney(game.Money) + "   <size=70%><color=" + (game.QuotaMet ? "#6BE36B" : "#FFC24A") + ">QUOTA " + GameState.FormatMoney(game.QuotaProgress) + " / " + GameState.FormatMoney(game.Quota) + "</color></size>"
            : "";
        if (!online) footerText.text = "NO SIGNAL";
        else if (tab == Tab.Shop) footerText.text = shop != null && shop.IsSpawned ? shop.LastMessage : "";
        else if (tab == Tab.Upgrades) footerText.text = UpgradeManager.Instance != null && UpgradeManager.Instance.IsSpawned ? UpgradeManager.Instance.LastMessage : "";
        else footerText.text = missions.LastMessage;

        bool busy = online && missions.HasActive;
        bool shopOpen = online && tab == Tab.Shop;
        bool upgradesOpen = online && tab == Tab.Upgrades;
        bool menuTab = shopOpen || upgradesOpen;   // a tab that replaces the delivery screens
        bool pageOpen = online && !menuTab && !busy && openOfferId != 0 && FindOffer(missions, openOfferId, out _);
        if (!pageOpen) openOfferId = 0;

        Show(shopPanel, shopOpen);
        Show(upgradesPanel, upgradesOpen);
        // Deliveries can only be loaded once the van is out of the factory.
        bool factoryLock = online && !menuTab && !busy && VanController.InFactory;
        if (factoryLock) { pageOpen = false; openOfferId = 0; }
        ShowFactoryNotice(factoryLock);
        Show(activePanel, online && !menuTab && busy);
        Show(deliveryPage, pageOpen);
        Show(jobsPanel, online && !menuTab && !busy && !pageOpen && !factoryLock);
        ShowRefresh(online && !menuTab && !busy && !pageOpen && !factoryLock, missions);
        if (printedMap != null) printedMap.SetActive(busy && missions.MapPrinted);

        if (shopOpen) RefreshShop(shop);
        else if (upgradesOpen) RefreshUpgrades(UpgradeManager.Instance);
        else if (busy) RefreshActive(missions);
        else if (pageOpen) RefreshPage(missions);
        else if (online && !factoryLock) RefreshList(missions);
    }

    private TMP_Text factoryNotice;

    private void ShowFactoryNotice(bool show)
    {
        if (factoryNotice == null)
        {
            if (!show || jobsPanel == null) return;
            var go = new GameObject("Factory Notice", typeof(RectTransform));
            var r = (RectTransform)go.transform;
            var src = (RectTransform)jobsPanel.transform;
            r.SetParent(src.parent, false);
            r.anchorMin = src.anchorMin; r.anchorMax = src.anchorMax; r.pivot = src.pivot;
            r.anchoredPosition = src.anchoredPosition; r.sizeDelta = src.sizeDelta;
            r.localRotation = Quaternion.identity; r.localScale = Vector3.one;
            factoryNotice = go.AddComponent<TextMeshProUGUI>();
            var like = activeTitle != null ? activeTitle : footerText;
            if (like != null) { factoryNotice.font = like.font; factoryNotice.color = like.color; factoryNotice.fontSize = like.fontSize; }
            factoryNotice.alignment = TextAlignmentOptions.Center;
            factoryNotice.raycastTarget = false;
            factoryNotice.text = "EXIT THE FACTORY TO LOAD DELIVERIES";
        }
        if (factoryNotice.gameObject.activeSelf != show) factoryNotice.gameObject.SetActive(show);
    }

    private void RefreshList(MissionManager missions)
    {
        var offers = missions.Offers;
        for (int i = 0; i < rows.Length; i++)
        {
            bool show = i < offers.Count;
            rows[i].button.gameObject.SetActive(show);
            rowIds[i] = show ? offers[i].Id : 0;
            if (!show) continue;

            var m = offers[i];
            rows[i].title.text = "HOUSE " + m.House + "  -  " + m.TypeName;
            rows[i].details.text = m.PackagesText + "  |  " + m.DistanceText + "  |  " + MissionData.Clock(m.TimeLimit);
            rows[i].reward.text = GameState.FormatMoney(m.Reward);
        }
    }

    private void RefreshPage(MissionManager missions)
    {
        FindOffer(missions, openOfferId, out var m);
        pageTitle.text = "HOUSE " + m.House + "  -  " + m.TypeName;
        pageDetails.text = "Packages: " + m.PackagesText +
                           "\nDistance: " + m.DistanceText +
                           "\nTime limit: " + MissionData.Clock(m.TimeLimit) +
                           "\nDifficulty: " + m.DifficultyText;
        if (pageReward != null)
            pageReward.text = "Pays " + GameState.FormatMoney(m.Reward) + "   |   Late: -" + GameState.FormatMoney(missions.PenaltyFor(m));
    }

    private void RefreshActive(MissionManager missions)
    {
        var m = missions.Active;
        activeTitle.text = "HOUSE " + m.House + "  -  " + m.TypeName;
        string progress = m.Type == MissionType.Deliver
            ? "\nOn the drop pad: " + missions.DoneCount + "/" + m.PackageCount
            : "\nBoxes on van shelves: " + missions.ReturnStowed + "/" + m.PackageCount;
        activeDetails.text = "Packages: " + m.PackagesText + "\nDistance: " + m.DistanceText + "\nDifficulty: " + m.DifficultyText + progress;
        activeTimer.text = MissionData.Clock(missions.TimeLeft);
        activeReward.text = "Pays " + GameState.FormatMoney(m.Reward);
        abandonLabel.text = "ABANDON (-" + GameState.FormatMoney(missions.PenaltyFor(m)) + ")";
        if (printMapLabel != null) printMapLabel.text = missions.MapPrinted ? "MAP PRINTED" : "PRINT MAP";
        if (printMapButton != null) printMapButton.interactable = !missions.MapPrinted;
    }

    private void RefreshShop(ShopManager shop)
    {
        if (shopCards == null) return;
        for (int i = 0; i < shopCards.Length; i++)
        {
            var card = shopCards[i];
            bool has = shop != null && shop.IsSpawned && i < shop.Items.Length;
            if (!has) continue;
            var item = shop.Items[i];
            card.name.text = item.name.ToUpperInvariant();
            int owned = shop.Owned(i);
            card.price.text = GameState.FormatMoney(shop.Price(i))
                + (item.maxOwned > 0 && owned >= item.maxOwned ? "   owned" : "")
                + (VanController.InFactory ? "" : "  <size=70%><color=#FFC24A>+" + Mathf.RoundToInt(shop.AwayFee * 100f) + "%</color></size>");
            bool hasPhoto = item.photo != null;
            if (card.photo != null)
            {
                card.photo.sprite = item.photo;
                card.photo.enabled = hasPhoto;
            }
            if (card.photoPlaceholder != null) card.photoPlaceholder.SetActive(!hasPhoto);
        }
    }

    private void RefreshUpgrades(UpgradeManager up)
    {
        if (upgradeRows == null || up == null || !up.IsSpawned) return;
        var game = GameState.Instance;
        for (int i = 0; i < upgradeRows.Length && i < UpgradeManager.TrackCount; i++)
        {
            var row = upgradeRows[i];
            var t = (UpgradeManager.Track)i;
            var info = up.Get(t);
            int tier = up.Tier(t);
            bool maxed = up.IsMaxed(t);
            int price = up.NextPrice(t);

            if (row.name != null) row.name.text = info.name.ToUpperInvariant();
            if (row.tier != null) row.tier.text = "TIER " + tier + " / " + info.MaxTier;
            if (row.effect != null && row.effect.gameObject.activeSelf) row.effect.gameObject.SetActive(false);   // no now / next text
            if (row.buyLabel != null) row.buyLabel.text = maxed ? "MAXED" : "BUY  " + GameState.FormatMoney(price);
            if (row.buy != null) row.buy.interactable = !maxed && game != null && game.Money >= price;
            if (row.pips != null)
                for (int p = 0; p < row.pips.Length; p++)
                    if (row.pips[p] != null)
                    {
                        row.pips[p].gameObject.SetActive(p < info.MaxTier);   // one box per tier
                        row.pips[p].color = p < tier ? pipOn : pipOff;
                    }
        }
    }

    private static bool FindOffer(MissionManager missions, int id, out MissionData offer)
    {
        foreach (var m in missions.Offers)
        {
            if (m.Id == id) { offer = m; return true; }
        }
        offer = default;
        return false;
    }

    private static void Show(GameObject go, bool on)
    {
        if (go != null && go.activeSelf != on) go.SetActive(on);
    }

    // Only the player in the controller chair can click; the cursor is theirs.
    private void HandleCursor()
    {
        Button over = null;
        var cursor = ScreenCursor.Current;
        var seating = PlayerSeating.Local;
        bool mine = cursor != null && seating != null && seating.Seat == controllerSeat;

        if (mine && raycaster != null && EventSystem.current != null)
        {
            var data = new PointerEventData(EventSystem.current) { position = cursor.ScreenPosition };
            hits.Clear();
            raycaster.Raycast(data, hits);
            foreach (var hit in hits)
            {
                var b = hit.gameObject.GetComponentInParent<Button>();
                if (b != null && b.interactable && b.gameObject.activeInHierarchy)
                {
                    over = b;
                    break;
                }
            }
        }

        if (over != hovered)
        {
            SetHover(hovered, false);
            SetHover(over, true);
            hovered = over;
        }

        if (mine && over != null && cursor.ClickedThisFrame)
            over.onClick.Invoke();
    }

    private Color BaseColor(Button b) =>
        (b == deliveriesTab && tab == Tab.Deliveries) || (b == shopTab && tab == Tab.Shop) || (b == upgradesTab && tab == Tab.Upgrades) ? selectedTabColor : buttonColor;

    private void RepaintTabs()
    {
        foreach (var b in new[] { deliveriesTab, shopTab, upgradesTab })
        {
            if (b != null && b.targetGraphic is Image img && b != hovered)
                img.color = BaseColor(b);
        }
    }

    private void SetHover(Button b, bool on)
    {
        if (b == null) return;
        var img = b.targetGraphic as Image;
        if (img != null)
            img.color = on ? hoverColor : BaseColor(b);

        foreach (var row in rows)
        {
            if (row.button == b && row.acceptHint != null)
                row.acceptHint.SetActive(on);
        }
    }
}
