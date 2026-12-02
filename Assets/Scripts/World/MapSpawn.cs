using UnityEngine;

// One per map scene (Factory, Forest...). Where the van is placed when the team arrives on this map;
// players who aren't in the van spawn next to it. The arrow (blue) is the van's forward.
public class MapSpawn : MonoBehaviour
{
    public static MapSpawn Current { get; private set; }

    [Tooltip("Shown in alerts / debug.")]
    [SerializeField] private string mapName = "Map";

    public string MapName => mapName;
    public Vector3 Position => transform.position;
    public Quaternion Rotation => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this) Current = null;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.8f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, Rotation, Vector3.one);
        Gizmos.DrawWireCube(new Vector3(0f, 1.2f, 0f), new Vector3(2.2f, 2.4f, 5.6f));
        Gizmos.color = Color.blue;
        Gizmos.DrawLine(new Vector3(0f, 0.2f, 0f), new Vector3(0f, 0.2f, 4f));
    }
}
