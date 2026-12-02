using UnityEngine;

// SHOP PICKUP spots: the factory platform (bought at the factory) and the table in the store
// on the map (bought while out, after a hidden wait). ShopManager puts the items here.
// Spots are laid out in a grid on top of the platform; it cycles through them.
public class PickupPlatform : MonoBehaviour
{
    public static PickupPlatform Current { get; private set; }
    // The store table on the current map (null at the factory).
    public static PickupPlatform Store { get; private set; }

    [Tooltip("This is the table in the store on a map, not the factory platform.")]
    [SerializeField] private bool isStore;

    [Tooltip("Size of the top surface (x, z) in metres.")]
    [SerializeField] private Vector2 area = new Vector2(3f, 1.6f);
    [SerializeField] private float cell = 0.5f;

    private int next;
    private Transform spot;

    private void OnEnable() { if (isStore) Store = this; else Current = this; }
    private void OnDisable() { if (Current == this) Current = null; if (Store == this) Store = null; }

    // Where the next item goes (a little above the top, it drops onto it).
    public Transform NextSpot()
    {
        if (spot == null) { spot = new GameObject("Pickup Spot").transform; spot.SetParent(transform, false); }
        int cols = Mathf.Max(1, Mathf.FloorToInt(area.x / cell));
        int rows = Mathf.Max(1, Mathf.FloorToInt(area.y / cell));
        int i = next++ % (cols * rows);
        int layer = (next - 1) / (cols * rows);
        float x = -area.x / 2f + cell * (i % cols + 0.5f);
        float z = -area.y / 2f + cell * (i / cols + 0.5f);
        spot.localPosition = new Vector3(x, 0.1f + layer * 0.35f, z);
        spot.localRotation = Quaternion.Euler(0f, Random.Range(-15f, 15f), 0f);
        return spot;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.4f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(new Vector3(0, 0.15f, 0), new Vector3(area.x, 0.3f, area.y));
    }
}
