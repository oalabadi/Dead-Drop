using TMPro;
using UnityEngine;

// Big on-screen messages everyone gets: out of fuel (with the last-chance countdown) and game over.
public class GameAlertsUI : MonoBehaviour
{
    [Header("Out of fuel")]
    [SerializeField] private GameObject fuelAlert;
    [SerializeField] private TMP_Text fuelTitle;
    [SerializeField] private TMP_Text fuelSubtitle;
    [SerializeField] private TMP_Text fuelTimer;
    [SerializeField] private string outOfFuelText = "FUEL RAN OUT!";
    [SerializeField] private string noFuelNearbyText = "no fuel tank is nearby";

    [Header("Game over")]
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private TMP_Text gameOverReason;

    private void Update()
    {
        var game = GameState.Instance;
        bool over = game != null && game.IsSpawned && game.IsGameOver;
        SetActive(gameOverPanel, over);
        if (over && gameOverReason != null)
            gameOverReason.text = game.GameOverReason;
        if (over) ShowGameOverButtons();

        var van = VanController.Main;
        bool empty = !over && van != null && van.IsSpawned && van.OutOfFuel;
        SetActive(fuelAlert, empty);
        if (!empty) return;

        var emergency = VanFuelEmergency.Instance;
        bool counting = emergency != null && emergency.IsCounting;
        fuelTitle.text = outOfFuelText;
        fuelSubtitle.text = emergency != null && emergency.NoFuelNearby ? noFuelNearbyText : "";
        fuelTimer.text = counting ? MissionData.Clock(emergency.TimeLeft) : "";
    }

    // ---- game over: RESTART (host) / LEAVE GAME ----
    private GameObject buttons;

    private void ShowGameOverButtons()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (buttons != null || gameOverPanel == null) return;
        bool host = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsServer;
        buttons = new GameObject("Buttons", typeof(RectTransform));
        buttons.transform.SetParent(gameOverPanel.transform, false);
        ((RectTransform)buttons.transform).anchoredPosition = new Vector2(0f, -150f);
        if (host)
        {
            bool someoneAlive = false;
            foreach (var p in PlayerHealth.All) if (p != null && p.IsSpawned && !p.IsDead) someoneAlive = true;
            var day = MakeButton("RESTART DAY", new Vector2(-260f, 0f), () => GameLaunch.RestartDay());
            day.interactable = someoneAlive;   // the day can only be replayed while someone made it
            MakeButton("RESTART GAME", new Vector2(0f, 0f), () => GameLaunch.RestartWholeGame());
        }
        else
        {
            var w = new GameObject("Waiting", typeof(RectTransform)); w.transform.SetParent(buttons.transform, false);
            ((RectTransform)w.transform).anchoredPosition = new Vector2(-130f, 0f); ((RectTransform)w.transform).sizeDelta = new Vector2(240f, 60f);
            var t = w.AddComponent<TextMeshProUGUI>(); t.text = "Waiting for the host..."; t.fontSize = 22; t.alignment = TextAlignmentOptions.Center; t.color = new Color(0.75f, 0.75f, 0.75f);
        }
        MakeButton("LEAVE GAME", new Vector2(host ? 260f : 130f, 0f), () => GameLaunch.ReturnToMenu());
    }

    private UnityEngine.UI.Button MakeButton(string label, Vector2 pos, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        go.transform.SetParent(buttons.transform, false);
        var r = (RectTransform)go.transform; r.anchoredPosition = pos; r.sizeDelta = new Vector2(230f, 60f);
        go.GetComponent<UnityEngine.UI.Image>().color = new Color(0.16f, 0.16f, 0.18f);
        var b = go.GetComponent<UnityEngine.UI.Button>(); b.onClick.AddListener(onClick);
        var c = b.colors; c.highlightedColor = new Color(1.6f, 1.6f, 1.6f); b.colors = c;
        var t = new GameObject("Label", typeof(RectTransform)); t.transform.SetParent(go.transform, false);
        var tr = (RectTransform)t.transform; tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = tr.offsetMax = Vector2.zero;
        var tmp = t.AddComponent<TextMeshProUGUI>(); tmp.text = label; tmp.fontSize = 26; tmp.alignment = TextAlignmentOptions.Center; tmp.raycastTarget = false;
        return b;
    }

    private static void SetActive(GameObject go, bool on)
    {
        if (go != null && go.activeSelf != on)
            go.SetActive(on);
    }
}
