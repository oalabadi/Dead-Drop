using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Main menu: PLAY / COSTUMES (LOCKER, SHOP) / SETTINGS / EXIT.
// PLAY -> CREATE (pick one of 3 save slots) or JOIN (type a code).
// Creating or joining opens the invite page: the join code, and everyone standing next to the van.
// The host presses START to take the group into the game.
// Opening a page slides the main column a bit to the left and dims it; the arrow (or Esc) goes back.
public class MainMenu : MonoBehaviour
{
    private enum Page { Main, Play, Slots, Lobby, Costumes, CostumeShop, Locker, Settings }

    [Header("Main column")]
    [SerializeField] private RectTransform mainColumn;
    [SerializeField] private CanvasGroup mainGroup;
    [SerializeField] private Button playButton;
    [SerializeField] private Button customizeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button exitButton;

    [Header("Play")]
    [SerializeField] private CanvasGroup playPage;
    [Tooltip("CREATE: opens the save slots.")]
    [SerializeField] private Button hostButton;
    [SerializeField] private Button joinButton;
    [SerializeField] private TMP_InputField addressField;
    [Tooltip("NAME box next to JOIN: what the others see above your head.")]
    [SerializeField] private TMP_InputField nameField;
    [Tooltip("Small line under JOIN for 'Couldn't connect' etc.")]
    [SerializeField] private TMP_Text statusText;

    [Header("Save slots")]
    [SerializeField] private CanvasGroup slotsPage;
    [SerializeField] private SaveSlotRow[] slotRows;
    [SerializeField] private TMP_Text slotsStatus;
    [SerializeField] private CanvasGroup confirmPanel;
    [SerializeField] private TMP_Text confirmText;
    [SerializeField] private Button confirmDelete;
    [SerializeField] private Button confirmCancel;

    [Header("Invite page")]
    [SerializeField] private CanvasGroup lobbyPage;
    [SerializeField] private TMP_Text lobbyCode;
    [SerializeField] private Button lobbyCopy;
    [SerializeField] private TMP_Text lobbyCopyLabel;
    [SerializeField] private TMP_Text lobbyPlayers;
    [SerializeField] private Button lobbyStart;
    [SerializeField] private TMP_Text lobbyWaiting;
    [Tooltip("Change your name while waiting; everyone sees it as you type.")]
    [SerializeField] private TMP_InputField lobbyNameField;

    [Header("Costumes")]
    [SerializeField] private CanvasGroup customizePage;
    [SerializeField] private Button costumeShopButton;
    [SerializeField] private CanvasGroup costumeShopPage;
    [SerializeField] private Button lockerButton;
    [SerializeField] private CanvasGroup lockerPage;
    [Tooltip("DEAD DROP at the top; hidden on the locker and shop (they use the whole screen).")]
    [SerializeField] private TMP_Text gameTitle;

    [Header("Other pages")]
    [SerializeField] private CanvasGroup settingsPage;
    [SerializeField] private SettingsMenu settings;
    [Tooltip("Arrow buttons that go back one page.")]
    [SerializeField] private Button[] backButtons;

    [Header("Motion")]
    [SerializeField] private float slideLeft = 160f;
    [SerializeField, Range(0f, 1f)] private float dimmed = 0.3f;
    [SerializeField] private float speed = 10f;

    private Page page = Page.Main;
    private static bool launchArgsUsed;
    private Vector2 home;
    private int deleteSlot = -1;
    private float copiedUntil;

