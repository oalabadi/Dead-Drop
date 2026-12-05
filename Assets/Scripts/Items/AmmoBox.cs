using Unity.Netcode;
using UnityEngine;

// Pistol rounds. A box from the shop holds 3; picking up another tops up the one in your
// inventory, so two boxes make a full magazine (as many rounds as the gun holds). Reload the gun
// with R, or hold the gun and look at a box on the ground to INSERT AMMO straight from it.
[RequireComponent(typeof(CarryItem))]
public class AmmoBox : NetworkBehaviour
{
    [SerializeField] private int startRounds = 3;
    [Tooltip("The box model, hidden once this holds more than a box (a full magazine).")]
    [SerializeField] private GameObject boxModel;
    [Tooltip("Shown instead of the box when this is a magazine.")]
    [SerializeField] private GameObject magModel;

    private readonly NetworkVariable<int> rounds = new NetworkVariable<int>();
    private CarryItem item;
    private Vector3 boxSize, boxCentre;

    public int Rounds => rounds.Value;
    public void SetRounds(int n) { if (IsServer) rounds.Value = Mathf.Clamp(n, 1, Pistol.Capacity); }
    public bool IsMag => rounds.Value > startRounds;
    public CarryItem Item => item;

    private void Awake() => item = GetComponent<CarryItem>();

    private void LateUpdate()
    {
        bool mag = IsSpawned && IsMag;
        if (magModel != null && magModel.activeSelf != mag) magModel.SetActive(mag);
        if (boxModel != null && boxModel.activeSelf == mag)
        {
            boxModel.SetActive(!mag);
            // the magazine lies flat, so the collider follows its shape
            var box = GetComponent<BoxCollider>();
            if (box != null)
            {
                if (boxSize == Vector3.zero) { boxSize = box.size; boxCentre = box.center; }
                box.size = mag ? new Vector3(0.06f, 0.026f, 0.12f) : boxSize;
                box.center = mag ? new Vector3(0f, 0.013f, 0f) : boxCentre;
            }
        }
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer && rounds.Value == 0) rounds.Value = startRounds;
    }

    // Host: move rounds from another box into this one (up to a full magazine).
    public void TakeFrom(AmmoBox other)
    {
        if (!IsServer || other == null || other == this) return;
        int n = Mathf.Min(other.rounds.Value, Pistol.Capacity - rounds.Value);
        if (n <= 0) return;
        rounds.Value += n;
        other.rounds.Value -= n;
    }

    // Host: take up to 'count' rounds out (gone when empty).
    public int Take(int count)
    {
        if (!IsServer) return 0;
        int n = Mathf.Min(count, rounds.Value);
        rounds.Value -= n;
        if (rounds.Value <= 0) item.Despawn();
        return n;
    }
}
