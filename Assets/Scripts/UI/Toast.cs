using TMPro;
using UnityEngine;

// A big short message in the upper middle of the screen ("Delivered! +$32"). Fades out by itself.
public class Toast : MonoBehaviour
{
    private static Toast instance;
    private TMP_Text label;
    private float shownAt = -100f;
    private const float Hold = 2.2f, Fade = 0.6f;

    public static void Show(string text, Color color)
    {
        if (instance == null)
        {
            var go = new GameObject("Toast", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            instance = go.AddComponent<Toast>();
            var t = new GameObject("Text", typeof(RectTransform));
            t.transform.SetParent(go.transform, false);
            var r = (RectTransform)t.transform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.72f);
            r.sizeDelta = new Vector2(1200f, 90f);
            var label = t.AddComponent<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = 54f;
            label.fontStyle = FontStyles.Bold;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.outlineWidth = 0.18f;
            label.outlineColor = new Color32(0, 0, 0, 200);
            instance.label = label;
        }
        instance.label.text = text;
        instance.label.color = color;
        instance.shownAt = Time.unscaledTime;
    }

    private void Update()
    {
        float age = Time.unscaledTime - shownAt;
        float a = age < Hold ? 1f : 1f - (age - Hold) / Fade;
        var c = label.color;
        c.a = Mathf.Clamp01(a);
        label.color = c;
    }
}
