using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// Local player only. Knows what you're carrying, drops it (Drop key), turns it (Rotate key),
// and finds where it would go when you look at a shelf. A see-through ghost shows the spot:
// green = fits, red = no room. PlayerInteractor shows the prompt and calls TryPlace on interact.
[DefaultExecutionOrder(150)]   // after the camera has been placed, before the interactor (200)
public class ItemCarrier : MonoBehaviour
{
    public static ItemCarrier Local { get; private set; }

    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private Camera playerCamera;
    [SerializeField] private float reach = 2.2f;
    [Tooltip("Furthest you can drop an item from your eyes (m).")]
    [SerializeField] private float dropReach = 1.8f;

    [Header("Placement ghost")]
    [SerializeField] private Transform ghost;
    [SerializeField] private Renderer ghostRenderer;
    [SerializeField] private Color fitColor = new Color(0.3f, 1f, 0.4f, 0.35f);
    [SerializeField] private Color blockedColor = new Color(1f, 0.25f, 0.2f, 0.35f);

    private InputAction dropAction, rotateAction;
    private bool rotated;
    private ItemShelf targetShelf;
    private int targetX, targetZ;
    private bool targetFits;
    private MaterialPropertyBlock block;

    public CarryItem Carried { get; private set; }
    // Holding something usable (crate: UNPACK, food: EAT, ammo: LOAD GUN): interact uses it.
    private ICarriedUse Usable => Carried != null ? Carried.GetComponent<ICarriedUse>() : null;
    public bool CanUnpack => Usable != null && Usable.CanUse;
    public string UnpackText => CanUnpack ? Usable.UseText : "";

    public void Unpack()
    {
        if (CanUnpack) Usable.Use();
    }

    // Extra hint while holding something (e.g. the gun's ammo).
    public string HeldHint => Carried != null && Carried.TryGetComponent<IHeldHint>(out var h) ? h.Hint : null;
    public bool IsCarrying => Carried != null;
    public bool AimingAtShelf => targetShelf != null;
    public bool CanPlace => targetShelf != null && targetFits;

    private void Awake()
    {
        dropAction = inputActions.FindAction("Player/Drop", true);
        rotateAction = inputActions.FindAction("Player/RotateItem", true);
        block = new MaterialPropertyBlock();
        if (ghost != null) ghost.gameObject.SetActive(false);
    }

    private void OnEnable() => Local = this;

    private void OnDisable()
    {
        if (Local == this) Local = null;
        ShowGhost(false);
    }

    private void LateUpdate()
    {
        Carried = FindCarried();
        targetShelf = null;

        if (Carried == null || PauseMenu.Blocked)
        {
            ShowGhost(false);
            return;
        }

        if (rotateAction.WasPressedThisFrame() && Carried.Kind != ItemKind.Pistol)   // R reloads the gun
            rotated = !rotated;

        if (dropAction.WasPressedThisFrame())
        {
            DropCarried();
            ShowGhost(false);
            return;
        }

        FindShelfSpot();
    }

    // Put it on the shelf you're looking at. Returns false if there's no room there.
    public bool TryPlace()
    {
        if (!CanPlace) return false;
        Carried.Stow(targetShelf.Id, targetX, targetZ, rotated);
        ShowGhost(false);
        return true;
    }

