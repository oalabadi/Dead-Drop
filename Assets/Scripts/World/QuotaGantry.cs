using TMPro;
using UnityEngine;

// The LED board over the highway back to the factory. Until the day's deliveries are done it
// warns the team; past it, the exit blows the van up (MapExit "Needs Quota").
public class QuotaGantry : MonoBehaviour
{
    [SerializeField] private TMP_Text title;
    [SerializeField] private TMP_Text subtitle;

    [SerializeField] private string failTitle = "YOU DID NOT MEET THE QUOTA";
    [SerializeField] private string failSubtitle = "Return or Explode!";
    [SerializeField] private Color failColor = new Color(1f, 0.15f, 0.1f);

    [SerializeField] private string okTitle = "QUOTA MET";
    [SerializeField] private string okSubtitle = "Factory ahead";
    [SerializeField] private Color okColor = new Color(0.25f, 1f, 0.35f);

    private bool? shown;

    private void Update()
    {
        bool met = GameState.Instance != null && GameState.Instance.IsSpawned && GameState.Instance.QuotaMet;
        if (shown == met) return;
        shown = met;
        if (title != null) { title.text = met ? okTitle : failTitle; title.color = met ? okColor : failColor; }
        if (subtitle != null) { subtitle.text = met ? okSubtitle : failSubtitle; subtitle.color = met ? okColor : failColor; }
    }
}
