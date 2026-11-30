using TMPro;
using UnityEngine;

// Little LCDs in the cluster: current gear (R, N, 1-5) and speed in km/h.
public class DashboardDisplay : MonoBehaviour
{
    [SerializeField] private VanController van;
    [SerializeField] private TMP_Text gearText;
    [SerializeField] private TMP_Text speedText;

    private int shownGear = -1;
    private int shownSpeed = -1;
    private bool shownOn;

    private void LateUpdate()
    {
        bool on = van.EngineOn;
        int gear = van.Gear;
        int speed = Mathf.RoundToInt(van.SpeedKmh);

        if (gear != shownGear || on != shownOn)
        {
            gearText.text = VanController.GearName(gear);
            gearText.alpha = on ? 1f : 0.35f;   // dim when the engine is off
            shownGear = gear;
        }

        if (speed != shownSpeed || on != shownOn)
        {
            speedText.text = speed + " km/h";
            speedText.alpha = on ? 1f : 0.35f;
            shownSpeed = speed;
        }

        shownOn = on;
    }
}
