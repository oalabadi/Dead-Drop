using UnityEngine;

// The van's fuel filler. Open the fuel lid first; then its Interactable ("REFILL TANK", only
// while holding a fuel can) calls Refuel().
public class FuelCap : MonoBehaviour
{
    [SerializeField] private VanController van;
    [Tooltip("The fuel lid that has to be open to refuel (optional).")]
    [SerializeField] private OpenDoor lid;

    public VanController Van => van;
    public bool LidOpen => lid == null || lid.isOpen;

    public void Refuel()
    {
        if (!LidOpen) return;
        var carrier = ItemCarrier.Local;
        if (carrier == null || carrier.Carried == null) return;
        var can = carrier.Carried.GetComponent<FuelCan>();
        if (can != null)
            can.PourInto(this);
    }
}
