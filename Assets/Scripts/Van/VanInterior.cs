using UnityEngine;

// The space inside the van (cab, room and cargo). Anyone standing in here rides along with it.
// Move/resize it in the scene; the yellow box shows it when selected.
public class VanInterior : MonoBehaviour
{
    [SerializeField] private Vector3 size = new Vector3(2f, 2.3f, 5f);

    public bool Contains(Vector3 worldPoint)
    {
        var p = transform.InverseTransformPoint(worldPoint);
        return Mathf.Abs(p.x) <= size.x * 0.5f
            && Mathf.Abs(p.y) <= size.y * 0.5f
            && Mathf.Abs(p.z) <= size.z * 0.5f;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, size);
    }
}
