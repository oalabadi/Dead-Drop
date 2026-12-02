using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Compass strip at the top middle of the screen. North is the top of the printed map
// (world -Z), east is world -X, so the HUD and the map always agree.
public class CompassUI : MonoBehaviour
{
    private const float Width = 460f, Height = 40f, PixelsPerDegree = 3.2f;
    private static readonly Vector3 North = new Vector3(0f, 0f, -1f);
    private static readonly Vector3 East = new Vector3(-1f, 0f, 0f);

    private RectTransform[] marks;
    private float[] angles;
    private TMP_Text[] texts;

    public static void Create(Transform player)
    {
        Canvas hud = null;
        foreach (var c in player.GetComponentsInChildren<Canvas>(true))
            if (c.renderMode == RenderMode.ScreenSpaceOverlay && (hud == null || c.name == "HUD")) hud = c;
        if (hud == null) return;
        var go = new GameObject("Compass", typeof(RectTransform), typeof(RectMask2D));
        go.transform.SetParent(hud.transform, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
        r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, -16f);
        r.sizeDelta = new Vector2(Width, Height);
        go.AddComponent<CompassUI>().Build();
    }

    // Heading in degrees, 0 = north, 90 = east.
    public static float Heading(Vector3 forward) =>
        Mathf.Atan2(Vector3.Dot(forward, East), Vector3.Dot(forward, North)) * Mathf.Rad2Deg;

    private void Build()
    {
        var bg = gameObject.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.35f);
        bg.raycastTarget = false;

        int count = 24;   // every 15 degrees
        marks = new RectTransform[count];
        angles = new float[count];
        texts = new TMP_Text[count];
        string[] names = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        for (int i = 0; i < count; i++)
        {
            float a = i * 15f;
            angles[i] = a;
            var go = new GameObject("Mark " + a, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(44f, Height);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            bool cardinal = i % 6 == 0, inter = i % 3 == 0;
            t.text = inter ? names[i / 3] : "|";
            t.fontSize = cardinal ? 24f : inter ? 17f : 13f;
            t.fontStyle = cardinal ? FontStyles.Bold : FontStyles.Normal;
            t.color = i == 0 ? new Color(1f, 0.4f, 0.3f) : new Color(1f, 1f, 1f, inter ? 0.95f : 0.5f);
            marks[i] = r;
            texts[i] = t;
        }

        // Centre notch: where you're facing.
        var notch = new GameObject("Centre", typeof(RectTransform), typeof(Image));
        notch.transform.SetParent(transform, false);
        var nr = (RectTransform)notch.transform;
        nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0f);
        nr.pivot = new Vector2(0.5f, 0f);
        nr.sizeDelta = new Vector2(2f, 9f);
        var ni = notch.GetComponent<Image>();
        ni.color = new Color(1f, 0.82f, 0.35f);
        ni.raycastTarget = false;
    }

    private void LateUpdate()
    {
        var cam = Camera.main;
        if (cam == null || marks == null) return;
        float heading = Heading(cam.transform.forward);
        float half = Width * 0.5f + 30f;
        for (int i = 0; i < marks.Length; i++)
        {
            float x = Mathf.DeltaAngle(heading, angles[i]) * PixelsPerDegree;
            bool show = Mathf.Abs(x) < half;
            if (texts[i].enabled != show) texts[i].enabled = show;
            if (show) marks[i].anchoredPosition = new Vector2(x, 0f);
        }
    }
}
