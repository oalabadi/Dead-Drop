using TMPro;
using Unity.Netcode;
using UnityEngine;

public enum PackageSize : byte { Small, Medium, Large }

// A delivery box. Takes damage from hard knocks while loose (drops, sliding around the van)
// and from van crashes while it sits on a shelf. Health is synced to everyone.
[RequireComponent(typeof(CarryItem))]
public class Package : NetworkBehaviour
{
    [SerializeField] private PackageSize size = PackageSize.Small;
    [SerializeField] private float maxHealth = 100f;

    [Header("Damage")]
    [Tooltip("Impacts slower than this (m/s) do nothing.")]
    [SerializeField] private float impactThreshold = 4f;
    [Tooltip("Damage per m/s above the threshold.")]
    [SerializeField] private float impactDamage = 8f;
    [Tooltip("Damage per m/s of a van crash while on a shelf.")]
    [SerializeField] private float crashDamage = 5f;
    [Tooltip("Print every damaging hit to the console (for tuning).")]
    [SerializeField] private bool logDamage;

    private readonly NetworkVariable<float> health = new NetworkVariable<float>(100f);
    // Handed over at a house: stays on the pad, nobody can pick it up again.
    private readonly NetworkVariable<bool> delivered = new NetworkVariable<bool>();
    public bool Delivered => delivered.Value;

    // Host.
    public void MarkDelivered() { if (IsServer) delivered.Value = true; }

    private Interactable interactable;
    private TextMeshPro label;
    private Renderer[] renderers;
    private int shownPercent = -1;

    private void LateUpdate()
    {
        if (delivered.Value && interactable != null && interactable.CanInteract) interactable.CanInteract = false;
        UpdateLabel();
    }

    // A damaged box shows how much is left ("64%") while it lies around, so a smaller pay isn't a surprise.
    private void UpdateLabel()
    {
        var cam = Camera.main;
        bool show = IsSpawned && IsDamaged && item.State == ItemState.Loose && cam != null
                    && (cam.transform.position - transform.position).sqrMagnitude < 100f;
        if (!show)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null) label = FloatingLabel.Make(name + " Health");
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
        int percent = Mathf.RoundToInt(Health01 * 100f);
        if (percent != shownPercent) { shownPercent = percent; label.text = percent + "%"; }
        FloatingLabel.PlaceAbove(label, transform, renderers, cam, 0.2f);
    }

    public override void OnDestroy()
    {
        if (label != null) Destroy(label.gameObject);
        base.OnDestroy();
    }
    private CarryItem item;

    public PackageSize Size => size;
    public float Health => health.Value;
    public float Health01 => maxHealth > 0f ? health.Value / maxHealth : 0f;
    public bool IsDamaged => health.Value < maxHealth - 0.5f;
    public CarryItem Item => item;

    private void Awake() { item = GetComponent<CarryItem>(); interactable = GetComponent<Interactable>(); renderers = GetComponentsInChildren<Renderer>(); }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;
        health.Value = maxHealth;
        if (VanController.Main != null)
            VanController.Main.Crashed += OnVanCrashed;
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && VanController.Main != null)
            VanController.Main.Crashed -= OnVanCrashed;
    }

    // Host only.
    public void Damage(float amount)
    {
        if (!IsServer || amount <= 0f) return;
        health.Value = Mathf.Max(0f, health.Value - amount);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!IsServer || item.State != ItemState.Loose || MapTravel.FadingHome || MapTravel.SummaryOpen) return;
        float speed = collision.relativeVelocity.magnitude;
        if (speed > impactThreshold)
        {
            Damage((speed - impactThreshold) * impactDamage);
            if (logDamage)
                Debug.Log($"{name} hit {collision.collider.name} at {speed:0.0} m/s, health {health.Value:0}");
        }
    }

    private void OnVanCrashed(float severity)
    {
        if (item.State == ItemState.Stowed)
            Damage(severity * crashDamage);
    }
}
