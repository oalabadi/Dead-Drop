using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// The player's name floating above their head, for everyone else (you don't see your own).
// The owner sends the name typed on the Play page (none = "Player N"); hidden while dead.
public class PlayerNameTag : NetworkBehaviour
{
    [SerializeField] private float height = 2.05f;
    [SerializeField] private float fontSize = 2.2f;
    [Tooltip("Hidden beyond this distance (m).")]
    [SerializeField] private float maxDistance = 30f;

    private readonly NetworkVariable<FixedString32Bytes> playerName = new NetworkVariable<FixedString32Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private TextMeshPro label;
    private PlayerHealth health;
    private GameObject micIcon;

    public string Name => playerName.Value.ToString();

    // Name of a player by client id ("" if unknown).
    public static string Of(ulong clientId)
    {
        var p = PlayerHealth.PlayerOf(clientId);
        var tag = p != null ? p.GetComponent<PlayerNameTag>() : null;
        return tag != null ? tag.Name : "";
    }

    public override void OnNetworkSpawn()
    {
        health = GetComponent<PlayerHealth>();
        // The host decides the name: the one you typed, or "Player N" by join order.
        if (IsOwner) SetNameRpc(new FixedString32Bytes(PlayerName.Get()));
        if (IsOwner) return;   // no tag over your own head

        var go = new GameObject("Name Tag");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * height;
        label = go.AddComponent<TextMeshPro>();
        label.fontSize = fontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.color = Color.white;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color32(0, 0, 0, 200);
        label.rectTransform.sizeDelta = new Vector2(4f, 0.6f);
        label.text = Name;
        playerName.OnValueChanged += (a, b) => { if (label != null) label.text = b.ToString(); };
        micIcon = MicIcon.Make(label.transform, 0.36f);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetNameRpc(FixedString32Bytes typed)
    {
        playerName.Value = new FixedString32Bytes(PlayerName.Resolve(typed.ToString(), OwnerClientId));
    }

    private void LateUpdate()
    {
        if (label == null) return;
        var cam = Camera.main;
        bool show = cam != null && (health == null || !health.IsDead) && label.text.Length > 0
                    && (cam.transform.position - label.transform.position).sqrMagnitude < maxDistance * maxDistance;
        if (label.gameObject.activeSelf != show) label.gameObject.SetActive(show);
        if (show) label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position);
        if (micIcon != null) MicIcon.Show(micIcon, show && VoiceChat.Instance != null && VoiceChat.Instance.IsSpeaking(OwnerClientId));
    }
}
