using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Settings screen (pause menu and main menu) with three tabs:
//   GENERAL   sensitivity, field of view, volume, FPS / ping counters
//   GRAPHICS  preset (Low / Medium / High / Ultra / Custom) and every single option
//   KEYBINDS  click a key to change it (PLAYER and VAN sections)
// The scene has the General and Keybinds rows; the tabs and the Graphics rows are built here
// from those rows, so both menus get them.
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

    private enum Tab { General, Graphics, Keybinds }
    private Tab tab = Tab.General;
    private readonly Dictionary<Tab, List<GameObject>> rows = new Dictionary<Tab, List<GameObject>>();
    private readonly Dictionary<Tab, Button> tabButtons = new Dictionary<Tab, Button>();
    private ScrollRect scroll;
    private readonly List<Action> refreshers = new List<Action>();

    private static readonly Color TabOn = new Color(0.32f, 0.32f, 0.36f);
    private static readonly Color TabOff = new Color(0.14f, 0.14f, 0.16f);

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
        GraphicsOptions.Changed += RefreshGraphics;
        try { BuildTabs(); } catch (Exception e) { Debug.LogWarning("Settings tabs: " + e.Message); }
        settingsPanel.SetActive(false);
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= RefreshLabels;
        GraphicsOptions.Changed -= RefreshGraphics;
    }

    public void Show()
    {
        sensitivity.SetValueWithoutNotify(GameSettings.Sensitivity);
        fov.SetValueWithoutNotify(GameSettings.Fov);
        volume.SetValueWithoutNotify(GameSettings.Volume);
        fullscreen.SetIsOnWithoutNotify(GameSettings.Fullscreen);
        RefreshLabels();
        RefreshGraphics();

        if (pauseColumn != null) pauseColumn.SetActive(false);
        settingsPanel.SetActive(true);
        ShowTab(tab);
    }

    public void Hide()
    {
        settingsPanel.SetActive(false);
        if (pauseColumn != null) pauseColumn.SetActive(true);
        PlayerPrefs.Save();
        Closed?.Invoke();
    }

    // Fired when the settings close (Back / Esc). The main menu uses it to slide back.
    public event Action Closed;

    private void RefreshLabels()
    {
        sensitivityValue.text = GameSettings.Sensitivity.ToString("0.00");
        fovValue.text = Mathf.RoundToInt(GameSettings.Fov).ToString();
        volumeValue.text = Mathf.RoundToInt(GameSettings.Volume * 100f) + "%";
    }

    private void RefreshGraphics()
    {
        foreach (var r in refreshers) r();
    }

    private void ResetKeybinds()
    {
        GameSettings.ResetBindings(inputActions);
        foreach (var row in settingsPanel.GetComponentsInChildren<RebindButton>(true))
            row.Refresh();
    }

    // ---------------- tabs ----------------

    private void BuildTabs()
    {
        var content = settingsPanel.transform.Find("View/Content");
        scroll = settingsPanel.GetComponentInChildren<ScrollRect>(true);
        if (content == null) return;
        foreach (Tab t in Enum.GetValues(typeof(Tab))) rows[t] = new List<GameObject>();

        Transform sliderRow = null, toggleRow = null, keyRow = null, generalHeader = null, keysHeader = null;
        foreach (Transform row in content)
        {
            string n = row.name;
            if (n == "Section GAME") { generalHeader = row; rows[Tab.General].Add(row.gameObject); }
            else if (n == "Section KEYBINDS") { keysHeader = row; rows[Tab.Keybinds].Add(row.gameObject); }
            else if (n.StartsWith("Bind ")) { keyRow = keyRow ?? row; rows[Tab.Keybinds].Add(row.gameObject); }
            else if (n == "Fullscreen") { toggleRow = row; rows[Tab.Graphics].Add(row.gameObject); }
            else { if (row.GetComponentInChildren<Slider>(true) != null) sliderRow = sliderRow ?? row; rows[Tab.General].Add(row.gameObject); }
        }
        if (generalHeader != null) SetText(generalHeader, "GENERAL");

        // Graphics rows go right after the General ones; Fullscreen is moved in with them.
        int at = generalHeader != null ? generalHeader.GetSiblingIndex() + rows[Tab.General].Count : 0;
        // HUD counters at the top right.
        AddToggle(content, toggleRow, ref at, "Show FPS", () => GameSettings.ShowFps, GameSettings.SetShowFps, Tab.General);
        AddToggle(content, toggleRow, ref at, "Show PING", () => GameSettings.ShowPing, GameSettings.SetShowPing, Tab.General);

        var header = Clone(generalHeader, content, "Section GRAPHICS", at++);
        SetText(header, "GRAPHICS");
        rows[Tab.Graphics].Insert(0, header.gameObject);

        AddChoice(content, keyRow, ref at, "Preset", GraphicsOptions.PresetNames,
            () => (int)GraphicsOptions.CurrentPreset,
            i => GraphicsOptions.SetPreset((GraphicsOptions.Preset)(i == (int)GraphicsOptions.Preset.Custom ? 0 : i)));
        if (toggleRow != null) toggleRow.SetSiblingIndex(at++);
        AddToggle(content, toggleRow, ref at, "VSync", () => GraphicsOptions.VSync, GraphicsOptions.SetVSync);
        AddChoice(content, keyRow, ref at, "Frame limit", GraphicsOptions.FrameLimitNames, () => GraphicsOptions.FrameLimit, GraphicsOptions.SetFrameLimit);
        AddSlider(content, sliderRow, ref at, "Render scale", 0.5f, 1f, () => GraphicsOptions.RenderScale, GraphicsOptions.SetRenderScale, v => Mathf.RoundToInt(v * 100f) + "%");
        AddChoice(content, keyRow, ref at, "Shadows", GraphicsOptions.ShadowNames, () => GraphicsOptions.Shadows, GraphicsOptions.SetShadows);
        AddChoice(content, keyRow, ref at, "Anti-aliasing", GraphicsOptions.AntiAliasNames, () => GraphicsOptions.AntiAlias, GraphicsOptions.SetAntiAlias);
        AddChoice(content, keyRow, ref at, "Textures", GraphicsOptions.TextureNames, () => GraphicsOptions.Textures, GraphicsOptions.SetTextures);
        AddSlider(content, sliderRow, ref at, "Draw distance", GraphicsOptions.MinDrawDistance, GraphicsOptions.MaxDrawDistance, () => GraphicsOptions.DrawDistance, GraphicsOptions.SetDrawDistance, v => Mathf.RoundToInt(v) + " m");
        AddToggle(content, toggleRow, ref at, "Bloom", () => GraphicsOptions.Bloom, GraphicsOptions.SetBloom);
        AddToggle(content, toggleRow, ref at, "Motion blur", () => GraphicsOptions.MotionBlur, GraphicsOptions.SetMotionBlur);

        // Keybinds: every key the game uses, in a PLAYER and a VAN section. Built from the
        // scene's first key row; the scene's own rows are replaced.
        if (keyRow != null && keysHeader != null) BuildKeybinds(content, keysHeader, keyRow);

        BuildTabBar();
    }

    private static readonly string[,] PlayerKeys =
    {
        { "Move forward", "Player/Move", "up" }, { "Move back", "Player/Move", "down" },
        { "Move left", "Player/Move", "left" }, { "Move right", "Player/Move", "right" },
        { "Jump", "Player/Jump", "" }, { "Sprint", "Player/Sprint", "" }, { "Crouch", "Player/Crouch", "" },
        { "Interact", "Player/Interact", "" }, { "Use / shoot / swing", "Player/Attack", "" },
        { "Zoom / read map", "Player/Aim", "" }, { "Drop item", "Player/Drop", "" },
        { "Rotate item", "Player/RotateItem", "" }, { "Reload", "Player/Reload", "" },
        { "Flashlight", "Player/Flashlight", "" },
        { "Slot 1", "Player/Slot1", "" }, { "Slot 2", "Player/Slot2", "" }, { "Slot 3", "Player/Slot3", "" },
    };

    private static readonly string[,] VanKeys =
    {
        { "Gas", "Vehicle/Throttle", "" }, { "Brake", "Vehicle/Brake", "" },
        { "Steer left", "Vehicle/Steer", "Negative" }, { "Steer right", "Vehicle/Steer", "Positive" },
        { "Clutch", "Vehicle/Clutch", "" }, { "Handbrake", "Vehicle/Handbrake", "" },
        { "Start engine", "Vehicle/StartEngine", "" },
        { "Gear 1", "Vehicle/Gear1", "" }, { "Gear 2", "Vehicle/Gear2", "" }, { "Gear 3", "Vehicle/Gear3", "" },
        { "Gear 4", "Vehicle/Gear4", "" }, { "Gear 5", "Vehicle/Gear5", "" },
        { "Reverse", "Vehicle/GearReverse", "" }, { "Neutral", "Vehicle/GearNeutral", "" },
        { "Headlights", "Vehicle/Headlights", "" }, { "Car unstuck", "Vehicle/Unstuck", "" },
    };

    private void BuildKeybinds(Transform content, Transform header, Transform template)
    {
        var old = new List<GameObject>(rows[Tab.Keybinds]);
        old.Remove(header.gameObject);
        rows[Tab.Keybinds].Clear();

        SetText(header, "PLAYER");
        rows[Tab.Keybinds].Add(header.gameObject);
        int at = header.GetSiblingIndex() + 1;
        AddBinds(content, template, ref at, PlayerKeys);
        var van = Clone(header, content, "Section VAN", at++);
        SetText(van, "VAN");
        rows[Tab.Keybinds].Add(van.gameObject);
        AddBinds(content, template, ref at, VanKeys);

        foreach (var go in old) if (go != null) Destroy(go);
    }

    private void AddBinds(Transform content, Transform template, ref int at, string[,] keys)
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var pathField = typeof(RebindButton).GetField("actionPath", flags);
        var partField = typeof(RebindButton).GetField("compositePart", flags);
        for (int i = 0; i < keys.GetLength(0); i++)
        {
            if (inputActions.FindAction(keys[i, 1]) == null) continue;
            bool was = template.gameObject.activeSelf;
            template.gameObject.SetActive(false);   // RebindButton.Awake must see the new action, not the copied one
            var go = Instantiate(template.gameObject, content);
            template.gameObject.SetActive(was);
            go.name = "Key " + keys[i, 0];
            go.transform.SetSiblingIndex(at++);
            SetText(go.transform, keys[i, 0]);
            var rb = go.GetComponentInChildren<RebindButton>(true);
            if (rb != null) { pathField.SetValue(rb, keys[i, 1]); partField.SetValue(rb, keys[i, 2]); }
            go.SetActive(true);
            rows[Tab.Keybinds].Add(go);
        }
    }

    private void BuildTabBar()
    {
        var view = scroll != null ? (RectTransform)scroll.transform : null;
        if (view != null)
        {
            // Make room under the title for the tab buttons.
            view.offsetMax = new Vector2(view.offsetMax.x, view.offsetMax.y - 50f);
        }
        var bar = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        bar.transform.SetParent(settingsPanel.transform, false);
        var r = (RectTransform)bar.transform;
        r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f); r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, -62f);
        r.sizeDelta = new Vector2(0f, 40f);
        var h = bar.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 8f; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
        h.padding = new RectOffset(0, 12, 0, 0);
        foreach (Tab t in Enum.GetValues(typeof(Tab)))
        {
            var b = Instantiate(back.gameObject, bar.transform).GetComponent<Button>();
            b.name = "Tab " + t;
            b.onClick = new Button.ButtonClickedEvent();
            var tt = t;
            b.onClick.AddListener(() => ShowTab(tt));
            var label = b.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = t.ToString().ToUpperInvariant();
            tabButtons[t] = b;
        }
    }

    private void ShowTab(Tab t)
    {
        tab = t;
        foreach (var kv in rows)
            foreach (var go in kv.Value)
                if (go != null) go.SetActive(kv.Key == t);
        foreach (var kv in tabButtons)
        {
            var img = kv.Value.GetComponent<Image>();
            if (img != null) img.color = kv.Key == t ? TabOn : TabOff;
        }
        resetKeybinds.gameObject.SetActive(t == Tab.Keybinds);
        if (scroll != null) scroll.verticalNormalizedPosition = 1f;
    }

    // ---------------- row builders (cloned from the scene's own rows) ----------------

    private static Transform Clone(Transform template, Transform parent, string name, int index)
    {
        bool was = template.gameObject.activeSelf;
        template.gameObject.SetActive(false);   // so copied components don't wake up before we change them
        var go = Instantiate(template.gameObject, parent);
        template.gameObject.SetActive(was);
        go.name = name;
        go.transform.SetSiblingIndex(index);
        go.SetActive(true);
        return go.transform;
    }

    private static void SetText(Transform row, string text)
    {
        var label = row.Find("Label");
        var t = label != null ? label.GetComponent<TMP_Text>() : row.GetComponent<TMP_Text>();
        if (t != null) t.text = text;
    }

    private void AddToggle(Transform content, Transform template, ref int at, string label, Func<bool> get, Action<bool> set, Tab where = Tab.Graphics)
    {
        if (template == null) return;
        var row = Clone(template, content, label, at++);
        SetText(row, label);
        var toggle = row.GetComponentInChildren<Toggle>(true);
        toggle.onValueChanged = new Toggle.ToggleEvent();
        toggle.SetIsOnWithoutNotify(get());
        toggle.onValueChanged.AddListener(v => set(v));
        refreshers.Add(() => toggle.SetIsOnWithoutNotify(get()));
        rows[where].Add(row.gameObject);
    }

    private void AddSlider(Transform content, Transform template, ref int at, string label, float min, float max, Func<float> get, Action<float> set, Func<float, string> format)
    {
        if (template == null) return;
        var row = Clone(template, content, label, at++);
        SetText(row, label);
        var slider = row.GetComponentInChildren<Slider>(true);
        var value = row.Find("Value") != null ? row.Find("Value").GetComponent<TMP_Text>() : null;
        slider.onValueChanged = new Slider.SliderEvent();
        slider.wholeNumbers = false;
        slider.minValue = min; slider.maxValue = max;
        slider.SetValueWithoutNotify(get());
        if (value != null) value.text = format(get());
        // Applied when the slider is let go, not on every pixel of a drag.
        slider.onValueChanged.AddListener(v => { if (value != null) value.text = format(v); });
        var trigger = slider.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        var up = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerUp };
        up.callback.AddListener(_ => set(slider.value));
        trigger.triggers.Add(up);
        refreshers.Add(() => { slider.SetValueWithoutNotify(get()); if (value != null) value.text = format(get()); });
        rows[Tab.Graphics].Add(row.gameObject);
    }

    // A button showing the current choice; clicking it moves to the next one.
    private void AddChoice(Transform content, Transform template, ref int at, string label, string[] names, Func<int> get, Action<int> set)
    {
        if (template == null) return;
        bool was = template.gameObject.activeSelf;
        template.gameObject.SetActive(false);
        var go = Instantiate(template.gameObject, content);
        template.gameObject.SetActive(was);
        foreach (var rb in go.GetComponentsInChildren<RebindButton>(true)) DestroyImmediate(rb);
        go.name = label;
        go.transform.SetSiblingIndex(at++);
        go.SetActive(true);
        SetText(go.transform, label);
        var button = go.GetComponentInChildren<Button>(true);
        var text = button.GetComponentInChildren<TMP_Text>(true);
        var br = (RectTransform)button.transform;
        br.sizeDelta = new Vector2(Mathf.Max(br.sizeDelta.x, 230f), br.sizeDelta.y);
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(() => set((get() + 1) % names.Length));
        Action refresh = () => { if (text != null) text.text = "< " + names[Mathf.Clamp(get(), 0, names.Length - 1)] + " >"; };
        refresh();
        refreshers.Add(refresh);
        rows[Tab.Graphics].Add(go);
    }
}
