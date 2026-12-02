using UnityEngine;

// Headlights and tail lights come on with the engine. Interior lights are separate and always on.
public class VanLights : MonoBehaviour
{
    [SerializeField] private VanController van;
    [SerializeField] private Light[] driveLights;
    [Tooltip("Keep the drive lights on no matter what (used for the menu background).")]
    [SerializeField] private bool alwaysOn;

    private bool shown;
    private bool first = true;

    private void LateUpdate()
    {
        bool on = alwaysOn || (van != null && van.IsSpawned && van.EngineOn && van.HeadlightsOn);
        if (!first && on == shown) return;
        first = false;
        shown = on;
        foreach (var l in driveLights)
        {
            if (l != null) l.enabled = on;
        }
    }
}