    private void Awake()
    {
        home = mainColumn.anchoredPosition;
        playButton.onClick.AddListener(() => Open(Page.Play));
        customizeButton.onClick.AddListener(() => Open(Page.Costumes));
        settingsButton.onClick.AddListener(() => Open(Page.Settings));
        exitButton.onClick.AddListener(Exit);
        hostButton.onClick.AddListener(() => Open(Page.Slots));
        joinButton.onClick.AddListener(() => { SaveName(); GameLaunch.Join(addressField != null ? addressField.text : ""); });
        hostButton.onClick.AddListener(SaveName);
        if (nameField != null)
        {
            nameField.characterLimit = PlayerName.MaxLength;
            nameField.text = PlayerName.Get();
            nameField.onEndEdit.AddListener(_ => SaveName());
        }
        if (lobbyNameField != null)
        {
            lobbyNameField.characterLimit = PlayerName.MaxLength;
            lobbyNameField.text = PlayerName.Get();
            // Every key press: saved here and sent to the others, so their view updates live.
            lobbyNameField.onValueChanged.AddListener(text =>
            {
                PlayerName.Set(text);
                if (nameField != null && nameField.text != text) nameField.SetTextWithoutNotify(text);
                if (LobbyState.Instance != null) LobbyState.Instance.SetMyName(text);
            });
        }
        if (costumeShopButton != null) costumeShopButton.onClick.AddListener(() => Open(Page.CostumeShop));
        if (lockerButton != null) lockerButton.onClick.AddListener(() => Open(Page.Locker));
        foreach (var b in backButtons)
            if (b != null) b.onClick.AddListener(Back);
        if (settings != null)
            settings.Closed += () => { if (page == Page.Settings) Open(Page.Main); };

        foreach (var row in slotRows)
        {
            if (row == null) continue;
            row.Picked += GameLaunch.Create;
            row.DeleteAsked += AskDelete;
        }
        if (confirmDelete != null) confirmDelete.onClick.AddListener(DoDelete);
        if (confirmCancel != null) confirmCancel.onClick.AddListener(() => ShowConfirm(false));
        if (lobbyStart != null) lobbyStart.onClick.AddListener(GameLaunch.StartGame);
        if (lobbyCopy != null) lobbyCopy.onClick.AddListener(() =>
        {
            if (string.IsNullOrEmpty(GameLaunch.JoinCode)) return;
            GUIUtility.systemCopyBuffer = GameLaunch.JoinCode;
            copiedUntil = Time.unscaledTime + 1.5f;
        });

        foreach (var g in Pages())
            if (g != null) { g.alpha = 0f; g.gameObject.SetActive(false); }
        ShowConfirm(false);
    }

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Launch option for testing: DeadDrop.exe -join K7Q2XP  (joins that game straight away, once).
        if (!launchArgsUsed)
        {
            launchArgsUsed = true;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-join")
                {
                    Open(Page.Play);
                    GameLaunch.Join(args[i + 1]);
                    return;
                }
            }
        }

        // Came back because joining failed / the host left: say so on the Play page.
        if (!string.IsNullOrEmpty(GameLaunch.LastError)) Open(Page.Play);
    }

    private CanvasGroup[] Pages() => new[] { playPage, slotsPage, lobbyPage, customizePage, costumeShopPage, lockerPage, settingsPage };

    private void Open(Page next)
    {
        if (next == Page.Settings && settings != null) settings.Show();
        if (next == Page.Slots)
            foreach (var row in slotRows) if (row != null) row.Refresh();
        page = next;
        var g = PageGroup(next);
        if (g != null) g.gameObject.SetActive(true);
    }

    private void Back()
    {
        switch (page)
        {
            case Page.Settings: if (settings != null) settings.Hide(); else Open(Page.Main); break;   // Closed -> Main
            case Page.Slots: Open(Page.Play); break;
            case Page.Lobby: GameLaunch.LeaveLobby(); Open(Page.Play); break;
            case Page.CostumeShop: case Page.Locker: Open(Page.Costumes); break;
            default: Open(Page.Main); break;
        }
    }

    // ---------------- delete confirm ----------------

    private void AskDelete(int slot, string name)
    {
        deleteSlot = slot;
        if (confirmText != null) confirmText.text = "Are you sure you want to delete \"" + name + "\"?";
        ShowConfirm(true);
    }

    private void DoDelete()
    {
        if (deleteSlot >= 0) SaveSystem.Delete(deleteSlot);
        deleteSlot = -1;
        ShowConfirm(false);
        foreach (var row in slotRows) if (row != null) row.Refresh();
    }

    private void ShowConfirm(bool on)
    {
        if (confirmPanel == null) return;
        confirmPanel.gameObject.SetActive(on);
        confirmPanel.alpha = on ? 1f : 0f;
        confirmPanel.interactable = on;
        confirmPanel.blocksRaycasts = on;
    }

    // ---------------- per frame ----------------

    private void Update()
    {
        bool confirmOpen = confirmPanel != null && confirmPanel.gameObject.activeSelf;
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !RebindButton.IsRebinding
            && !ChatBox.Typing && ChatBox.ClosedFrame < Time.frameCount - 1)
        {
            if (confirmOpen) ShowConfirm(false);
            else if (page != Page.Main) Back();
        }

        UpdateSession();

        float k = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
        bool onMain = page == Page.Main;
        mainColumn.anchoredPosition = Vector2.Lerp(mainColumn.anchoredPosition, home + Vector2.left * (onMain ? 0f : slideLeft), k);
        // On the invite page the main column hides completely (the players stand there).
        bool fullPage = page == Page.Lobby || page == Page.Locker || page == Page.CostumeShop;
        mainGroup.alpha = Mathf.Lerp(mainGroup.alpha, onMain ? 1f : fullPage ? 0f : dimmed, k);
        if (gameTitle != null) gameTitle.alpha = Mathf.Lerp(gameTitle.alpha, page == Page.Locker || page == Page.CostumeShop ? 0f : 1f, k);
        mainGroup.interactable = onMain;
        mainGroup.blocksRaycasts = onMain;

        Animate(playPage, page == Page.Play, k);
        Animate(slotsPage, page == Page.Slots, k);
        Animate(lobbyPage, page == Page.Lobby, k);
        Animate(customizePage, page == Page.Costumes, k);
        Animate(costumeShopPage, page == Page.CostumeShop, k);
        Animate(lockerPage, page == Page.Locker, k);
        Animate(settingsPage, page == Page.Settings, k);
    }

    private void UpdateSession()
    {
        var nm = NetworkManager.Singleton;
        bool inLobby = nm != null && nm.IsListening && (nm.IsServer || nm.IsConnectedClient);

        // Created / joined: go to the invite page. Lost it: back to PLAY with the reason.
        if (inLobby && page != Page.Lobby) Open(Page.Lobby);
        if (!inLobby && page == Page.Lobby && !GameLaunch.Busy && (nm == null || !nm.IsListening)) Open(Page.Play);

        string busy = GameLaunch.Busy ? (page == Page.Slots ? "Creating game..." : "Joining...") : null;
        string error = GameLaunch.LastError;
        if (statusText != null && page == Page.Play) statusText.text = busy ?? error ?? (nm != null && nm.IsListening && !inLobby ? "Joining..." : "");
        if (slotsStatus != null && page == Page.Slots) slotsStatus.text = busy ?? error ?? "";
        if (!string.IsNullOrEmpty(error) && (page == Page.Play || page == Page.Slots) && !GameLaunch.Busy)
        {
            // keep the message visible a few seconds, then clear it
            if (errorShownAt < 0f) errorShownAt = Time.unscaledTime;
            else if (Time.unscaledTime - errorShownAt > 5f) { GameLaunch.LastError = null; errorShownAt = -1f; }
        }
        else errorShownAt = -1f;

        if (page != Page.Lobby || nm == null) return;
        bool host = nm.IsServer;
        string code = GameLaunch.JoinCode;
        if (lobbyCode != null) lobbyCode.text = string.IsNullOrEmpty(code) ? (host ? "LAN GAME (no code)" : "") : "CODE   " + code;
        if (lobbyCopy != null) lobbyCopy.gameObject.SetActive(!string.IsNullOrEmpty(code));
        if (lobbyCopyLabel != null) lobbyCopyLabel.text = Time.unscaledTime < copiedUntil ? "COPIED" : "COPY CODE";
        int count = LobbyState.Instance != null && LobbyState.Instance.IsSpawned ? LobbyState.Instance.Members.Count : (host ? 1 : 0);
        if (lobbyPlayers != null) lobbyPlayers.text = "PLAYERS   " + count + " / " + GameLaunch.MaxPlayers;
        if (lobbyStart != null) lobbyStart.gameObject.SetActive(host);
        if (lobbyWaiting != null) lobbyWaiting.gameObject.SetActive(!host);
        if (lobbyNameField != null && !lobbyNameField.isFocused && lobbyNameField.text != PlayerName.Get()) lobbyNameField.SetTextWithoutNotify(PlayerName.Get());
    }

    private float errorShownAt = -1f;

    private void SaveName()
    {
        if (nameField != null) PlayerName.Set(nameField.text);   // empty = back to "Player N"
    }

    private static void Animate(CanvasGroup g, bool shown, float k)
    {
        if (g == null || !g.gameObject.activeSelf) return;
        g.alpha = Mathf.Lerp(g.alpha, shown ? 1f : 0f, k);
        g.interactable = shown;
        g.blocksRaycasts = shown;
        if (!shown && g.alpha < 0.02f)
        {
            g.alpha = 0f;
            g.gameObject.SetActive(false);
        }
    }

    private CanvasGroup PageGroup(Page p)
    {
        switch (p)
        {
            case Page.Play: return playPage;
            case Page.Slots: return slotsPage;
            case Page.Lobby: return lobbyPage;
            case Page.Costumes: return customizePage;
            case Page.CostumeShop: return costumeShopPage;
            case Page.Locker: return lockerPage;
            case Page.Settings: return settingsPage;
            default: return null;
        }
    }

    private static void Exit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
