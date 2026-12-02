using TMPro;
using UnityEngine;

// Little LCDs in the cluster: current gear (R, N, 1-5) and speed in km/h.
// The gear turns green while the revs are in the shift window (time to shift up).
public class DashboardDisplay : MonoBehaviour
{
    [SerializeField] private VanController van;
    [SerializeField] private TMP_Text gearText;
    [SerializeField] private TMP_Text speedText;
    [SerializeField] private Color shiftColor = new Color(0.45f, 1f, 0.45f);

    private int shownGear = -1;
    private int shownSpeed = -1;
    private bool shownOn, shownShift;
    private Color normalColor;

    private void Awake()
    {
        if (gearText != null) normalColor = gearText.color;
    }

    private void LateUpdate()
    {
        bool on = van.EngineOn;
        int gear = van.Gear;
        int speed = Mathf.RoundToInt(van.SpeedKmh);
        bool shift = van.InShiftWindow;

        if (gear != shownGear || on != shownOn || shift != shownShift)
        {
            gearText.text = VanController.GearName(gear);
            gearText.color = shift ? shiftColor : normalColor;
            gearText.alpha = on ? 1f : 0.35f;   // dim when the engine is off
            shownGear = gear;
            shownShift = shift;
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
