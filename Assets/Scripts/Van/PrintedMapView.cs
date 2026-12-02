using System;
using UnityEngine;
using UnityEngine.SceneManagement;

// On the printed map paper: shows the top-down picture of the map the team is on, plus a circle
// where the van was when the map was printed. The circle is stamped at print time and never moves.
[RequireComponent(typeof(Renderer))]
public class PrintedMapView : MonoBehaviour
{
    [Serializable]
    public class MapPicture
    {
        public string scene;
        public Texture2D picture;
        [Tooltip("World X/Z at the picture's bottom-left corner (uv 0,0).")]
        public Vector2 worldAtUv0;
        [Tooltip("World X/Z distance from uv 0 to uv 1 (negative when the picture is flipped).")]
        public Vector2 worldSize = new Vector2(1000f, 1000f);
    }

    [SerializeField] private MapPicture[] maps = new MapPicture[0];
    [Tooltip("Shown on maps without a picture (e.g. the factory).")]
    [SerializeField] private Texture2D fallback;
    [Tooltip("The 'you are here' circle, a child lying on the paper.")]
    [SerializeField] private Transform marker;
    [Tooltip("Circle diameter in metres.")]
    [SerializeField] private float markerSize = 0.03f;

    private Renderer rend;
    private MaterialPropertyBlock block;
    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

    // paper top face: local position = origin + u * axisU + v * axisV
    private Vector3 faceOrigin, axisU, axisV;
    private bool faceReady;

    private void Awake()
    {
        rend = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        FindTopFace();
    }

    private void OnEnable()
    {
        SceneManager.activeSceneChanged += OnSceneChanged;
        Apply();
    }

    private void OnDisable() => SceneManager.activeSceneChanged -= OnSceneChanged;

    private void OnSceneChanged(Scene a, Scene b) => Apply();

    // The paper is shown when a map gets printed; it's turned on again for every print, so
    // placing the circle here (and on scene change) is enough. It doesn't follow the van.
    private void Apply()
    {
        if (rend == null) return;
        string current = SceneManager.GetActiveScene().name;
        MapPicture map = null;
        foreach (var m in maps)
            if (m != null && m.scene == current && m.picture != null) map = m;

        rend.GetPropertyBlock(block);
        var tex = map != null ? map.picture : fallback;
        if (tex != null) block.SetTexture(BaseMap, tex);
        else block.Clear();
        rend.SetPropertyBlock(block);

        PlaceMarker(map, current);
    }

    private void PlaceMarker(MapPicture map, string current)
    {
        if (marker == null) return;
        var missions = MissionManager.Instance;
        bool show = map != null && faceReady && missions != null && missions.IsSpawned && missions.MapPrinted && missions.PrintedScene == current;
        marker.gameObject.SetActive(show);
        if (!show) return;

        var w = missions.PrintedAt;
        float u = Mathf.Clamp01((w.x - map.worldAtUv0.x) / map.worldSize.x);
        float v = Mathf.Clamp01((w.y - map.worldAtUv0.y) / map.worldSize.y);
        var s = transform.lossyScale;
        // just above the paper (the paper is very thin, so offset in world units)
        var up = Vector3.up * (0.0015f / Mathf.Max(1e-5f, Mathf.Abs(s.y)));
        marker.localPosition = faceOrigin + axisU * u + axisV * v + up;
        marker.localRotation = Quaternion.Euler(90f, 0f, 0f);
        marker.localScale = new Vector3(markerSize / Mathf.Max(1e-5f, Mathf.Abs(s.x)), markerSize / Mathf.Max(1e-5f, Mathf.Abs(s.z)), 1f);
    }

    // Works out how the texture lies on the paper's top face (from the mesh's UVs).
    private void FindTopFace()
    {
        var mf = GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return;
        var mesh = mf.sharedMesh;
        if (!mesh.isReadable && Application.isPlaying)
        {
            // Unity's built-in cube: top face uv (0,0) at (-x,-z) corner... fall back to the standard layout.
            faceOrigin = new Vector3(-0.5f, 0.5f, -0.5f); axisU = Vector3.right; axisV = Vector3.forward; faceReady = true;
            return;
        }
        var verts = mesh.vertices; var normals = mesh.normals; var uvs = mesh.uv;
        int a = -1, b = -1, c = -1;
        for (int i = 0; i < verts.Length; i++)
        {
            if (normals[i].y < 0.9f) continue;
            if (a < 0) { a = i; continue; }
            if (b < 0 && (uvs[i] - uvs[a]).sqrMagnitude > 1e-6f) { b = i; continue; }
            if (b >= 0 && c < 0)
            {
                Vector2 d1 = uvs[b] - uvs[a], d2 = uvs[i] - uvs[a];
                if (Mathf.Abs(d1.x * d2.y - d1.y * d2.x) > 1e-6f) c = i;
            }
        }
        if (c < 0) return;
        // Solve local = P_a + (uv - uv_a) * [axisU axisV]
        Vector2 e1 = uvs[b] - uvs[a], e2 = uvs[c] - uvs[a];
        Vector3 p1 = verts[b] - verts[a], p2 = verts[c] - verts[a];
        float det = e1.x * e2.y - e1.y * e2.x;
        axisU = (p1 * e2.y - p2 * e1.y) / det;
        axisV = (p2 * e1.x - p1 * e2.x) / det;
        faceOrigin = verts[a] - axisU * uvs[a].x - axisV * uvs[a].y;
        faceReady = true;
    }
}
