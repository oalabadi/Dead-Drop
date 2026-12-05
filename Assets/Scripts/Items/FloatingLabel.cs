using TMPro;
using UnityEngine;

// White "64%" text floating above an object, facing the camera (box / part health).
public static class FloatingLabel
{
    public static TextMeshPro Make(string name, float fontSize = 2.2f)
    {
        // Not a child: the object tumbles, the label shouldn't.
        var go = new GameObject(name);
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = fontSize;
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
        t.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return t;
    }

    // Above the top of the object's renderers, turned to face the camera.
    public static void PlaceAbove(TextMeshPro label, Transform target, Renderer[] renderers, Camera cam, float gap)
    {
        float top = target.position.y;
        bool any = false;
        if (renderers != null)
            foreach (var r in renderers)
                if (r != null && r.enabled && r != label.renderer) { top = any ? Mathf.Max(top, r.bounds.max.y) : r.bounds.max.y; any = true; }
        var t = label.transform;
        t.position = new Vector3(target.position.x, top + gap, target.position.z);
        t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
    }
}
