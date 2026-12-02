using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The dead player's camera. First it watches your own ragdoll for a few seconds, then it follows
// the players still alive. Left click: next player. Mouse: look around them.
public class SpectatorView : MonoBehaviour
{
    private PlayerHealth me;
    private Camera cam;
    private int targetIndex;
    private float startTime;
    private float yaw, pitch = 18f;
    private TMP_Text label;
    private Vector3 smoothPos;
    private bool placed;

    public void Begin(PlayerHealth owner)
    {
        me = owner;
        startTime = Time.time;
        cam = gameObject.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1500f;
        cam.fieldOfView = 70f;
        DontDestroyOnLoad(gameObject);
        gameObject.AddComponent<AudioListener>();
        var data = gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        yaw = owner.transform.eulerAngles.y;
        BuildLabel();
    }

    private void BuildLabel()
    {
        var canvasGo = new GameObject("Spectator UI", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 800;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        var go = new GameObject("Label", typeof(RectTransform));
        go.transform.SetParent(canvasGo.transform, false);
        label = go.AddComponent<TextMeshProUGUI>();
        label.fontSize = 30;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(1f, 1f, 1f, 0.9f);
        var r = (RectTransform)go.transform;
        r.anchorMin = new Vector2(0.5f, 0f); r.anchorMax = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0, 90); r.sizeDelta = new Vector2(1400, 120);
    }

    private void LateUpdate()
    {
        if (me == null) { Destroy(gameObject); return; }

        Transform target = null;
        string who = "";
        bool ownBody = Time.time - startTime < 4f && me.Ragdoll != null;
        if (ownBody)
        {
            target = FindHips(me.Ragdoll.transform);
            who = "YOU DIED";
        }
        else
        {
            var alive = PlayerHealth.All.FindAll(p => p != null && p.IsSpawned && !p.IsDead);
            if (alive.Count > 0)
            {
                if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) targetIndex++;
                var t = alive[((targetIndex % alive.Count) + alive.Count) % alive.Count];
                target = t.transform;
                who = "SPECTATING " + t.DisplayName.ToUpper() + "\n<size=22>Left click: next player.  You'll be back after the next delivery.</size>";
            }
            else if (me.Ragdoll != null)
            {
                target = FindHips(me.Ragdoll.transform);
                who = "EVERYONE IS DEAD";
            }
        }
        if (label != null) label.text = who;
        if (target == null) return;

        if (Mouse.current != null && !PauseMenu.IsOpen)
        {
            var d = Mouse.current.delta.ReadValue();
            yaw += d.x * 0.15f;
            pitch = Mathf.Clamp(pitch - d.y * 0.15f, -10f, 70f);
        }
        Vector3 focus = target.position + Vector3.up * (ownBody ? 0.3f : 1.5f);
        var rot = Quaternion.Euler(pitch, yaw, 0f);
        float dist = ownBody ? 3.5f : 5f;
        Vector3 want = focus - rot * Vector3.forward * dist;
        // Don't go through walls / the ground.
        if (Physics.SphereCast(focus, 0.2f, (want - focus).normalized, out var hit, dist, ~0, QueryTriggerInteraction.Ignore))
            want = focus + (want - focus).normalized * Mathf.Max(0.5f, hit.distance - 0.1f);
        smoothPos = placed ? Vector3.Lerp(smoothPos, want, 1f - Mathf.Exp(-10f * Time.deltaTime)) : want;
        placed = true;
        transform.SetPositionAndRotation(smoothPos, Quaternion.LookRotation(focus - smoothPos));
    }

    private static Transform FindHips(Transform root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == "Hips") return t;
        return root;
    }
}
