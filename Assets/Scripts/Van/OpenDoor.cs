using Unity.Netcode;
using UnityEngine;

// Works for sliding doors (moves to openedPos) and hinged doors (turns to openedRotation).
// Tick isRotating for hinged doors (driver/passenger, rear doors, hood, fuel flap...).
// The open/closed state is synced to every player through the network.
public class OpenDoor : NetworkBehaviour
{
    Vector3 originalPos;
    Quaternion originalRot;

    [Header("Sliding")]
    public Vector3 openedPos;

    [Header("Rotating")]
    public bool isRotating = false;
    [Tooltip("Local rotation (degrees) when open, e.g. (0, 80, 0) for a side door.")]
    public Vector3 openedRotation = new Vector3(0, 80, 0);

    public float smooth = 3;

    private readonly NetworkVariable<bool> open = new NetworkVariable<bool>(false);

    public bool isOpen => open.Value;

    private void Awake()
    {
        originalPos = transform.localPosition;
        originalRot = transform.localRotation;
    }

    // Hook this to the Interactable's OnInteract. Any player can call it.
    public void Open()
    {
        if (!IsSpawned)
            return;

        ToggleServerRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ToggleServerRpc() => open.Value = !open.Value;

    // Host only: force the door open or shut (e.g. the driver door closes when someone sits down).
    public void SetOpen(bool value)
    {
        if (IsServer)
            open.Value = value;
    }

    [Header("Prompt")]
    [Tooltip("Shown on the door's Interactable while closed / open.")]
    [SerializeField] private string openText = "OPEN";
    [SerializeField] private string closeText = "CLOSE";
    private Interactable prompt;
    private bool promptSearched;

    private void LateUpdate()
    {
        // OPEN while shut, CLOSE while open.
        if (!promptSearched)
        {
            promptSearched = true;
            prompt = GetComponent<Interactable>();
            if (prompt == null) prompt = GetComponentInChildren<Interactable>();
            // "OPEN HOOD" -> "CLOSE HOOD", "OPEN GATE" -> "CLOSE GATE"...
            if (prompt != null && prompt.PromptText.StartsWith("OPEN"))
            {
                openText = prompt.PromptText;
                closeText = "CLOSE" + openText.Substring(4);
            }
        }
        if (prompt != null && IsSpawned)
        {
            string want = isOpen ? closeText : openText;
            if (prompt.PromptText != want) prompt.PromptText = want;
        }

        float t = smooth * Time.deltaTime;

        if (isRotating)
        {
            var target = isOpen ? originalRot * Quaternion.Euler(openedRotation) : originalRot;
            transform.localRotation = Quaternion.Slerp(transform.localRotation, target, t);
        }
        else
        {
            var target = isOpen ? openedPos : originalPos;
            transform.localPosition = Vector3.Lerp(transform.localPosition, target, t);
        }
    }
}
