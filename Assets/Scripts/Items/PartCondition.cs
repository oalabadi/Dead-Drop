using TMPro;
using Unity.Netcode;
using UnityEngine;

// On an engine / gearbox you can hold: how worn it is (1 = new). A part taken out of the van keeps
// the van's wear, so putting it back doesn't repair anything. Left lying outside the van, an old
// part is cleared away after a while. While it lies on the ground a white "46%" floats above it.
[RequireComponent(typeof(CarryItem))]
public class PartCondition : NetworkBehaviour, IHeldHint
{
    [Tooltip("Seconds a part can lie around outside the van before it's gone (0 = never).")]
    [SerializeField] private float abandonAfter = 60f;
    [Tooltip("The health label shows within this distance (m).")]
    [SerializeField] private float labelRange = 12f;
    [Tooltip("Label height above the top of the part (m).")]
    [SerializeField] private float labelGap = 0.25f;

    private readonly NetworkVariable<float> health01 = new NetworkVariable<float>(1f);
    private CarryItem item;
    private float abandonedFor;
    private TextMeshPro label;
    private Renderer[] renderers;
    private int shownPercent = -1;

    public float Health01 => health01.Value;

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        renderers = GetComponentsInChildren<Renderer>();
    }

    public void SetHealth01(float value)
    {
        if (IsServer) health01.Value = Mathf.Clamp01(value);
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || abandonAfter <= 0f) return;
        var van = VanController.Main;
        bool lyingOutside = item.State == ItemState.Loose && (van == null || !van.IsInside(van.PhysicsToLocal(transform.position)));
        abandonedFor = lyingOutside ? abandonedFor + Time.deltaTime : 0f;
        if (abandonedFor >= abandonAfter) item.Despawn();
    }

    private void LateUpdate()
    {
        HandlePackKey();
        var cam = Camera.main;
        bool show = IsSpawned && item.State == ItemState.Loose && cam != null
                    && (cam.transform.position - transform.position).sqrMagnitude < labelRange * labelRange;
        if (!show)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null) label = MakeLabel();
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);

        int percent = Mathf.RoundToInt(health01.Value * 100f);
        if (percent != shownPercent)
        {
            shownPercent = percent;
            label.text = percent + "%";
        }

        // Above the part (whichever way it's lying), turned to face the camera.
        float top = transform.position.y;
        bool any = false;
        foreach (var r in renderers)
            if (r != null && r.enabled && r != label.renderer) { top = any ? Mathf.Max(top, r.bounds.max.y) : r.bounds.max.y; any = true; }
        var t = label.transform;
        t.position = new Vector3(transform.position.x, top + labelGap, transform.position.z);
        t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
    }

    private TextMeshPro MakeLabel()
    {
        // Not a child: the part tumbles, the label shouldn't.
        var go = new GameObject(name + " Health");
        var t = go.AddComponent<TextMeshPro>();
        t.fontSize = 2.2f;
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.2f;
        t.outlineColor = new Color32(0, 0, 0, 200);
        t.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
        t.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return t;
    }


    // ---- [R] PACK: put a part you're holding back into its crate (keeps its health) ----

    [Tooltip("The crate this part packs into (SpareEngine / SpareGearbox prefab).")]
    [SerializeField] private NetworkObject cratePrefab;
    private UnityEngine.InputSystem.InputAction packAction;

    // Held by me, and I'm not aiming at the spot in the van it fits into.
    private bool CanPackNow
    {
        get
        {
            if (cratePrefab == null || !IsSpawned || item.State != ItemState.Carried || PauseMenu.Blocked) return false;
            var carrier = ItemCarrier.Local;
            if (carrier == null || carrier.Carried != item) return false;
            var interactor = carrier.GetComponentInParent<PlayerHealth>() != null
                ? carrier.GetComponentInParent<PlayerHealth>().GetComponentInChildren<PlayerInteractor>() : null;
            var target = interactor != null ? interactor.Current : null;
            if (target != null && target.GetComponentInParent<VanPartSlot>() != null) return false;
            return true;
        }
    }

    public string Hint => CanPackNow ? "[" + GameInput.Key("Player/Reload") + "] PACK" : null;

    private void HandlePackKey()
    {
        if (packAction == null) packAction = GameInput.Find("Player/Reload");
        if (packAction != null && packAction.WasPressedThisFrame() && CanPackNow) PackRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PackRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (cratePrefab == null || item.State != ItemState.Carried || item.Carrier != sender) return;
        var crate = Instantiate(cratePrefab, transform.position, transform.rotation);
        crate.Spawn(false);
        if (crate.TryGetComponent<SparePart>(out var spare)) spare.SetHealth01(health01.Value);
        item.Despawn();
        if (crate.TryGetComponent<CarryItem>(out var crateItem)) crateItem.GiveTo(sender);
    }
    public override void OnDestroy()
    {
        if (label != null) Destroy(label.gameObject);
        base.OnDestroy();
    }
}