    private void DropCarried()
    {
        // Drop it where you're looking: sweep the box out from your eyes along your view and stop just
        // before the first thing it would touch (floor, wall, shelf...), up to arm's reach. Never inside
        // anything, and never under your own feet. Everything is in the van's physics space if you're in it.
        var size = Carried.Size;
        var van = VanRider.Local != null ? VanRider.Local.Van : null;
        var cam = playerCamera != null ? playerCamera : Camera.main;
        Vector3 ToPhysics(Vector3 p) => van != null ? van.LocalToPhysics(van.transform.InverseTransformPoint(p)) : p;
        Vector3 DirToPhysics(Vector3 d) => van != null ? van.PhysicsRotation * (Quaternion.Inverse(van.transform.rotation) * d) : d;

        var yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        var rot = van != null ? van.PhysicsRotation * (Quaternion.Inverse(van.transform.rotation) * yaw) : yaw;
        var half = size * 0.48f;

        Vector3 eye = ToPhysics(cam != null ? cam.transform.position : transform.position + Vector3.up * 1.3f);
        Vector3 look = DirToPhysics(cam != null ? cam.transform.forward : transform.forward).normalized;

        Vector3 centre = Physics.BoxCast(eye, half, look, out var hit, rot, dropReach, ~0, QueryTriggerInteraction.Ignore)
            ? eye + look * Mathf.Max(0f, hit.distance - 0.02f)
            : eye + look * dropReach;

        // Looking down at your feet: keep it a step in front of you instead.
        Vector3 feet = ToPhysics(transform.position);
        Vector3 flat = Vector3.ProjectOnPlane(centre - feet, Vector3.up);
        float minAway = 0.3f + Mathf.Max(size.x, size.z) * 0.5f + 0.05f;
        if (flat.magnitude < minAway)
        {
            Vector3 forward = Vector3.ProjectOnPlane(look, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = DirToPhysics(transform.forward);
            Vector3 target = feet + forward * minAway + Vector3.up * (size.y * 0.5f + 0.15f);
            Vector3 dir = target - eye;
            float dist = dir.magnitude;
            centre = Physics.BoxCast(eye, half, dir / dist, out var hit2, rot, dist, ~0, QueryTriggerInteraction.Ignore)
                ? eye + dir / dist * Mathf.Max(0f, hit2.distance - 0.02f)
                : target;
        }

        Carried.Drop(centre - rot * new Vector3(0f, size.y * 0.5f, 0f), rot);
    }

    private void FindShelfSpot()
    {
        var cam = playerCamera != null ? playerCamera : Camera.main;
        if (cam == null) { ShowGhost(false); return; }

        var ray = new Ray(cam.transform.position, cam.transform.forward);

        // Anything solid in the way? (the van's colliders are where it physically is)
        var van = VanRider.Local != null ? VanRider.Local.Van : null;
        var physicsRay = van != null ? van.ToPhysicsRay(ray) : ray;
        float blocked = reach;
        foreach (var hit in Physics.RaycastAll(physicsRay, reach, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<ItemShelf>() != null)
                continue;
            if (hit.distance < blocked) blocked = hit.distance;
        }

        // Shelves are tested in the drawn (visual) space, same as the camera.
        float best = float.MaxValue;
        Vector3 bestPoint = default;
        foreach (var shelf in ItemShelf.All)
        {
            if (!shelf.Takes(Carried)) continue;
            if (shelf.RayHit(ray, out float d, out var local) && d <= reach && d <= blocked + 0.15f && d < best)
            {
                best = d;
                targetShelf = shelf;
                bestPoint = local;
            }
        }

        if (targetShelf == null) { ShowGhost(false); return; }

        targetShelf.CellAt(bestPoint, Carried, rotated, out targetX, out targetZ);
        // The ghost sits on top of whatever is already there (stacking); red if it would poke out the top.
        targetFits = targetShelf.Fits(Carried, targetX, targetZ, rotated, Carried, out float stackBase);

        if (ghost != null)
        {
            targetShelf.WorldSpot(Carried, targetX, targetZ, rotated, stackBase, out var pos, out var rot);
            var size = Carried.Size;
            ghost.SetPositionAndRotation(pos + rot * new Vector3(0f, size.y * 0.5f, 0f), rot);
            ghost.localScale = size;
            if (ghostRenderer != null)
            {
                block.SetColor("_BaseColor", targetFits ? fitColor : blockedColor);
                ghostRenderer.SetPropertyBlock(block);
            }
            ShowGhost(true);
        }
    }

    private void ShowGhost(bool on)
    {
        if (ghost != null && ghost.gameObject.activeSelf != on)
            ghost.gameObject.SetActive(on);
    }

    private static CarryItem FindCarried()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return null;
        foreach (var item in CarryItem.All)
        {
            if (item.IsCarriedByMe)
                return item;
        }
        return null;
    }
}
