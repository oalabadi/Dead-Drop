using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Two full-screen overlays built in code (no prefab needed), alive for the whole game:
//  - Day summary: shown to everyone when the van reaches the way home with the quota met.
//    Deliveries, profit, deaths and time, one under the other. Only the host gets CONTINUE.
//  - "DAY X": shown whenever a day starts at the factory (game start included).
public class DayScreens : MonoBehaviour
{
    public static bool SummaryVisible { get; private set; }

    private Canvas canvas;
    private GameObject summaryRoot;
    private TMP_Text summaryTitle, deliveriesText, profitText, deathsText, timeText, waitingText;
    private Button readyButton;
    private CanvasGroup bannerGroup;
    private CanvasGroup fadeGroup;
    private const float FadeTime = 1.2f;
    private TMP_Text bannerText;
    private Coroutine bannerRoutine;

    private static readonly Color Green = new Color(0.35f, 0.9f, 0.4f);
    private static readonly Color Red = new Color(1f, 0.3f, 0.25f);
    private static readonly Color Dim = new Color(0.7f, 0.7f, 0.7f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("Day Screens");
        DontDestroyOnLoad(go);
        go.AddComponent<DayScreens>();
    }

    private void Awake()
    {
        Build();
        MapTravel.DayStarted += OnDayStarted;
    }

    private void OnDestroy() => MapTravel.DayStarted -= OnDayStarted;

    // ---------------- summary ----------------

