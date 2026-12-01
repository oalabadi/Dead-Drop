using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Settings screen inside the pause menu: game options + keybinds.
public class SettingsMenu : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private GameObject pauseColumn;

    [Header("Game")]
    [SerializeField] private Slider sensitivity;
    [SerializeField] private TMP_Text sensitivityValue;
    [SerializeField] private Slider fov;
    [SerializeField] private TMP_Text fovValue;
    [SerializeField] private Slider volume;
    [SerializeField] private TMP_Text volumeValue;
    [SerializeField] private Toggle fullscreen;

    [Header("Buttons")]
    [SerializeField] private Button resetKeybinds;
    [SerializeField] private Button back;

    public bool IsShown => settingsPanel.activeSelf;

    private void Awake()
    {
        GameSettings.LoadBindings(inputActions);

        sensitivity.minValue = GameSettings.MinSensitivity;
        sensitivity.maxValue = GameSettings.MaxSensitivity;
        fov.minValue = GameSettings.MinFov;
        fov.maxValue = GameSettings.MaxFov;
        fov.wholeNumbers = true;
        volume.minValue = 0f;
        volume.maxValue = 1f;

        sensitivity.onValueChanged.AddListener(GameSettings.SetSensitivity);
        fov.onValueChanged.AddListener(GameSettings.SetFov);
        volume.onValueChanged.AddListener(GameSettings.SetVolume);
        fullscreen.onValueChanged.AddListener(GameSettings.SetFullscreen);
        resetKeybinds.onClick.AddListener(ResetKeybinds);
        back.onClick.AddListener(Hide);

        GameSettings.Changed += RefreshLabels;
        settingsPanel.SetActive(false);
    }

    private void OnDestroy() => GameSettings.Changed -= RefreshLabels;

    public void Show()
    {
        sensitivity.SetValueWithoutNotify(GameSettings.Sensitivity);
        fov.SetValueWithoutNotify(GameSettings.Fov);
        volume.SetValueWithoutNotify(GameSettings.Volume);
        fullscreen.SetIsOnWithoutNotify(GameSettings.Fullscreen);
        RefreshLabels();

        if (pauseColumn != null) pauseColumn.SetActive(false);
        settingsPanel.SetActive(true);
    }

    public void Hide()
    {
        settingsPanel.SetActive(false);
        if (pauseColumn != null) pauseColumn.SetActive(true);
        PlayerPrefs.Save();
        Closed?.Invoke();
    }

    // Fired when the settings close (Back / Esc). The main menu uses it to slide back.
    public event System.Action Closed;

    private void RefreshLabels()
    {
        sensitivityValue.text = GameSettings.Sensitivity.ToString("0.00");
        fovValue.text = Mathf.RoundToInt(GameSettings.Fov).ToString();
        volumeValue.text = Mathf.RoundToInt(GameSettings.Volume * 100f) + "%";
    }

    private void ResetKeybinds()
    {
        GameSettings.ResetBindings(inputActions);
        foreach (var row in settingsPanel.GetComponentsInChildren<RebindButton>(true))
            row.Refresh();
    }
}
