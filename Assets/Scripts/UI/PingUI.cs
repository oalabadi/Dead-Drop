using TMPro;
using Unity.Netcode;
using UnityEngine;

// Top right of the HUD: "FPS: 60", and under it "PING: 42ms" in light green for players who
// joined someone (the host has no ping). Each can be turned off in Settings > General; when the
// FPS is off the ping moves up into its place.
public class PingUI : MonoBehaviour
{
    private const float Top = -14f, Line = 26f;

    private TMP_Text fpsLabel, pingLabel;
    private float next;
    private int frames;
    private float since;

    public static void Create(Transform player)
    {
        Canvas hud = null;
        foreach (var c in player.GetComponentsInChildren<Canvas>(true))
            if (c.renderMode == RenderMode.ScreenSpaceOverlay && (hud == null || c.name == "HUD")) hud = c;
        if (hud == null) return;
        var go = new GameObject("FPS and Ping", typeof(RectTransform));
        go.transform.SetParent(hud.transform, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 1f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = new Vector2(240f, 70f);
        var ui = go.AddComponent<PingUI>();
        ui.fpsLabel = ui.Label("FPS", Color.white);
        ui.pingLabel = ui.Label("Ping", new Color(0.6f, 1f, 0.6f));
        ui.since = Time.unscaledTime;
    }

    private TMP_Text Label(string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1f, 1f);
        r.sizeDelta = new Vector2(220f, 30f);
        var t = go.AddComponent<TextMeshProUGUI>();
        t.alignment = TextAlignmentOptions.TopRight;
        t.fontSize = 20f;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }

    // Round trip to the host in ms (0 for the host itself).
    public static int CurrentMs()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.IsServer || nm.NetworkConfig.NetworkTransport == null) return 0;
        return (int)nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
    }

    private void Update()
    {
        frames++;
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;

        float elapsed = Time.unscaledTime - since;
        int fps = elapsed > 0f ? Mathf.RoundToInt(frames / elapsed) : 0;
        frames = 0;
        since = Time.unscaledTime;

        var nm = NetworkManager.Singleton;
        bool showPing = GameSettings.ShowPing && nm != null && nm.IsListening && !nm.IsServer;
        bool showFps = GameSettings.ShowFps;

        if (fpsLabel.gameObject.activeSelf != showFps) fpsLabel.gameObject.SetActive(showFps);
        if (pingLabel.gameObject.activeSelf != showPing) pingLabel.gameObject.SetActive(showPing);
        ((RectTransform)fpsLabel.transform).anchoredPosition = new Vector2(-18f, Top);
        ((RectTransform)pingLabel.transform).anchoredPosition = new Vector2(-18f, showFps ? Top - Line : Top);
        if (showFps) fpsLabel.text = "FPS: " + fps;
        if (showPing) pingLabel.text = "PING: " + CurrentMs() + "ms";
    }
}
