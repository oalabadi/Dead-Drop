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
    public class ShopCard
    {
        public Image photo;
        public GameObject photoPlaceholder;
        public TMP_Text name;
        public TMP_Text price;
        public Button buy;
    }

    private enum Tab { Deliveries, Shop }

    [SerializeField] private VanSeat controllerSeat;
    [SerializeField] private GraphicRaycaster raycaster;

    [Header("Header / footer")]
    [SerializeField] private TMP_Text moneyText;
    [SerializeField] private TMP_Text footerText;

    [Header("Tabs")]
    [SerializeField] private Button deliveriesTab;
    [SerializeField] private Button shopTab;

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
            rows[i].button.onClick.AddListener(() => { openOfferId = rowIds[index]; Refresh(); });
        }
        Listen(pageBack, () => { openOfferId = 0; Refresh(); });
        Listen(pageAccept, () =>
        {
            if (MissionManager.Instance != null && openOfferId != 0) MissionManager.Instance.Accept(openOfferId);
            openOfferId = 0;
        });
        Listen(abandonButton, () => { if (MissionManager.Instance != null) MissionManager.Instance.Abandon(); });
        Listen(printMapButton, () => { if (MissionManager.Instance != null) MissionManager.Instance.PrintMap(); });
        Listen(deliveriesTab, () => { tab = Tab.Deliveries; Refresh(); RepaintTabs(); });
        Listen(shopTab, () => { tab = Tab.Shop; Refresh(); RepaintTabs(); });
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
        HandleCursor();
    }

    private void Refresh()
    {
        var game = GameState.Instance;
        var missions = MissionManager.Instance;
        var shop = ShopManager.Instance;
        bool online = missions != null && missions.IsSpawned;

        moneyText.text = game != null && game.IsSpawned ? GameState.FormatMoney(game.Money) : "";
        if (!online) footerText.text = "NO SIGNAL";
        else if (tab == Tab.Shop) footerText.text = shop != null && shop.IsSpawned ? shop.LastMessage : "";
        else footerText.text = missions.LastMessage;

        bool busy = online && missions.HasActive;
        bool shopOpen = online && tab == Tab.Shop;
        bool pageOpen = online && !shopOpen && !busy && openOfferId != 0 && FindOffer(missions, openOfferId, out _);
        if (!pageOpen) openOfferId = 0;

        Show(shopPanel, shopOpen);
        Show(activePanel, online && !shopOpen && busy);
        Show(deliveryPage, pageOpen);
        Show(jobsPanel, online && !shopOpen && !busy && !pageOpen);
        if (printedMap != null) printedMap.SetActive(busy && missions.MapPrinted);

        if (shopOpen) RefreshShop(shop);
        else if (busy) RefreshActive(missions);
        else if (pageOpen) RefreshPage(missions);
        else if (online) RefreshList(missions);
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
        activeDetails.text = "Packages: " + m.PackagesText + "\nDistance: " + m.DistanceText + "\nDifficulty: " + m.DifficultyText;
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
            card.price.text = GameState.FormatMoney(item.price) + (owned > 0 ? "   owned " + owned : "");
            bool hasPhoto = item.photo != null;
            if (card.photo != null)
            {
                card.photo.sprite = item.photo;
                card.photo.enabled = hasPhoto;
            }
            if (card.photoPlaceholder != null) card.photoPlaceholder.SetActive(!hasPhoto);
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
        (b == deliveriesTab && tab == Tab.Deliveries) || (b == shopTab && tab == Tab.Shop) ? selectedTabColor : buttonColor;

    private void RepaintTabs()
    {
        foreach (var b in new[] { deliveriesTab, shopTab })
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
