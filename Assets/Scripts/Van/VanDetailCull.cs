using System.Collections.Generic;
using UnityEngine;

// The van is ~400 small meshes (cab, room, cargo racks, engine parts, gauges...). From far away you
// can't see any of that, so past a distance those parts aren't drawn at all (Renderer.forceRenderingOff,
// which doesn't fight scripts that switch renderers on and off themselves).
public class VanDetailCull : MonoBehaviour
{
    [Tooltip("Inside parts and small details stop being drawn past this distance from the camera (m).")]
    [SerializeField] private float detailDistance = 35f;
    [Tooltip("Parts smaller than this (m) count as details wherever they are on the van.")]
    [SerializeField] private float smallSize = 0.3f;
    [Tooltip("Everything under these children is inside the van.")]
    [SerializeField] private string[] insideRoots = { "Van_Cab_Root", "Van_Room_Root", "Van_Cargo_Root", "Van_Engine_Root", "Van_Transmission_Root", "Van_Underbody_Root" };

    private readonly List<Renderer> details = new List<Renderer>();
    private bool hidden;
    private float next;

    private void Start()
    {
        var inside = new HashSet<Transform>();
        foreach (var n in insideRoots)
        {
            var t = transform.Find(n);
            if (t != null) inside.Add(t);
        }
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r.GetComponentInParent<Canvas>() != null) continue;
            bool isInside = false;
            for (var p = r.transform; p != null && p != transform; p = p.parent)
                if (inside.Contains(p)) { isInside = true; break; }
            var size = r.bounds.size;
            bool small = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < smallSize;
            if (isInside || small) details.Add(r);
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.25f;
        var cam = Camera.main;
        if (cam == null) return;
        bool hide = (cam.transform.position - transform.position).sqrMagnitude > detailDistance * detailDistance;
        if (hide == hidden) return;
        hidden = hide;
        foreach (var r in details)
            if (r != null) r.forceRenderingOff = hide;
    }
}
