using TMPro;
using Unity.Netcode;
using UnityEngine;

// A spare engine or gearbox crate. While carrying it, press interact to unpack it:
// the crate is gone and the part itself is in your hands, ready to fit into the van
// (see VanPartSlot). A used part can be packed back in (PartCondition, R): the crate keeps its
// health and shows it in white above the ENGINE / GEARBOX stencil.
[RequireComponent(typeof(CarryItem))]
public class SparePart : NetworkBehaviour, ICarriedUse
{
    public bool CanUse => true;
    public string UseText => "UNPACK " + PartName;
    public void Use() => Unpack();

    [Tooltip("What's inside (EngineUnit or GearboxUnit prefab).")]
    [SerializeField] private NetworkObject contents;

    private readonly NetworkVariable<float> health01 = new NetworkVariable<float>(1f);
    private CarryItem item;
    private TextMeshPro label;
    private int shownPercent = -1;

    public string PartName => item != null && item.Kind == ItemKind.GearboxPart ? "GEARBOX" : "ENGINE";
    public float Health01 => health01.Value;

    private void Awake() => item = GetComponent<CarryItem>();

    // Host.
    public void SetHealth01(float value)
    {
        if (IsServer) health01.Value = Mathf.Clamp01(value);
    }

    // Local player, while carrying this crate.
    public void Unpack()
    {
        if (IsSpawned) UnpackRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void UnpackRpc(RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (contents == null || item.State != ItemState.Carried || item.Carrier != sender)
            return;

        var spawned = Instantiate(contents, transform.position, transform.rotation);
        spawned.Spawn(false);   // can ride along to another map
        if (spawned.TryGetComponent<PartCondition>(out var condition)) condition.SetHealth01(health01.Value);
        item.Despawn();
        var part = spawned.GetComponent<CarryItem>();
        if (part != null)
            part.GiveTo(sender);
    }

    // ---- "64%" on the crate, above the stencil (only for a used part) ----

    private void LateUpdate()
    {
        int percent = Mathf.RoundToInt(health01.Value * 100f);
        bool show = IsSpawned && percent < 100;
        if (!show)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null) label = MakeLabel();
        if (label == null) return;
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        if (percent != shownPercent) { shownPercent = percent; label.text = percent + "%"; }
    }

    private TextMeshPro MakeLabel()
    {
        Transform stencil = null;
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name.Contains("Stencil")) { stencil = t; break; }
        if (stencil == null) return null;

        // The stencil is painted on one side of the crate (left or right): the text goes on the same
        // side, just above it, facing out.
        float side = Mathf.Sign(stencil.localPosition.x == 0f ? 1f : stencil.localPosition.x);
        var go = new GameObject("Health Label");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = stencil.localPosition + new Vector3(side * 0.004f, 0.075f, 0f);
        go.transform.localRotation = Quaternion.LookRotation(new Vector3(-side, 0f, 0f), Vector3.up);
        var t2 = go.AddComponent<TextMeshPro>();
        t2.fontSize = 0.7f;
        t2.fontStyle = FontStyles.Bold;
        t2.color = Color.white;
        t2.alignment = TextAlignmentOptions.Center;
        t2.textWrappingMode = TextWrappingModes.NoWrap;
        t2.rectTransform.sizeDelta = new Vector2(0.3f, 0.08f);
        t2.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return t2;
    }
}
