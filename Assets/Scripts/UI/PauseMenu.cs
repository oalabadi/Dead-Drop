using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Esc menu. Freezes the game only when you're playing alone;
// with other players connected the game keeps running behind the menu.
public class PauseMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    // Any menu that takes the mouse (pause menu, revive machine): gameplay input stops.
    public static bool Blocked => IsOpen || ReviveMenu.IsOpen || ChatBox.Typing;

    [SerializeField] private GameObject panel;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button leaveButton;
    [SerializeField] private Button quitButton;
    [SerializeField] private SettingsMenu settings;

    private bool pausedTime;

    private void Awake()
    {
        resumeButton.onClick.AddListener(Close);
        settingsButton.onClick.AddListener(settings.Show);
        leaveButton.onClick.AddListener(Leave);
        quitButton.onClick.AddListener(Quit);
        restartDay = CloneButton("RESTART DAY", () => Confirm(restartDay, "RESTART DAY", GameLaunch.RestartDay));
        restartGame = CloneButton("RESTART GAME", () => Confirm(restartGame, "RESTART GAME", GameLaunch.RestartWholeGame));
        panel.SetActive(false);
    }

    private void OnDisable()
    {
        if (IsOpen)
            Close();
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame)
            return;

        // Esc while picking a new key only cancels that rebind.
        if (RebindButton.IsRebinding || RebindButton.LastRebindFrame >= Time.frameCount - 1)
            return;
        // Esc closes the chat box instead.
        if (ChatBox.Typing || ChatBox.ClosedFrame >= Time.frameCount - 1)
            return;
        // Esc closes the revive machine menu instead.
        if (ReviveMenu.IsOpen || ReviveMenu.ClosedFrame >= Time.frameCount - 1)
            return;

        if (!IsOpen) Open();
        else if (settings.IsShown) settings.Hide();
        else Close();
    }

    public void Open()
    {
        IsOpen = true;
        panel.SetActive(true);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        pausedTime = IsSolo();
        if (pausedTime)
            Time.timeScale = 0f;
    }

    public void Close()
    {
        if (settings.IsShown)
            settings.Hide();

        IsOpen = false;
        panel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (pausedTime)
            Time.timeScale = 1f;
        pausedTime = false;
    }

    // ---- RESTART DAY / RESTART GAME (host only) ----
    // Restart day goes back to this morning at the factory (only while someone is still alive);
    // restart game wipes the slot back to day 1. Each needs a second click to confirm.
    private Button restartDay, restartGame;
    private Button confirming;
    private float confirmUntil;

    private Button CloneButton(string label, UnityEngine.Events.UnityAction onClick)
    {
        var go = Instantiate(leaveButton.gameObject, leaveButton.transform.parent);
        go.name = label;
        go.transform.SetSiblingIndex(leaveButton.transform.GetSiblingIndex());
        var b = go.GetComponent<Button>();
        b.onClick.RemoveAllListeners();
        b.onClick.AddListener(onClick);
        SetLabel(b, label);
        return b;
    }

    private static void SetLabel(Button b, string text)
    {
        var t = b.GetComponentInChildren<TMPro.TMP_Text>(true);
        if (t != null) t.text = text;
    }

    private void Confirm(Button b, string label, System.Action action)
    {
        if (confirming == b && Time.unscaledTime < confirmUntil)
        {
            confirming = null;
            Close();
            action();
            return;
        }
        if (confirming != null) ResetLabels();
        confirming = b;
        confirmUntil = Time.unscaledTime + 3f;
        SetLabel(b, "SURE? CLICK AGAIN");
    }

    private void ResetLabels()
    {
        if (restartDay != null) SetLabel(restartDay, "RESTART DAY");
        if (restartGame != null) SetLabel(restartGame, "RESTART GAME");
    }

    private void LateUpdate()
    {
        if (!IsOpen || restartDay == null) return;
        var nm = NetworkManager.Singleton;
        bool host = nm != null && nm.IsListening && nm.IsServer && GameLaunch.CurrentSlot >= 0;
        bool someoneAlive = false;
        foreach (var p in PlayerHealth.All) if (p != null && p.IsSpawned && !p.IsDead) someoneAlive = true;
        restartDay.gameObject.SetActive(host);
        restartGame.gameObject.SetActive(host);
        restartDay.interactable = someoneAlive && !MapTravel.Traveling;
        restartGame.interactable = !MapTravel.Traveling;
        if (confirming != null && Time.unscaledTime >= confirmUntil) { confirming = null; ResetLabels(); }
    }

    private void Leave()
    {
        Close();
        // Back to the main menu (shuts the session down on the way).
        GameLaunch.ReturnToMenu();
    }

    private void Quit()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static bool IsSolo()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening)
            return true;

        // A host with nobody else connected counts as solo.
        return nm.IsServer && nm.ConnectedClientsIds.Count <= 1;
    }
}
