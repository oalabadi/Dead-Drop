using Unity.Netcode;
using UnityEngine;

// When the tank runs dry and there's no fuel can around the van, a last-chance countdown starts.
// The moment anyone picks up a fuel can, it stops. If it reaches 0 the van explodes: game over.
public class VanFuelEmergency : NetworkBehaviour
{
    public static VanFuelEmergency Instance { get; private set; }

    [SerializeField] private VanController van;
    [Tooltip("A fuel can this close to the van (inside, on the ground nearby...) counts as 'fuel nearby'.")]
    [SerializeField] private float checkRadius = 8f;
    [SerializeField] private float countdown = 60f;

    [Header("Explosion")]
    [Tooltip("Placeholder effect switched on for everyone when the van blows.")]
    [SerializeField] private GameObject explosion;
    [SerializeField] private float blastSpeed = 7f;
    [SerializeField] private string gameOverReason = "The van ran out of fuel and exploded";

    private readonly NetworkVariable<bool> noFuelNearby = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> counting = new NetworkVariable<bool>();
    private readonly NetworkVariable<double> endTime = new NetworkVariable<double>();
    private readonly NetworkVariable<bool> exploded = new NetworkVariable<bool>();

    public bool NoFuelNearby => noFuelNearby.Value;
    public bool IsCounting => counting.Value;
    public bool HasExploded => exploded.Value;
    public double TimeLeft => counting.Value && IsSpawned ? System.Math.Max(0.0, endTime.Value - NetworkManager.ServerTime.Time) : 0.0;

    private void Awake() => Instance = this;

    public override void OnNetworkSpawn()
    {
        exploded.OnValueChanged += OnExplodedChanged;
        if (explosion != null) explosion.SetActive(false);
        if (IsServer)
        {
            van.RanOutOfFuel += OnTankEmpty;
            van.Refueled += OnRefueled;
        }
    }

    public override void OnNetworkDespawn()
    {
        exploded.OnValueChanged -= OnExplodedChanged;
        if (IsServer)
        {
            van.RanOutOfFuel -= OnTankEmpty;
            van.Refueled -= OnRefueled;
        }
    }

    private void OnTankEmpty()
    {
        if (exploded.Value) return;
        bool fuelAround = FuelCanNearby();
        noFuelNearby.Value = !fuelAround;
        if (!fuelAround)
        {
            endTime.Value = NetworkManager.ServerTime.Time + countdown;
            counting.Value = true;
        }
    }

    private void OnRefueled()
    {
        counting.Value = false;
        noFuelNearby.Value = false;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || !counting.Value)
            return;

        // Someone found a can and grabbed it: stop the clock.
        foreach (var item in CarryItem.All)
        {
            if (item.Kind == ItemKind.FuelCan && item.State == ItemState.Carried)
            {
                counting.Value = false;
                noFuelNearby.Value = false;
                return;
            }
        }

        if (NetworkManager.ServerTime.Time >= endTime.Value)
            Explode();
    }

    private bool FuelCanNearby()
    {
        foreach (var item in CarryItem.All)
        {
            if (item.Kind == ItemKind.FuelCan && Vector3.Distance(item.transform.position, van.transform.position) <= checkRadius)
                return true;
        }
        return false;
    }

    // Host. Also callable for testing.
    public void Explode() => Explode(null);

    // Host. Blows the van up (also used by the quota highway) and ends the run.
    public void Explode(string reason)
    {
        if (!IsServer || exploded.Value) return;
        counting.Value = false;
        exploded.Value = true;
        van.Blast(blastSpeed);
        if (GameState.Instance != null)
            GameState.Instance.EndGame(string.IsNullOrEmpty(reason) ? gameOverReason : reason);
        // Anyone in or near the van goes with it.
        PlayerHealth.Explosion(van.transform.position + Vector3.up, 7f, 16f, 16f);
    }

    private void OnExplodedChanged(bool before, bool now)
    {
        if (now && explosion != null)
        {
            explosion.SetActive(false);
            explosion.SetActive(true);   // the flash plays once and hides itself
        }
    }
}
