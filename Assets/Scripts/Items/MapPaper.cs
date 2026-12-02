using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// A printed map: comes out of the van's printer (slides out over a few seconds), then waits on the
// printer tray until someone takes it. It shows the map the van was on, with a red circle where the
// van was when it was printed (it never moves). Hold right mouse to bring it up to your eyes.
[RequireComponent(typeof(CarryItem))]
[DefaultExecutionOrder(150)]   // after CarryItem has put it in the hand
public class MapPaper : NetworkBehaviour, IHeldHint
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
    [Tooltip("The paper's printed side (a quad facing up).")]
    [SerializeField] private Renderer paper;
    [Tooltip("The 'you are here' circle, a child lying on the paper.")]
    [SerializeField] private Transform marker;
    [Tooltip("The blue circle around the delivery house, a child lying on the paper.")]
    [SerializeField] private Transform targetMarker;
    [Tooltip("The visual part that slides out of the printer.")]
    [SerializeField] private Transform visual;
    [SerializeField] private Vector2 paperSize = new Vector2(0.17f, 0.22f);
    [SerializeField] private float printTime = 3f;
    [Tooltip("While reading: how much of the screen the paper fills (0-1).")]
    [SerializeField, Range(0.4f, 1f)] private float readFill = 0.88f;

    public Vector2 PaperSize => paperSize;

    private readonly NetworkVariable<FixedString32Bytes> scene = new NetworkVariable<FixedString32Bytes>();
    private readonly NetworkVariable<Vector2> printedAt = new NetworkVariable<Vector2>();
    private readonly NetworkVariable<Vector2> targetAt = new NetworkVariable<Vector2>();
    private readonly NetworkVariable<bool> hasTarget = new NetworkVariable<bool>();
    private readonly NetworkVariable<double> printStart = new NetworkVariable<double>(-100.0);

    private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
    private CarryItem item;
    private MaterialPropertyBlock block;
    private Collider[] colliders;
    private Interactable interactable;
    private InputAction read;
    private float readBlend;
    private bool applied;

    public string Hint => "Hold [" + GameInput.Key("Player/Aim") + "] to read";
    public bool Printing => IsSpawned && NetworkManager.ServerTime.Time < printStart.Value + printTime;
    public static bool LocalReading { get; private set; }

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        block = new MaterialPropertyBlock();
        colliders = GetComponentsInChildren<Collider>(true);
        interactable = GetComponent<Interactable>();
        read = GameInput.Find("Player/Aim");
    }

    public override void OnDestroy()
    {
        if (item != null && item.IsCarriedByMe) LocalReading = false;
        base.OnDestroy();
    }

    // Host, right after spawning.
    public void Print(string sceneName, Vector2 vanXZ, Vector2? houseXZ = null)
    {
        if (!IsServer) return;
        hasTarget.Value = houseXZ.HasValue;
        if (houseXZ.HasValue) targetAt.Value = houseXZ.Value;
        scene.Value = sceneName;
        printedAt.Value = vanXZ;
        printStart.Value = NetworkManager.ServerTime.Time;
    }

    public override void OnNetworkSpawn()
    {
        scene.OnValueChanged += (a, b) => applied = false;
        printedAt.OnValueChanged += (a, b) => applied = false;
        targetAt.OnValueChanged += (a, b) => applied = false;
        hasTarget.OnValueChanged += (a, b) => applied = false;
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (!applied) Apply();

        // Can't be taken until it's fully out.
        bool printing = Printing;
        if (interactable != null && item.State != ItemState.Carried) interactable.CanInteract = !printing;
    }

    private void LateUpdate()
    {
        if (!IsSpawned) return;

        // Sliding out of the printer.
        if (visual != null)
        {
            float t = Mathf.Clamp01((float)((NetworkManager.ServerTime.Time - printStart.Value) / printTime));
            visual.localPosition = new Vector3(0f, 0f, -paperSize.y * (1f - Mathf.SmoothStep(0f, 1f, t)));
        }

        // Reading: bring it up in front of the eyes.
        bool mine = item.IsCarriedByMe;
        bool reading = mine && read.IsPressed() && !PauseMenu.Blocked && !PlayerInteractor.RightClickTarget;
        LocalReading = mine && reading;
        readBlend = Mathf.MoveTowards(readBlend, reading ? 1f : 0f, Time.deltaTime * 6f);
        if (mine && readBlend > 0f && Camera.main != null)
        {
            var cam = Camera.main.transform;
            // Close enough that the paper fills most of the view, so the house numbers are easy to read.
            var camera = Camera.main;
            float halfFov = Mathf.Max(10f, camera.fieldOfView) * 0.5f * Mathf.Deg2Rad;
            float fitH = paperSize.y * 0.5f / Mathf.Tan(halfFov) / readFill;
            float fitW = paperSize.x * 0.5f / (Mathf.Tan(halfFov) * camera.aspect) / readFill;
            float distance = Mathf.Max(camera.nearClipPlane + 0.05f, Mathf.Max(fitH, fitW));
            var pos = cam.position + cam.forward * distance;
            // Paper face (its up) towards the eyes, top of the map pointing up.
            var rot = Quaternion.LookRotation(cam.up, -cam.forward);
            var centreOffset = rot * new Vector3(0f, 0f, 0f);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, pos - centreOffset, readBlend),
                                             Quaternion.Slerp(transform.rotation, rot, readBlend));
        }
    }

    private void Apply()
    {
        applied = true;
        string current = scene.Value.ToString();
        MapPicture map = null;
        foreach (var m in maps) if (m != null && m.scene == current && m.picture != null) map = m;
        if (paper != null)
        {
            paper.GetPropertyBlock(block);
            if (map != null) block.SetTexture(BaseMap, map.picture);
            paper.SetPropertyBlock(block);
        }
        Place(marker, map, printedAt.Value, map != null);
        Place(targetMarker, map, targetAt.Value, map != null && hasTarget.Value);
    }

    // Paper lies flat, centred on the item, map "up" along +Z, map "right" along +X.
    private void Place(Transform m, MapPicture map, Vector2 w, bool show)
    {
        if (m == null) return;
        m.gameObject.SetActive(show);
        if (!show) return;
        float u = Mathf.Clamp01((w.x - map.worldAtUv0.x) / map.worldSize.x);
        float v = Mathf.Clamp01((w.y - map.worldAtUv0.y) / map.worldSize.y);
        m.localPosition = new Vector3((u - 0.5f) * paperSize.x, m.localPosition.y, (v - 0.5f) * paperSize.y);
    }
}
