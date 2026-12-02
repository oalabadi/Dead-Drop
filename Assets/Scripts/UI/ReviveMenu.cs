using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The revive machine's menu (local player only): a list of the dead players, click one to bring
// them back next to the machine. Esc / interact / walking away closes it.
public class ReviveMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public static int ClosedFrame { get; private set; } = -10;

    private static ReviveMenu instance;

    private ReviveStation station;
    private int openedFrame;
    private RectTransform list;
    private TMP_Text emptyText;
    private readonly List<GameObject> rows = new List<GameObject>();
    private string shown = "";

    public static void Open(ReviveStation at)
    {
        if (instance == null)
        {
            var go = new GameObject("Revive Menu");
            instance = go.AddComponent<ReviveMenu>();
            instance.Build();
        }
        instance.station = at;
        instance.openedFrame = Time.frameCount;
        instance.shown = null;
        instance.gameObject.SetActive(true);
        IsOpen = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        instance.Refresh();
    }

    public static void Close()
    {
        if (instance == null || !IsOpen) return;
        IsOpen = false;
        ClosedFrame = Time.frameCount;
        instance.gameObject.SetActive(false);
        instance.station = null;
        if (!PauseMenu.IsOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDestroy()
    {
        if (instance == this) { instance = null; IsOpen = false; }
    }

    private void Update()
    {
        var me = PlayerHealth.Local;
        bool gone = station == null || !station.Standing || me == null || me.IsDead
                    || Vector3.Distance(me.transform.position, station.transform.position) > station.UseRange + 0.5f;
        var kb = Keyboard.current;
        bool closeKey = Time.frameCount > openedFrame + 1 && kb != null && kb.escapeKey.wasPressedThisFrame;
        var interact = GameInput.Find("Player/Interact");
        if (Time.frameCount > openedFrame + 1 && interact != null && interact.WasPressedThisFrame()) closeKey = true;
        if (gone || closeKey) { Close(); return; }
        Refresh();
    }

    // Rebuilds the buttons when the list of dead players changes.
    private void Refresh()
    {
        var dead = new List<PlayerHealth>();
        foreach (var p in PlayerHealth.All)
            if (p != null && p.IsSpawned && p.IsDead) dead.Add(p);
        string key = "";
        foreach (var p in dead) key += p.OwnerClientId + ",";
        if (key == shown) return;
        shown = key;

        foreach (var r in rows) Destroy(r);
        rows.Clear();
        emptyText.gameObject.SetActive(dead.Count == 0);
        for (int i = 0; i < dead.Count; i++)
        {
            var p = dead[i];
            ulong id = p.OwnerClientId;
            string name = PlayerNameTag.Of(id);
            if (string.IsNullOrEmpty(name)) name = p.DisplayName;
            var b = MakeButton(list, name.ToUpperInvariant(), new Vector2(0, -i * 78f));
            b.onClick.AddListener(() =>
            {
                if (station != null) station.RequestRevive(id);
                Close();
            });
            rows.Add(b.gameObject);
        }
    }

    // ---------------- building the UI ----------------

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(transform, false);
        var dr = (RectTransform)dim.transform;
        dr.anchorMin = Vector2.zero; dr.anchorMax = Vector2.one; dr.offsetMin = dr.offsetMax = Vector2.zero;
        dim.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

        var box = new GameObject("Box", typeof(RectTransform), typeof(Image));
        box.transform.SetParent(transform, false);
        var br = (RectTransform)box.transform;
        br.sizeDelta = new Vector2(620, 560);
        box.GetComponent<Image>().color = new Color(0.05f, 0.07f, 0.06f, 0.96f);

        Text(box.transform, "Title", "REVIVE MACHINE", 46, new Vector2(0, 225), new Color(0.35f, 1f, 0.55f)).fontStyle = FontStyles.Bold;
        Text(box.transform, "Sub", "Who should come back?", 28, new Vector2(0, 175), new Color(0.75f, 0.8f, 0.78f));

        var listGo = new GameObject("List", typeof(RectTransform));
        listGo.transform.SetParent(box.transform, false);
        list = (RectTransform)listGo.transform;
        list.anchoredPosition = new Vector2(0, 100);

        emptyText = Text(box.transform, "Empty", "Nobody is dead right now.", 30, new Vector2(0, 20), new Color(0.7f, 0.7f, 0.7f));

        var close = MakeButton(box.transform, "CLOSE", new Vector2(0, -225));
        ((RectTransform)close.transform).sizeDelta = new Vector2(220, 60);
        close.GetComponent<Image>().color = new Color(0.22f, 0.12f, 0.12f);
        close.onClick.AddListener(Close);
    }

    private static Button MakeButton(Transform parent, string label, Vector2 pos)
    {
        var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.sizeDelta = new Vector2(440, 64);
        r.anchoredPosition = pos;
        go.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.16f);
        var b = go.GetComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.6f, 1.6f, 1.6f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        b.colors = colors;
        Text(go.transform, "Label", label, 32, Vector2.zero, Color.white);
        return b;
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
        r.sizeDelta = new Vector2(560, size * 1.6f);
        r.anchoredPosition = pos;
        return t;
    }
}
