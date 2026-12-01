using UnityEngine;

// The van's fuel door. Its Interactable ("REFUEL", only while holding a fuel can) calls Refuel().
public class FuelCap : MonoBehaviour
{
    [SerializeField] private VanController van;

    public VanController Van => van;

    public void Refuel()
    {
        var carrier = ItemCarrier.Local;
        if (carrier == null || carrier.Carried == null) return;
        var can = carrier.Carried.GetComponent<FuelCan>();
        if (can != null)
            can.PourInto(this);
    }
}
