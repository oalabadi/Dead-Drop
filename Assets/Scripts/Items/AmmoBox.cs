using Unity.Netcode;
using UnityEngine;

// Pistol rounds. A box from the shop holds 3; picking up another tops up the one in your
// inventory, so two boxes make a full magazine (as many rounds as the gun holds). Reload the gun
// with R, or hold the gun and look at a box on the ground to INSERT AMMO straight from it.
[RequireComponent(typeof(CarryItem))]
public class AmmoBox : NetworkBehaviour
{
    [SerializeField] private int startRounds = 3;

    private readonly NetworkVariable<int> rounds = new NetworkVariable<int>();
    private CarryItem item;

    public int Rounds => rounds.Value;
    public void SetRounds(int n) { if (IsServer) rounds.Value = Mathf.Clamp(n, 1, Pistol.Capacity); }
    public bool IsMag => rounds.Value > startRounds;
    public CarryItem Item => item;

    private void Awake() => item = GetComponent<CarryItem>();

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
