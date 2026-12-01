using UnityEngine;
using UnityEngine.Events;

// Put this on any object the player can use (door, seat, package, computer...).
// The object (or one of its children) needs a collider so the player's look ray can hit it.
public class Interactable : MonoBehaviour
{
    [Tooltip("Shown after the key, e.g. OPEN gives \"[E] OPEN\".")]
    [SerializeField] private string promptText = "OPEN";

    [Tooltip("Turn off to hide the prompt and block interaction (locked door, used item...).")]
    [SerializeField] private bool canInteract = true;

    [Tooltip("What happens when the player presses the interact key on this object.")]
    [SerializeField] private UnityEvent onInteract = new UnityEvent();

    [Tooltip("Only shows up while the player is holding this kind of item (e.g. the fuel cap needs a fuel can).")]
    [SerializeField] private bool needsItemInHands;
    [SerializeField] private ItemKind neededItem = ItemKind.FuelCan;

    // False while the player isn't holding the item this needs.
    public bool IsUsableNow
    {
        get
        {
            if (!needsItemInHands) return true;
            var carrier = ItemCarrier.Local;
            return carrier != null && carrier.Carried != null && carrier.Carried.Kind == neededItem;
        }
    }

    public string PromptText
    {
        get => promptText;
        set => promptText = value;
    }

    public bool CanInteract
    {
        get => canInteract && isActiveAndEnabled;
        set => canInteract = value;
    }

    public UnityEvent OnInteract => onInteract;

    public void Interact()
    {
        if (!CanInteract)
            return;

        onInteract.Invoke();
    }
}
