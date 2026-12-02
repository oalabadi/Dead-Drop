using Unity.Netcode;
using UnityEngine;

// The revive machine (bought in the shop). Carry it like a crate and drop it anywhere. While it's
// standing on its own, use its screen to open a menu and pick which dead player comes back; they
// stand up right in front of it.
[RequireComponent(typeof(CarryItem))]
public class ReviveStation : NetworkBehaviour
{
    [Tooltip("The screen / panel players look at to open the menu (its own Interactable, child object).")]
    [SerializeField] private Interactable panel;
    [Tooltip("Where the revived player appears, in front of the machine (local space).")]
    [SerializeField] private Vector3 spawnOffset = new Vector3(0f, 0f, 1.1f);
    [Tooltip("You have to be this close to use it (m).")]
    [SerializeField] private float useRange = 4f;
    [Tooltip("Glows while it's ready (optional).")]
    [SerializeField] private Renderer glow;

    private CarryItem item;
    private MaterialPropertyBlock block;
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    public float UseRange => useRange;
    // Standing on its own (not held, not on a shelf).
    public bool Standing => IsSpawned && item.State == ItemState.Loose;

    private void Awake()
    {
        item = GetComponent<CarryItem>();
        block = new MaterialPropertyBlock();
        if (panel != null) panel.OnInteract.AddListener(OpenMenu);
    }

    private void Update()
    {
        if (!IsSpawned) return;
        bool standing = Standing;
        if (panel != null) panel.CanInteract = standing;
        if (glow != null)
        {
            bool someoneDead = AnyoneDead();
            var c = !standing ? new Color(0.1f, 0.1f, 0.1f) : someoneDead ? new Color(0.2f, 1f, 0.45f) : new Color(0.1f, 0.35f, 0.18f);
            glow.GetPropertyBlock(block);
            block.SetColor(BaseColor, c);
            block.SetColor(EmissionColor, c * (someoneDead && standing ? 2.5f + Mathf.Sin(Time.time * 4f) : 0.6f));
            glow.SetPropertyBlock(block);
        }
    }

    public static bool AnyoneDead()
    {
        foreach (var p in PlayerHealth.All)
            if (p != null && p.IsSpawned && p.IsDead) return true;
        return false;
    }

    private void OpenMenu()
    {
        if (Standing && PlayerHealth.Local != null && !PlayerHealth.Local.IsDead) ReviveMenu.Open(this);
    }

    // Local player picked someone in the menu.
    public void RequestRevive(ulong clientId)
    {
        if (IsSpawned) ReviveRpc(clientId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ReviveRpc(ulong clientId, RpcParams rpcParams = default)
    {
        if (!Standing) return;
        var user = PlayerHealth.PlayerOf(rpcParams.Receive.SenderClientId);
        if (user == null || !user.TryGetComponent<PlayerHealth>(out var userHealth) || userHealth.IsDead) return;
        if (Vector3.Distance(user.transform.position, transform.position) > useRange + 1f) return;

        var target = PlayerHealth.PlayerOf(clientId);
        if (target == null || !target.TryGetComponent<PlayerHealth>(out var health) || !health.IsDead) return;

        // In front of the machine, flat, on the ground, facing away from it.
        float yaw = transform.eulerAngles.y;
        var flat = Quaternion.Euler(0f, yaw, 0f);
        var pos = transform.position + flat * spawnOffset;
        if (Physics.Raycast(pos + Vector3.up * 2f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            pos = hit.point + Vector3.up * 0.05f;
        health.ReviveAt(pos, yaw);
    }
}
