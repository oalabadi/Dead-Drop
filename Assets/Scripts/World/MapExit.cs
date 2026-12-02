using UnityEngine;

// A trigger box across a road. When the van drives into it, the host takes everyone to another
// map (loading screen, then the van appears at that map's MapSpawn with everyone and everything in it).
// "Needs Quota": the way back to the factory. Driving in without the day's deliveries done blows the van up.
[RequireComponent(typeof(Collider))]
public class MapExit : MonoBehaviour
{
    [Tooltip("Scene to load, e.g. Forest or Factory.")]
    [SerializeField] private string targetScene = "Forest";
    [Tooltip("Only let the van through when the day's delivery quota is met; otherwise it explodes.")]
    [SerializeField] private bool needsQuota;
    [SerializeField] private string explodeReason = "You did not meet the quota. The van exploded.";

    public string TargetScene => targetScene;

    private void Reset() => GetComponent<Collider>().isTrigger = true;

    private void OnTriggerEnter(Collider other)
    {
        var van = VanController.Main;
        if (van == null || !van.IsSpawned || !van.IsServer || other.attachedRigidbody != van.Body)
            return;

        if (needsQuota && !GameState.QuotaMetNow)
        {
            if (VanFuelEmergency.Instance != null)
                VanFuelEmergency.Instance.Explode(explodeReason);
            return;
        }

        if (MapTravel.Instance == null)
            return;
        // The way home: stop and show the day summary first (the host presses CONTINUE).
        if (needsQuota)
            MapTravel.Instance.RequestReturn(targetScene);
        else
            MapTravel.Instance.Travel(targetScene);
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = needsQuota ? new Color(1f, 0.3f, 0.2f, 0.35f) : new Color(0.2f, 0.6f, 1f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(box.center, box.size);
    }
}
