using System.Collections.Generic;
using UnityEngine;

// Looks busy: boxes ride the factory's conveyor belt from the dock door down to the package
// platform and disappear at the end (just decoration, the real packages wait on the platform).
public class ConveyorBelt : MonoBehaviour
{
    [SerializeField] private Transform start;
    [SerializeField] private Transform end;
    [SerializeField] private float speed = 0.8f;
    [SerializeField] private int boxes = 5;
    [SerializeField] private Material boxMaterial;

    private readonly List<Transform> riding = new List<Transform>();
    private readonly List<float> along = new List<float>();
    private float length;

    private void Start()
    {
        if (start == null || end == null) { enabled = false; return; }
        length = Vector3.Distance(start.position, end.position);
        for (int i = 0; i < boxes; i++)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(b.GetComponent<Collider>());
            b.name = "Belt Box";
            b.transform.SetParent(transform, false);
            float s = Random.Range(0.25f, 0.45f);
            b.transform.localScale = new Vector3(s * Random.Range(0.8f, 1.3f), s * 0.8f, s);
            if (boxMaterial != null) b.GetComponent<MeshRenderer>().sharedMaterial = boxMaterial;
            riding.Add(b.transform);
            along.Add(length * i / boxes);
        }
    }

    private void Update()
    {
        var dir = (end.position - start.position).normalized;
        var rot = Quaternion.LookRotation(dir, Vector3.up);
        for (int i = 0; i < riding.Count; i++)
        {
            along[i] += speed * Time.deltaTime;
            if (along[i] > length) along[i] -= length;
            var t = riding[i];
            t.SetPositionAndRotation(start.position + dir * along[i] + Vector3.up * (t.localScale.y * 0.5f), rot);
        }
    }
}
