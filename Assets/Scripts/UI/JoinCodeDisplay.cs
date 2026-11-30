using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shows this game's join code (small label on the HUD) and copies it to the clipboard
// from the pause menu so it can be pasted to friends.
public class JoinCodeDisplay : MonoBehaviour
{
    [SerializeField] private TMP_Text hudLabel;
    [SerializeField] private Button copyButton;
    [SerializeField] private TMP_Text copyLabel;

    private string shown;
    private float copiedUntil;

    private void Awake()
    {
        if (copyButton != null)
            copyButton.onClick.AddListener(Copy);
    }

    private void Update()
    {
        var game = GameState.Instance;
        string code = game != null && game.IsSpawned ? game.JoinCode : "";
        bool has = !string.IsNullOrEmpty(code);

        if (hudLabel != null)
        {
            if (hudLabel.gameObject.activeSelf != has) hudLabel.gameObject.SetActive(has);
            if (has && code != shown) hudLabel.text = "CODE  " + code;
        }
        if (copyButton != null && copyButton.gameObject.activeSelf != has)
            copyButton.gameObject.SetActive(has);
        if (copyLabel != null && has)
            copyLabel.text = Time.unscaledTime < copiedUntil ? "Copied!" : "Copy join code: " + code;

        shown = code;
    }

    private void Copy()
    {
        if (string.IsNullOrEmpty(shown)) return;
        GUIUtility.systemCopyBuffer = shown;
        copiedUntil = Time.unscaledTime + 1.5f;
    }
}
