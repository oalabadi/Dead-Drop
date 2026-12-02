using TMPro;
using UnityEngine;

// Shows this player's personal credit (earned at the end of each day, kept in their own save file).
[RequireComponent(typeof(TMP_Text))]
public class CreditsLabel : MonoBehaviour
{
    [SerializeField] private string prefix = "CREDIT  ";

    private TMP_Text label;

    private void Awake() => label = GetComponent<TMP_Text>();

    private void OnEnable() => Refresh();

    public void Refresh()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        label.text = prefix + DayScreens.Cents(SaveSystem.LoadCostumes().creditCents);
        label.color = DayScreens.CreditOrange;
    }
}
