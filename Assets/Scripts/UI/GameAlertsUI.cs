using TMPro;
using UnityEngine;

// Big on-screen messages everyone gets: out of fuel (with the last-chance countdown) and game over.
public class GameAlertsUI : MonoBehaviour
{
    [Header("Out of fuel")]
    [SerializeField] private GameObject fuelAlert;
    [SerializeField] private TMP_Text fuelTitle;
    [SerializeField] private TMP_Text fuelSubtitle;
    [SerializeField] private TMP_Text fuelTimer;
    [SerializeField] private string outOfFuelText = "FUEL RAN OUT!";
    [SerializeField] private string noFuelNearbyText = "no fuel tank is nearby";

    [Header("Game over")]
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private TMP_Text gameOverReason;

    private void Update()
    {
        var game = GameState.Instance;
        bool over = game != null && game.IsSpawned && game.IsGameOver;
        SetActive(gameOverPanel, over);
        if (over && gameOverReason != null)
            gameOverReason.text = game.GameOverReason;

        var van = VanController.Main;
        bool empty = !over && van != null && van.IsSpawned && van.OutOfFuel;
        SetActive(fuelAlert, empty);
        if (!empty) return;

        var emergency = VanFuelEmergency.Instance;
        bool counting = emergency != null && emergency.IsCounting;
        fuelTitle.text = outOfFuelText;
        fuelSubtitle.text = emergency != null && emergency.NoFuelNearby ? noFuelNearbyText : "";
        fuelTimer.text = counting ? MissionData.Clock(emergency.TimeLeft) : "";
    }

    private static void SetActive(GameObject go, bool on)
    {
        if (go != null && go.activeSelf != on)
            go.SetActive(on);
    }
}
