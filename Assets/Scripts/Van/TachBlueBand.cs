using UnityEngine;

// The light-blue bonus band on the rev counter, inside the green shift band. It moves to a new
// random spot after every shift (the host picks it); shifting up while the revs are in it gives
// the gearbox a little health back. Built at runtime next to the baked green band.
[RequireComponent(typeof(VanController))]
public class TachBlueBand : MonoBehaviour
{
    [SerializeField] private Transform needle;
    [SerializeField] private float sweep = 270f;
    [SerializeField] private Color color = new Color(0.35f, 0.8f, 1f);

    private VanController van;
    private Mesh mesh;
    private Vector3 axis, pivot, tip, faceOffset;
    private Quaternion rest;
    private float shownCentre = -1f;

    private void Start()
    {
        van = GetComponent<VanController>();
        if (needle == null || needle.parent == null) { enabled = false; return; }
        var gauge = needle.parent;
        var gaugeMesh = gauge.GetComponent<MeshFilter>();
        var needleMesh = needle.GetComponent<MeshFilter>();
        if (gaugeMesh == null || needleMesh == null) { enabled = false; return; }

        // Same rules as the van's needle code: it turns around the gauge's thinnest axis.
        var s = gaugeMesh.sharedMesh.bounds.size;
        axis = s.x <= s.y && s.x <= s.z ? Vector3.right : s.y <= s.z ? Vector3.up : Vector3.forward;
        rest = needle.localRotation;
        pivot = needle.localPosition;
        // The needle's tip: the end of its longest side, the end further from the pivot.
        // (From the bounds: the mesh isn't readable in a build.)
        var b = needleMesh.sharedMesh.bounds;
        var e = b.extents;
        int ax = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
        var dir = Vector3.zero; dir[ax] = 1f;
        var endA = b.center + dir * e[ax];
        var endB = b.center - dir * e[ax];
        tip = Vector3.Scale(needle.localScale, endA.sqrMagnitude >= endB.sqrMagnitude ? endA : endB);
        // A hair towards the driver, on top of the green band.
        var toDriver = gauge.InverseTransformDirection(transform.TransformDirection(Vector3.back)).normalized;
        faceOffset = gauge.InverseTransformDirection(gauge.TransformDirection(axis)).normalized;
        if (Vector3.Dot(faceOffset, toDriver) < 0f) faceOffset = -faceOffset;
        faceOffset *= 0.0028f;

        var go = new GameObject("Tach_BlueBand", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(gauge, false);
        mesh = new Mesh { name = "TachBlueBand" };
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var green = gauge.Find("Tach_ShiftBand");
        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = green != null ? new Material(green.GetComponent<MeshRenderer>().sharedMaterial) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        mr.sharedMaterial.SetColor("_BaseColor", color);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private Vector3 Point(float fraction, float radius)
    {
        var dir = rest * Quaternion.AngleAxis(fraction * sweep, axis) * tip;
        return pivot + dir * radius + faceOffset;
    }

    private void LateUpdate()
    {
        if (mesh == null || van == null || !van.IsSpawned) return;
        float c = van.BlueCentre;
        if (Mathf.Approximately(c, shownCentre)) return;
        shownCentre = c;
        float a0 = c - van.BlueWidth * 0.5f, a1 = c + van.BlueWidth * 0.5f;
        const int steps = 6;
        var verts = new Vector3[(steps + 1) * 2];
        var tris = new int[steps * 12];
        for (int i = 0; i <= steps; i++)
        {
            float a = Mathf.Lerp(a0, a1, i / (float)steps);
            verts[i * 2] = Point(a, 0.86f);
            verts[i * 2 + 1] = Point(a, 1.0f);
            if (i == 0) continue;
            int b = (i - 1) * 2, t = (i - 1) * 12;
            int[] q = { b, b + 1, b + 2, b + 1, b + 3, b + 2, b, b + 2, b + 1, b + 1, b + 2, b + 3 };
            System.Array.Copy(q, 0, tris, t, 12);
        }
        mesh.Clear();
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateBounds();
    }
}
