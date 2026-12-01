using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Esc menu. Freezes the game only when you're playing alone;
// with other players connected the game keeps running behind the menu.
public class PauseMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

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
