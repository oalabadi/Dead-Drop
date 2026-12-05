using UnityEngine;

// The little microphone that floats over a player's name while they talk (lobby and in game).
public static class MicIcon
{
    private static Sprite mic, micOff;
    public static Sprite Mic => mic != null ? mic : (mic = Resources.Load<Sprite>("UI/Icon_Mic"));
    public static Sprite MicOff => micOff != null ? micOff : (micOff = Resources.Load<Sprite>("UI/Icon_MicOff"));

    // A world-space icon above a name label (the label turns to face the camera, the icon goes with it).
    public static GameObject Make(Transform label, float above)
    {
        var go = new GameObject("Mic");
        go.transform.SetParent(label, false);
        go.transform.localPosition = Vector3.up * above;
        go.transform.localScale = Vector3.one * 0.17f;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Mic;
        go.SetActive(false);
        return go;
    }

    public static void Show(GameObject icon, bool on)
    {
        if (icon != null && icon.activeSelf != on) icon.SetActive(on);
    }
}
