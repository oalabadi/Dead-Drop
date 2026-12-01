using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// The job board. The host makes the offers, the controller accepts one from the van's
// computer, and the clock starts right away. Run out of time and the team pays a penalty.
// Houses aren't built yet: call CompleteActive() on the host when a delivery is done.
public class MissionManager : NetworkBehaviour
{
    public static MissionManager Instance { get; private set; }

    [SerializeField] private int offerCount = 4;

    [Header("Timer")]
    [Tooltip("Average driving speed the timer assumes (m/s).")]
    [SerializeField] private float assumedSpeed = 7f;
    [SerializeField] private float baseTime = 60f;
    [SerializeField] private float timePerPackage = 20f;

    [Header("Money")]
    [Tooltip("Share of the reward lost when a job runs out of time or is abandoned.")]
    [SerializeField, Range(0f, 1f)] private float failPenalty = 0.5f;

    private NetworkList<MissionData> offers;
    private readonly NetworkVariable<MissionData> active = new NetworkVariable<MissionData>();
    private readonly NetworkVariable<bool> hasActive = new NetworkVariable<bool>();
    private readonly NetworkVariable<double> deadline = new NetworkVariable<double>();
    private readonly NetworkVariable<FixedString128Bytes> lastMessage = new NetworkVariable<FixedString128Bytes>();
    private readonly NetworkVariable<bool> mapPrinted = new NetworkVariable<bool>();

    private int nextId = 1;

    public NetworkList<MissionData> Offers => offers;
    public bool HasActive => hasActive.Value;
    public MissionData Active => active.Value;
    public double TimeLeft => hasActive.Value && IsSpawned ? System.Math.Max(0.0, deadline.Value - NetworkManager.ServerTime.Time) : 0.0;
    public string LastMessage => lastMessage.Value.ToString();
    // The controller pressed PRINT MAP for the current delivery (the map itself comes later).
    public bool MapPrinted => mapPrinted.Value;
    public int PenaltyFor(MissionData m) => Mathf.RoundToInt(m.Reward * failPenalty);

    private void Awake()
    {
        Instance = this;
        offers = new NetworkList<MissionData>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
            FillOffers();
    }

    private void Update()
    {
        if (IsSpawned && IsServer && hasActive.Value && NetworkManager.ServerTime.Time >= deadline.Value)
            FailActive("Out of time");
    }

    // ---------- requests from the computer ----------

    public void Accept(int missionId)
    {
        if (IsSpawned) AcceptRpc(missionId);
    }

    public void Abandon()
    {
        if (IsSpawned) AbandonRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void AcceptRpc(int missionId, RpcParams rpcParams = default)
    {
        if (hasActive.Value || !IsController(rpcParams.Receive.SenderClientId))
            return;

        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].Id != missionId)
                continue;

            var m = offers[i];
            active.Value = m;
            deadline.Value = NetworkManager.ServerTime.Time + m.TimeLimit;
            hasActive.Value = true;
            mapPrinted.Value = false;
            offers.RemoveAt(i);
            offers.Add(Generate());
            lastMessage.Value = "Delivery accepted: house " + m.House;
            return;
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void AbandonRpc(RpcParams rpcParams = default)
    {
        if (hasActive.Value && IsController(rpcParams.Receive.SenderClientId))
            FailActive("Abandoned");
    }

    public void PrintMap()
    {
        if (IsSpawned) PrintMapRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void PrintMapRpc(RpcParams rpcParams = default)
    {
        if (!hasActive.Value || mapPrinted.Value || !IsController(rpcParams.Receive.SenderClientId))
            return;
        mapPrinted.Value = true;
        lastMessage.Value = "Map printed for house " + active.Value.House;
    }

    // ---------- host ----------

    // Call this when the delivery (or return) is done.
    public void CompleteActive()
    {
        if (!IsServer || !hasActive.Value)
            return;
        var m = active.Value;
        hasActive.Value = false;
        if (GameState.Instance != null)
        {
            GameState.Instance.AddMoney(m.Reward);
            GameState.Instance.AddDelivery();
        }
        lastMessage.Value = "Delivered to house " + m.House + ": +" + GameState.FormatMoney(m.Reward);
        if (GameState.Instance != null) GameState.Instance.SaveNow();   // between deliveries: save
    }

    private void FailActive(string why)
    {
        var m = active.Value;
        hasActive.Value = false;
        int penalty = PenaltyFor(m);
        if (GameState.Instance != null)
            GameState.Instance.AddMoney(-penalty);
        lastMessage.Value = why + ": house " + m.House + " -" + GameState.FormatMoney(penalty);
        if (GameState.Instance != null) GameState.Instance.SaveNow();   // between deliveries: save
    }

    private void FillOffers()
    {
        while (offers.Count < offerCount)
            offers.Add(Generate());
    }

    private MissionData Generate()
    {
        var m = new MissionData
        {
            Id = nextId++,
            House = (short)Random.Range(1, 100),
            Type = Random.value < 0.8f ? MissionType.Deliver : MissionType.Return,
            Distance = Mathf.Round(Random.Range(300f, 3000f) / 50f) * 50f,
        };

        if (m.Type == MissionType.Deliver)
        {
            m.Small = (byte)Random.Range(0, 3);
            m.Medium = (byte)Random.Range(0, 3);
            m.Large = (byte)Random.Range(0, 2);
            if (m.PackageCount == 0) m.Small = 1;
        }
        else
        {
            // One package to bring back; it pays when it's unloaded at the factory.
            int size = Random.Range(0, 3);
            if (size == 0) m.Small = 1; else if (size == 1) m.Medium = 1; else m.Large = 1;
        }

        float score = m.Distance / 1000f + m.PackageCount * 0.35f;
        m.Difficulty = (byte)(score < 1.2f ? 1 : score < 2.2f ? 2 : 3);

        float time = baseTime + m.Distance / assumedSpeed + m.PackageCount * timePerPackage;
        m.TimeLimit = Mathf.Ceil(time / 10f) * 10f;

        float pay = 40f + m.Small * 20f + m.Medium * 35f + m.Large * 55f + m.Distance * 0.06f;
        pay *= 1f + 0.25f * (m.Difficulty - 1);
        if (m.Type == MissionType.Return) pay *= 0.8f;
        m.Reward = Mathf.RoundToInt(pay / 5f) * 5;
        return m;
    }

    public static bool IsController(ulong clientId)
    {
        foreach (var seat in FindObjectsByType<VanSeat>(FindObjectsSortMode.None))
        {
            if (seat.Role == VanSeat.SeatRole.Controller && seat.Occupant == clientId)
                return true;
        }
        return false;
    }
}
