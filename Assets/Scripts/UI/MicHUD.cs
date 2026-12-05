using UnityEngine;
using UnityEngine.UI;

// Bottom right of the HUD: the mic while your voice is going out, a red crossed-out mic while
// you're muted (or in push to talk and not holding the key). Nothing when the mic is just quiet.
[RequireComponent(typeof(Image))]
public class MicHUD : MonoBehaviour
{
    private Image image;

    private void Awake()
    {
        image = GetComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
    }

    private void LateUpdate()
    {
        var v = VoiceChat.Instance;
        Sprite want = null;
        if (v != null && v.HasMic)
        {
            if (v.MicBlocked) want = MicIcon.MicOff;
            else if (v.LocalSpeaking) want = MicIcon.Mic;
        }
        image.enabled = want != null;
        if (want != null && image.sprite != want) image.sprite = want;
    }
}
