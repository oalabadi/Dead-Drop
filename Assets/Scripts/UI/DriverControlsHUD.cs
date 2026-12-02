using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Local player, while in the driver's seat: a list of the van's controls at the bottom right
// (keys read from the input settings, so rebinding shows up), and H turns the headlights on/off.
public class DriverControlsHUD : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [Tooltip("The HUD canvas to put the panel on.")]
    [SerializeField] private RectTransform hud;

    private InputAction headlights, unstuck;
    private GameObject panel;
    private TMP_Text text;
    private float nextText;

    private void Awake()
    {
        headlights = GameInput.Find("Vehicle/Headlights");
    }

    private void OnDestroy()
    {
        if (rearCam != null) Destroy(rearCam.gameObject);
        if (rearTexture != null) rearTexture.Release();
    }

    private void Update()
    {
        var seating = PlayerSeating.Local;
        bool driving = seating != null && seating.IsSeated && seating.Seat.IsDriver && !PauseMenu.IsOpen;
        if (panel == null && driving) Build();
        if (panel != null && panel.activeSelf != driving) panel.SetActive(driving);
        ShowRearCamera(driving && seating.Seat.Van != null && seating.Seat.Van.Gear == VanController.Reverse ? seating.Seat.Van : null);
        if (!driving) return;

        if (headlights.WasPressedThisFrame()) seating.Seat.ToggleHeadlightsRpc();
        if (unstuck == null && inputActions != null) unstuck = inputActions.FindAction("Vehicle/Unstuck");
        if (unstuck != null && unstuck.WasPressedThisFrame()) seating.Seat.UnstuckRpc();
        if (Time.unscaledTime >= nextText)
        {
            nextText = Time.unscaledTime + 0.25f;
            text.text = Lines(seating.Seat.Van);
        }
    }

    // ---- rear camera: in reverse, a view from the back of the van at the top of the screen ----
    [Header("Rear camera")]
    [Tooltip("Where the camera sits on the van (van space) and how far it looks down.")]
    [SerializeField] private Vector3 rearCameraPoint = new Vector3(0f, 2.45f, -4.42f);
    [SerializeField] private float rearCameraPitch = 28f;
    private Camera rearCam;
    private RenderTexture rearTexture;
    private GameObject rearPanel;
    private VanController rearVan;

    private void ShowRearCamera(VanController van)
    {
        bool show = van != null;
        if (show && (rearCam == null || rearVan != van)) BuildRearCamera(van);
        if (rearCam != null && rearCam.enabled != show) rearCam.enabled = show;
        if (rearPanel != null && rearPanel.activeSelf != show) rearPanel.SetActive(show);
    }

    private void BuildRearCamera(VanController van)
    {
        rearVan = van;
        if (rearCam == null)
        {
            var go = new GameObject("Rear Camera");
            rearCam = go.AddComponent<Camera>();
            // Same look as the player's own view (post effects, shadows, fog), just from the back.
            var main = Camera.main;
            if (main != null) rearCam.CopyFrom(main);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.renderShadows = true;
            data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing;
            data.volumeLayerMask = main != null && main.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var md) ? md.volumeLayerMask : (LayerMask)~0;
            rearTexture = new RenderTexture(768, 432, 24) { name = "Rear Camera" };
            rearCam.targetTexture = rearTexture;
            rearCam.fieldOfView = 95f;
            rearCam.nearClipPlane = 0.05f;
            rearCam.farClipPlane = 120f;
            rearCam.depth = -5f;
        }
        rearCam.transform.SetParent(van.transform, false);
        rearCam.transform.localPosition = rearCameraPoint;
        rearCam.transform.localRotation = Quaternion.Euler(rearCameraPitch, 180f, 0f);   // looking back and down

        if (rearPanel == null)
        {
            var parent = hud != null ? hud : (RectTransform)transform;
            rearPanel = new GameObject("Rear Camera View", typeof(RectTransform), typeof(Image));
            rearPanel.transform.SetParent(parent, false);
            var r = (RectTransform)rearPanel.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
            r.anchoredPosition = new Vector2(0f, -70f);
            r.sizeDelta = new Vector2(484f, 276f);
            var frame = rearPanel.GetComponent<Image>();
            frame.color = new Color(0f, 0f, 0f, 0.7f);
            frame.raycastTarget = false;

            var view = new GameObject("View", typeof(RectTransform), typeof(RawImage));
            view.transform.SetParent(rearPanel.transform, false);
            var vr = (RectTransform)view.transform;
            vr.anchorMin = Vector2.zero; vr.anchorMax = Vector2.one;
            vr.offsetMin = new Vector2(2f, 2f); vr.offsetMax = new Vector2(-2f, -2f);
            var raw = view.GetComponent<RawImage>();
            raw.texture = rearTexture;
            raw.uvRect = new Rect(1f, 0f, -1f, 1f);   // mirrored, like a real backup camera
            raw.raycastTarget = false;

            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(rearPanel.transform, false);
            var lr = (RectTransform)label.transform;
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0f, 1f);
            lr.anchoredPosition = new Vector2(8f, -4f);
            lr.sizeDelta = new Vector2(200f, 24f);
            var t = label.AddComponent<TextMeshProUGUI>();
            t.text = "REAR";
            t.fontSize = 16f;
            t.color = new Color(1f, 0.82f, 0.35f);
            t.raycastTarget = false;
        }
    }

    private void OnDisable() => ShowRearCamera(null);

    private string Key(string action)
    {
        var a = inputActions != null ? inputActions.FindAction("Vehicle/" + action) : null;
        if (a == null) return "?";
        var s = a.GetBindingDisplayString(InputBinding.MaskByGroup("Keyboard&Mouse"), InputBinding.DisplayStringOptions.DontIncludeInteractions);
        if (string.IsNullOrEmpty(s)) s = a.GetBindingDisplayString();
        return s.ToUpperInvariant();
    }

    private string Lines(VanController van)
    {
        string lights = van != null && van.HeadlightsOn ? "ON" : "OFF";
        return "<b>VAN</b>\n" +
               Row(Key("Throttle") + " / " + Key("Brake"), "Gas / Brake") +
               Row(Key("Steer"), "Steer") +
               Row(Key("Clutch"), "Clutch") +
               Row(Key("Handbrake"), "Handbrake") +
               Row(Key("StartEngine"), "Start engine") +
               Row(Key("Gear1") + " " + Key("Gear2") + " " + Key("Gear3") + " " + Key("Gear4") + " " + Key("Gear5") + "  " + Key("GearReverse") + "  " + Key("GearNeutral"), "Gears (or grab the stick)") +
               Row(Key("Headlights"), "Headlights " + lights) +
               Row(Key("Unstuck"), "Car unstuck (when stuck)");
    }

    private static string Row(string key, string what) => "<color=#FFD24A>" + key + "</color>   " + what + "\n";

    private void Build()
    {
        var parent = hud != null ? hud : (RectTransform)transform;
        panel = new GameObject("Driver Controls", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        var r = (RectTransform)panel.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 0f);
        r.anchoredPosition = new Vector2(-24f, 24f);
        r.sizeDelta = new Vector2(330f, 236f);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.45f);
        panel.GetComponent<Image>().raycastTarget = false;

        var t = new GameObject("Text", typeof(RectTransform));
        t.transform.SetParent(panel.transform, false);
        var tr = (RectTransform)t.transform;
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(14, 10); tr.offsetMax = new Vector2(-14, -10);
        text = t.AddComponent<TextMeshProUGUI>();
        text.fontSize = 19;
        text.lineSpacing = 6;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.raycastTarget = false;
    }
}
