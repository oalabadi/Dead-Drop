using System.Collections.Generic;
using UnityEngine;

// A house you can deliver to. Sits on each House_NN of a map. Its wooden drop pad (by the front
// steps) is where packages go: the delivery guy drops them on it one at a time. Return jobs put
// the package to pick up on the same pad.
public class DeliveryHouse : MonoBehaviour
{
    private static readonly Dictionary<int, DeliveryHouse> all = new Dictionary<int, DeliveryHouse>();
    public static IReadOnlyDictionary<int, DeliveryHouse> All => all;

    [SerializeField] private int number;
    [Tooltip("Centre of the top of the drop pad.")]
    [SerializeField] private Transform dropPoint;
    [Tooltip("Size of the drop zone (width, height, depth) in metres, sitting on the pad.")]
    [SerializeField] private Vector3 zoneSize = new Vector3(2.0f, 1.6f, 2.0f);

    public int Number => number;
    public Transform DropPoint => dropPoint != null ? dropPoint : transform;

    public static DeliveryHouse Find(int houseNumber) => all.TryGetValue(houseNumber, out var h) ? h : null;

    public void Setup(int houseNumber, Transform point)
    {
        number = houseNumber;
        dropPoint = point;
    }

    private void Start()
    {
        // The number plate on the drop sign becomes the SUBMIT sign with the box counter.
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name.EndsWith("_NumDrop")) { DropSign.Create(this, t); break; }
    }

    private void OnEnable()
    {
        if (number > 0) all[number] = this;
    }

    private void OnDisable()
    {
        if (all.TryGetValue(number, out var h) && h == this) all.Remove(number);
    }

    // Is this point (a package's pivot, its bottom centre) on the drop pad?
    public bool OnPad(Vector3 worldPoint)
    {
        var p = DropPoint;
        var local = Quaternion.Inverse(Quaternion.Euler(0f, p.eulerAngles.y, 0f)) * (worldPoint - p.position);
        return Mathf.Abs(local.x) <= zoneSize.x * 0.5f && Mathf.Abs(local.z) <= zoneSize.z * 0.5f && local.y > -0.3f && local.y < zoneSize.y;
    }

    // Where a return package is put (on the pad, a bit above it).
    public Vector3 PackageSpot => DropPoint.position + Vector3.up * 0.05f;

    private void OnDrawGizmosSelected()
    {
        var p = DropPoint;
        Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.5f);
        Gizmos.matrix = Matrix4x4.TRS(p.position + Vector3.up * zoneSize.y * 0.5f, Quaternion.Euler(0f, p.eulerAngles.y, 0f), Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, zoneSize);
    }
}