    private void Update()
    {
        // Fade to black on the way home; stay black through the summary until the loading screen takes over.
        bool dark = MapTravel.FadingHome || MapTravel.SummaryOpen || (MapTravel.Traveling && fadeGroup.alpha > 0.5f && !LoadingScreen.IsShowing);
        if (dark) fadeGroup.alpha = Mathf.MoveTowards(fadeGroup.alpha, 1f, Time.unscaledDeltaTime / FadeTime);
        else fadeGroup.alpha = LoadingScreen.IsShowing ? 0f : Mathf.MoveTowards(fadeGroup.alpha, 0f, Time.unscaledDeltaTime / 0.5f);

        bool open = MapTravel.SummaryOpen;
        if (open != summaryRoot.activeSelf)
        {
            summaryRoot.SetActive(open);
            if (open) Fill();
            else if (SummaryVisible && !PauseMenu.IsOpen)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
        SummaryVisible = open;
        if (open)
        {
            // Free the mouse so the host can press CONTINUE.
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void Fill()
    {
        var s = MapTravel.Instance.Summary;
        bool host = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsServer;
        summaryTitle.text = "DAY " + s.Day + " DONE";
        deliveriesText.text = "DELIVERIES   " + s.Deliveries;
        string money = (s.Profit >= 0 ? "+" : "") + GameState.FormatMoney(s.Profit);
        profitText.text = "PROFIT   <color=#" + ColorUtility.ToHtmlStringRGB(s.Profit >= 0 ? Green : Red) + ">" + money + "</color>";
        deathsText.text = "DEATHS   " + s.Deaths;
        timeText.text = "TIME   " + FormatTime(s.Seconds);
        readyButton.gameObject.SetActive(host);
        waitingText.gameObject.SetActive(!host);
        FillCrew(s);
        AwardCredit(s);
    }

    // ---------------- crew faces + personal credit ----------------

    private RectTransform crewRow;
    private readonly System.Collections.Generic.List<RenderTexture> crewPhotos = new System.Collections.Generic.List<RenderTexture>();
    private static int lastCreditedDay = -1;

    // Credit is shown in whole dollars.
    public static string Cents(int cents) => "$" + Mathf.RoundToInt(cents / 100f).ToString("N0");
    public static readonly Color CreditOrange = new Color(1f, 0.6f, 0.15f);

    private void FillCrew(DaySummary s)
    {
        foreach (Transform c in crewRow) Destroy(c.gameObject);
        foreach (var rt in crewPhotos) if (rt != null) rt.Release();
        crewPhotos.Clear();

        var crew = PlayerHealth.All.FindAll(p => p != null && p.IsSpawned);
        crew.Sort((a, b) => a.OwnerClientId.CompareTo(b.OwnerClientId));
        const float w = 210f;
        float x0 = -(crew.Count - 1) * w * 0.5f;
        for (int i = 0; i < crew.Count; i++)
        {
            var p = crew[i];
            var slot = new GameObject(p.DisplayName, typeof(RectTransform));
            slot.transform.SetParent(crewRow, false);
            ((RectTransform)slot.transform).anchoredPosition = new Vector2(x0 + i * w, 0f);

            var frame = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(slot.transform, false);
            ((RectTransform)frame.transform).sizeDelta = new Vector2(156, 156);
            frame.GetComponent<Image>().color = new Color(0.85f, 0.85f, 0.85f);

            var photo = new GameObject("Face", typeof(RectTransform), typeof(RawImage));
            photo.transform.SetParent(slot.transform, false);
            ((RectTransform)photo.transform).sizeDelta = new Vector2(148, 148);
            var rt = PlayerPortrait.Capture(p.Body);
            if (rt != null) crewPhotos.Add(rt);
            var img = photo.GetComponent<RawImage>();
            img.texture = rt;
            if (p.IsDead) img.color = new Color(0.55f, 0.55f, 0.55f);

            Text(slot.transform, "Name", p.DisplayName.ToUpper() + (p == PlayerHealth.Local ? " (YOU)" : ""), 24, new Vector2(0, -100), p.IsDead ? Dim : Color.white);
            Text(slot.transform, "Credit", "+" + Cents(s.CreditCents), 30, new Vector2(0, -136), s.CreditCents > 0 ? CreditOrange : Dim);
        }
    }

    // Each player keeps their own share in their own save file (for the shop).
    private void AwardCredit(DaySummary s)
    {
        var mine = SaveSystem.LoadCostumes();
        if (s.Day != lastCreditedDay && s.CreditCents > 0)
        {
            lastCreditedDay = s.Day;
            mine.creditCents += s.CreditCents;
            SaveSystem.SaveCostumes(mine);
        }
    }

    private static string FormatTime(float seconds)
    {
        int t = Mathf.Max(0, Mathf.RoundToInt(seconds));
        int h = t / 3600, m = (t / 60) % 60, s = t % 60;
        return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
    }

    private void OnReady()
    {
        if (MapTravel.Instance != null) MapTravel.Instance.Ready();
    }

    // ---------------- DAY X ----------------

    private void OnDayStarted(int day)
    {
        if (bannerRoutine != null) StopCoroutine(bannerRoutine);
        bannerRoutine = StartCoroutine(Banner(day));
    }

    private IEnumerator Banner(int day)
    {
        // Wait for the loading screen to go away first.
        yield return new WaitForSecondsRealtime(0.3f);
        while (LoadingScreen.IsShowing) yield return null;
        yield return new WaitForSecondsRealtime(0.4f);

        bannerText.text = "DAY " + day;
        yield return FadeBanner(0f, 1f, 0.8f);
        yield return new WaitForSecondsRealtime(2.2f);
        yield return FadeBanner(1f, 0f, 1.2f);
        bannerRoutine = null;
    }

    private IEnumerator FadeBanner(float from, float to, float time)
    {
        for (float t = 0; t < time; t += Time.unscaledDeltaTime)
        {
            bannerGroup.alpha = Mathf.Lerp(from, to, t / time);
            yield return null;
        }
        bannerGroup.alpha = to;
    }

    // ---------------- building the UI ----------------

    private void Build()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        // Summary
        // Black fade on the way home (under the summary, which then appears on top of it).
        var fadeGo = Panel("Fade", transform, Color.black);
        fadeGroup = fadeGo.AddComponent<CanvasGroup>();
        fadeGroup.alpha = 0f;
        fadeGroup.blocksRaycasts = false;
        fadeGroup.interactable = false;

        summaryRoot = Panel("Day Summary", transform, new Color(0.04f, 0.04f, 0.05f, 0.94f));
        summaryTitle = Text(summaryRoot.transform, "Title", "DAY 1 DONE", 64, new Vector2(0, 390), Color.white);
        deliveriesText = Text(summaryRoot.transform, "Deliveries", "", 40, new Vector2(0, 270), Color.white);
        profitText = Text(summaryRoot.transform, "Profit", "", 40, new Vector2(0, 205), Color.white);
        deathsText = Text(summaryRoot.transform, "Deaths", "", 40, new Vector2(0, 140), Color.white);
        timeText = Text(summaryRoot.transform, "Time", "", 40, new Vector2(0, 75), Color.white);

        var row = new GameObject("Crew", typeof(RectTransform));
        row.transform.SetParent(summaryRoot.transform, false);
        crewRow = (RectTransform)row.transform;
        crewRow.anchoredPosition = new Vector2(0, -80);

        var buttonGo = new GameObject("Continue", typeof(RectTransform), typeof(Image), typeof(Button));
        buttonGo.transform.SetParent(summaryRoot.transform, false);
        var br = (RectTransform)buttonGo.transform;
        br.sizeDelta = new Vector2(280, 80);
        br.anchoredPosition = new Vector2(0, -400);
        var img = buttonGo.GetComponent<Image>();
        img.color = new Color(0.16f, 0.16f, 0.18f);
        readyButton = buttonGo.GetComponent<Button>();
        var colors = readyButton.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        readyButton.colors = colors;
        readyButton.onClick.AddListener(OnReady);
        Text(buttonGo.transform, "Label", "CONTINUE", 40, Vector2.zero, Color.white);
        waitingText = Text(summaryRoot.transform, "Waiting", "Waiting for the host...", 32, new Vector2(0, -400), Dim);
        summaryRoot.SetActive(false);

        // Banner
        var banner = new GameObject("Day Banner", typeof(RectTransform), typeof(CanvasGroup));
        banner.transform.SetParent(transform, false);
        Stretch((RectTransform)banner.transform);
        bannerGroup = banner.GetComponent<CanvasGroup>();
        bannerGroup.alpha = 0f;
        bannerGroup.blocksRaycasts = false;
        bannerGroup.interactable = false;
        bannerText = Text(banner.transform, "Text", "DAY 1", 120, new Vector2(0, 120), Color.white);
        bannerText.fontStyle = FontStyles.Bold;
        bannerText.characterSpacing = 12;
    }

    private static GameObject Panel(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Stretch((RectTransform)go.transform);
        go.GetComponent<Image>().color = color;
        return go;
    }

    private static TMP_Text Text(Transform parent, string name, string text, float size, Vector2 pos, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        var r = (RectTransform)go.transform;
        r.sizeDelta = new Vector2(1200, size * 1.6f);
        r.anchoredPosition = pos;
        return t;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }
}
