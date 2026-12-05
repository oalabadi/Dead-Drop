using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// The job board. The host makes the offers, the controller accepts one from the van's
// computer, and the clock starts right away. Run out of time and the team pays a penalty.
// Deliver: drop the packages one at a time on the house's wooden drop pad (DeliveryHouse). Partial
// drops count; SUBMIT at the drop sign with at least one box pays that share of the reward (less for
// damaged boxes). Run out of time = red "TIMER RAN OUT" for everyone.
// Return: 2-3 packages wait on the pad; picking them all up stops the clock, van shelves finish it (failing
// the job removes it). Jobs can't start at the factory.
public class MissionManager : NetworkBehaviour
{
    public static MissionManager Instance { get; private set; }

    [SerializeField] private int offerCount = 4;

    [Header("Timer")]
    [Tooltip("Average driving speed the timer assumes (m/s).")]
    [SerializeField] private float assumedSpeed = 7f;
    [SerializeField] private float baseTime = 60f;
    [SerializeField] private float timePerPackage = 20f;

    [Header("Houses")]
    [Tooltip("Houses per map (numbers 1..N), used when the houses aren't loaded (at the factory).")]
    [SerializeField] private int forestHouses = 59;
    [Tooltip("Packages put on the pad for return jobs.")]
    [SerializeField] private NetworkObject smallPackage;
    [SerializeField] private NetworkObject mediumPackage;
    [SerializeField] private NetworkObject largePackage;
    [Tooltip("Base pay of a job is random in this range (dollars).")]
    [SerializeField] private Vector2 rewardRange = new Vector2(20f, 36f);
    [Tooltip("Pay for a fully smashed box, as a share of its part of the reward.")]
    [SerializeField, Range(0f, 1f)] private float brokenPay = 0.4f;

    [Header("Money")]
    [Tooltip("Share of the reward lost when a job runs out of time or is abandoned.")]
    [SerializeField, Range(0f, 1f)] private float failPenalty = 0.5f;

    private NetworkList<MissionData> offers;
    private readonly NetworkVariable<MissionData> active = new NetworkVariable<MissionData>();
    private readonly NetworkVariable<bool> hasActive = new NetworkVariable<bool>();
    private readonly NetworkVariable<double> deadline = new NetworkVariable<double>();
    // Pickup jobs: the clock stops (at this many seconds left) once someone picks the package up.
    private readonly NetworkVariable<bool> clockStopped = new NetworkVariable<bool>();
    private readonly NetworkVariable<double> stoppedLeft = new NetworkVariable<double>();
    private readonly NetworkVariable<FixedString128Bytes> lastMessage = new NetworkVariable<FixedString128Bytes>();
    private readonly NetworkVariable<bool> mapPrinted = new NetworkVariable<bool>();
    // Where the van was (world x, z) and on which map when the map was printed: the "you are here" circle.
    private readonly NetworkVariable<Vector2> printedAt = new NetworkVariable<Vector2>();
    private readonly NetworkVariable<FixedString32Bytes> printedScene = new NetworkVariable<FixedString32Bytes>();

    // Progress on the current job: packages already on the pad (Deliver) / picked up (Return).
    private readonly NetworkVariable<byte> doneSmall = new NetworkVariable<byte>();
    private readonly NetworkVariable<byte> doneMedium = new NetworkVariable<byte>();
    private readonly NetworkVariable<byte> doneLarge = new NetworkVariable<byte>();
    private float healthSum;            // host: condition of the boxes delivered so far
    private readonly List<CarryItem> returnBoxes = new List<CarryItem>();   // host: the boxes waiting on the pad (Return jobs)
    // Return jobs: boxes from the pad already on a van shelf.
    private readonly NetworkVariable<byte> returnStowed = new NetworkVariable<byte>();
    public int ReturnStowed => returnStowed.Value;

    public int DoneCount => doneSmall.Value + doneMedium.Value + doneLarge.Value;

    // ---- what the van computer is showing (the controller drives it, everyone sees the same) ----
    private readonly NetworkVariable<byte> screenTab = new NetworkVariable<byte>();
    private readonly NetworkVariable<int> screenOffer = new NetworkVariable<int>();
    public int ScreenTab => screenTab.Value;
    public int ScreenOffer => screenOffer.Value;

    public void SetScreen(int tab, int offerId)
    {
        if (IsSpawned) SetScreenRpc((byte)tab, offerId);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SetScreenRpc(byte tab, int offerId, RpcParams rpcParams = default)
    {
        if (!IsController(rpcParams.Receive.SenderClientId)) return;
        screenTab.Value = tab;
        screenOffer.Value = offerId;
    }

    // ---- REFRESH on the deliveries list: a whole new board, a few times a day ----
    [Tooltip("Board refreshes per day.")]
    [SerializeField] private int refreshesPerDay = 2;
    private readonly NetworkVariable<byte> refreshesLeft = new NetworkVariable<byte>(2);
    private int refillDay = -1;
    public int RefreshesLeft => refreshesLeft.Value;
    public int RefreshesPerDay => refreshesPerDay;

    public void RefreshBoard()
    {
        if (IsSpawned) RefreshBoardRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RefreshBoardRpc(RpcParams rpcParams = default)
    {
        if (hasActive.Value || refreshesLeft.Value == 0 || !IsController(rpcParams.Receive.SenderClientId)) return;

        // Remember the old board so the new one is different: other houses, other box mixes.
        var oldHouses = new HashSet<int>();
        var oldMixes = new HashSet<int>();
        foreach (var o in offers) { oldHouses.Add(o.House); oldMixes.Add(Mix(o)); }

        offers.Clear();
        avoidHouses = oldHouses;
        var mixes = new HashSet<int>();
        for (int n = 0; n < offerCount; n++)
        {
            MissionData best = default;
            for (int tries = 0; tries < 40; tries++)
            {
                best = Generate();
                int mix = Mix(best);
                if (!oldMixes.Contains(mix) && !mixes.Contains(mix)) break;
            }
            mixes.Add(Mix(best));
            offers.Add(best);
        }
        avoidHouses = null;
        offersUseHouses = DeliveryHouse.All.Count > 0;
        refreshesLeft.Value = (byte)(refreshesLeft.Value - 1);
        screenOffer.Value = 0;
        Message = "New deliveries loaded (" + refreshesLeft.Value + "/" + refreshesPerDay + " refreshes left today)";
    }

    // Type + box counts in one number (two offers with the same mix look the same to players).
    private static int Mix(MissionData m) => (int)m.Type * 1000 + m.Small * 100 + m.Medium * 10 + m.Large;
    private HashSet<int> avoidHouses;   // host: houses the new board shouldn't reuse

    public Vector2 PrintedAt => printedAt.Value;
    public string PrintedScene => printedScene.Value.ToString();

    private int nextId = 1;

    public NetworkList<MissionData> Offers => offers;
    public bool HasActive => hasActive.Value;
    public MissionData Active => active.Value;
    public double TimeLeft => !hasActive.Value || !IsSpawned ? 0.0
        : clockStopped.Value ? stoppedLeft.Value
        : System.Math.Max(0.0, deadline.Value - NetworkManager.ServerTime.Time);
    public bool ClockStopped => hasActive.Value && clockStopped.Value;
    // The line at the bottom of the computer screen. Gone 10 s after it was set (same for everyone).
    public string LastMessage => IsSpawned && NetworkManager.ServerTime.Time - messageTime.Value <= MessageSeconds ? lastMessage.Value.ToString() : "";
    private const double MessageSeconds = 10.0;
    private readonly NetworkVariable<double> messageTime = new NetworkVariable<double>(-100.0);
    // Host.
    private string Message
    {
        set
        {
            if (value != null && value.Length > 120) value = value.Substring(0, 120);
            lastMessage.Value = value;
            messageTime.Value = NetworkManager.ServerTime.Time;
        }
    }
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
        if (!IsSpawned || !IsServer)
            return;
        // A new day: the board refreshes come back.
        var gs = GameState.Instance;
        if (gs != null && gs.IsSpawned && gs.Day != refillDay)
        {
            refillDay = gs.Day;
            refreshesLeft.Value = (byte)Mathf.Clamp(refreshesPerDay, 0, 255);
        }
        // Arrived on a map: make fresh offers with its real houses and distances.
        if (DeliveryHouse.All.Count == 0) offersUseHouses = false;
        else if (!hasActive.Value && !offersUseHouses && DeliveryHouse.All.Count > 0 && VanController.Main != null && !MapTravel.Traveling)
        {
            offers.Clear();
            FillOffers();
        }
        if (!hasActive.Value)
            return;
        if (!clockStopped.Value && NetworkManager.ServerTime.Time >= deadline.Value)
        {
            FailActive("Out of time");
            return;
        }
        if (active.Value.Type == MissionType.Deliver) CheckDropPad();
        else CheckReturnBox();
    }

    // Host: count the boxes on the house's pad that the order needs (they stay there until the
    // delivery is submitted at the drop sign). The sign shows the count to everyone.
    private readonly List<Package> onPad = new List<Package>();
    private float nextPadCheck;

    private void CheckDropPad()
    {
        if (Time.time < nextPadCheck) return;
        nextPadCheck = Time.time + 0.25f;
        CountPad();
    }

    private void CountPad()
    {
        onPad.Clear();
        int s = 0, md = 0, l = 0;
        var house = DeliveryHouse.Find(active.Value.House);
        var m = active.Value;
        if (house != null)
        {
            foreach (var item in CarryItem.All)
            {
                if (item == null || !item.IsSpawned || item.Kind != ItemKind.Package || item.State != ItemState.Loose)
                    continue;
                if (!house.OnPad(item.transform.position))
                    continue;
                var pkg = item.GetComponent<Package>();
                if (pkg == null || pkg.Delivered) continue;
                if (pkg.Size == PackageSize.Small && s < m.Small) s++;
                else if (pkg.Size == PackageSize.Medium && md < m.Medium) md++;
                else if (pkg.Size == PackageSize.Large && l < m.Large) l++;
                else continue;   // not part of the order: it just sits there
                onPad.Add(pkg);
            }
        }
        if (doneSmall.Value != s) doneSmall.Value = (byte)s;
        if (doneMedium.Value != md) doneMedium.Value = (byte)md;
        if (doneLarge.Value != l) doneLarge.Value = (byte)l;
    }

    // Any player, at the drop sign: hand the boxes on the pad over.
    public void Submit()
    {
        if (IsSpawned) SubmitRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SubmitRpc(RpcParams rpcParams = default)
    {
        if (!hasActive.Value || active.Value.Type != MissionType.Deliver) return;
        CountPad();
        var m = active.Value;
        if (DoneCount <= 0)
        {
            NotEnoughRpc(0, m.PackageCount, RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
            return;
        }
        // Fewer than ordered is fine, for a share of the pay: 3 of 4 boxes on a $40 job = $30.
        int done = Mathf.Min(DoneCount, m.PackageCount);
        float health = 0f;
        foreach (var p in onPad) { health += p.Health01; p.MarkDelivered(); }   // they stay on the pad, but can't be taken back
        float condition = Mathf.Lerp(brokenPay, 1f, health / Mathf.Max(1, onPad.Count));
        int share = Mathf.FloorToInt(m.Reward * done / (float)Mathf.Max(1, m.PackageCount) + 0.001f);
        int paid = Mathf.FloorToInt(m.Reward * done / (float)Mathf.Max(1, m.PackageCount) * condition + 0.001f);
        string why = done < m.PackageCount ? done + "/" + m.PackageCount + " boxes" : "";
        if (paid < share) why += (why.Length > 0 ? ", " : "") + "damaged -" + GameState.FormatMoney(share - paid);
        CompleteActive(paid, why);
    }

    [Rpc(SendTo.SpecifiedInParams)]
    private void NotEnoughRpc(int have, int need, RpcParams rpcParams = default)
    {
        Toast.Show("No packages on the pad (" + have + "/" + need + ")", new Color(1f, 0.5f, 0.4f));
    }

    [Rpc(SendTo.Everyone)]
    private void TimerRanOutRpc(int penalty)
    {
        Toast.Show("TIMER RAN OUT! -" + GameState.FormatMoney(penalty), new Color(1f, 0.25f, 0.2f));
    }

    // A sound for everyone (Assets/Sounds/<name>).
    [Rpc(SendTo.Everyone)]
    private void SoundRpc(FixedString32Bytes name) => Sfx.Play2D(name.ToString(), 0.8f);

    [Rpc(SendTo.Everyone)]
    private void DeliveredRpc(int pay, FixedString64Bytes why)
    {
        string w = why.ToString();
        Toast.Show("Delivered! +" + GameState.FormatMoney(pay) + (w.Length > 0 ? "  (" + w + ")" : ""), new Color(0.45f, 1f, 0.45f));
        Sfx.Play2D("Mission_Complete", 0.8f);
    }

    private bool Wanted(PackageSize size, MissionData m)
    {
        if (size == PackageSize.Small) return doneSmall.Value < m.Small;
        if (size == PackageSize.Medium) return doneMedium.Value < m.Medium;
        return doneLarge.Value < m.Large;
    }

    // Host: a return job is done once every box from the pad is on a van shelf.
    private void CheckReturnBox()
    {
        returnBoxes.RemoveAll(b => b == null || !b.IsSpawned);
        if (returnBoxes.Count == 0) return;
        int offPad = 0, stowed = 0;
        foreach (var b in returnBoxes)
        {
            if (b.State != ItemState.Loose) offPad++;
            if (b.State == ItemState.Stowed) stowed++;
        }
        if (returnStowed.Value != stowed) returnStowed.Value = (byte)stowed;
        // Every box picked up off the pad: the clock stops right there.
        if (!clockStopped.Value && offPad == returnBoxes.Count)
        {
            stoppedLeft.Value = System.Math.Max(0.0, deadline.Value - NetworkManager.ServerTime.Time);
            clockStopped.Value = true;
        }
        if (stowed < returnBoxes.Count)
            return;
        float health = 0f;
        foreach (var b in returnBoxes)
        {
            var pkg = b.GetComponent<Package>();
            health += pkg != null ? pkg.Health01 : 1f;
        }
        float condition = Mathf.Lerp(brokenPay, 1f, health / returnBoxes.Count);
        returnBoxes.Clear();
        int got = Mathf.RoundToInt(active.Value.Reward * condition);
        CompleteActive(got, got < active.Value.Reward ? "damaged -" + GameState.FormatMoney(active.Value.Reward - got) : "");
    }

    // Spots on the 2 x 2 m pad (local to the drop point) for up to 4 boxes.
    private static readonly Vector3[] padSlots =
    {
        new Vector3(-0.5f, 0f, -0.45f), new Vector3(0.5f, 0f, -0.45f),
        new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f),
    };

    private void SpawnReturnBox(MissionData m)
    {
        returnBoxes.Clear();
        returnStowed.Value = 0;
        var house = DeliveryHouse.Find(m.House);
        if (house == null) return;
        var p = house.DropPoint;
        var rot = Quaternion.Euler(0f, p.eulerAngles.y, 0f);
        var list = new List<NetworkObject>();
        for (int i = 0; i < m.Large; i++) list.Add(largePackage);
        for (int i = 0; i < m.Medium; i++) list.Add(mediumPackage);
        for (int i = 0; i < m.Small; i++) list.Add(smallPackage);
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] == null) continue;
            var pos = house.PackageSpot + rot * padSlots[Mathf.Min(i, padSlots.Length - 1)] + Vector3.up * (i >= padSlots.Length ? 0.8f : 0f);
            var no = Instantiate(list[i], pos, rot);
            no.Spawn(false);   // can ride along to the factory
            returnBoxes.Add(no.GetComponent<CarryItem>());
        }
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
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameLaunch.GameScene)
        {
            Message = "Jobs start once you leave the factory";
            return;
        }

        for (int i = 0; i < offers.Count; i++)
        {
            if (offers[i].Id != missionId)
                continue;

            var m = offers[i];
            active.Value = m;
            deadline.Value = NetworkManager.ServerTime.Time + m.TimeLimit;
            hasActive.Value = true;
            clockStopped.Value = false;
            mapPrinted.Value = false;
            doneSmall.Value = 0; doneMedium.Value = 0; doneLarge.Value = 0;
            healthSum = 0f;
            if (m.Type == MissionType.Return) SpawnReturnBox(m);
            offers.RemoveAt(i);
            offers.Add(Generate());
            screenOffer.Value = 0;
            Message = "Delivery accepted: house " + m.House;
            SoundRpc("Mission_Accept");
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
        var van = VanController.Main;
        var p = van != null ? van.transform.position : Vector3.zero;
        printedAt.Value = new Vector2(p.x, p.z);
        printedScene.Value = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        mapPrinted.Value = true;
        SpawnPrintedMap(printedScene.Value.ToString(), printedAt.Value);
        Message = "Map printed for house " + active.Value.House;
    }

    // ---------- host ----------

    // The delivery (or return) is done: pay the reward (less for damaged boxes).
    public void CompleteActive() => CompleteActive(active.Value.Reward);

    public void CompleteActive(int pay, string why = "")
    {
        if (!IsServer || !hasActive.Value)
            return;
        var m = active.Value;
        hasActive.Value = false;
        if (GameState.Instance != null)
        {
            GameState.Instance.AddMoney(pay);
            GameState.Instance.AddDelivery();
        }
        Message = (m.Type == MissionType.Return ? "Picked up from house " : "Delivered to house ") + m.House + ": +" + GameState.FormatMoney(pay);
        if (!string.IsNullOrEmpty(why)) Message = lastMessage.Value.ToString() + " (" + why + ")";
        DeliveredRpc(pay, why ?? "");   // "Delivered! +$X" for everyone
        PlayerHealth.ReviveAll();   // the dead come back after a finished delivery
        if (GameState.Instance != null) GameState.Instance.SaveNow();   // between deliveries: save
    }

    [Tooltip("The printed map item (comes out of the van's printer).")]
    [SerializeField] private NetworkObject mapPrefab;
    private CarryItem printedMap;   // host: the map printed for the current job

    private void SpawnPrintedMap(string sceneName, Vector2 vanXZ)
    {
        ItemShelf tray = null;
        foreach (var s in ItemShelf.All) if (s != null && s.ForMaps) tray = s;
        if (mapPrefab == null || tray == null) return;
        // An old map still waiting in the tray makes room for the new one.
        foreach (var item in CarryItem.All.ToArray())
            if (item != null && item.IsSpawned && item.Kind == ItemKind.Map && item.State == ItemState.Stowed && item.Spot.Shelf == tray.Id) item.Despawn();

        tray.WorldSpot(mapPrefab.GetComponent<CarryItem>(), 0, 0, false, 0f, out var pos, out var rot);
        var obj = Instantiate(mapPrefab, pos, rot);
        obj.Spawn(false);
        var paper = obj.GetComponent<MapPaper>();
        var house = hasActive.Value ? DeliveryHouse.Find(active.Value.House) : null;
        Vector2? houseXZ = null;
        if (house != null) houseXZ = new Vector2(house.DropPoint.position.x, house.DropPoint.position.z);
        if (paper != null) paper.Print(sceneName, vanXZ, houseXZ);
        printedMap = obj.GetComponent<CarryItem>();
        printedMap.PutOnShelf(tray, 0, 0, false, 0f);
    }

    // Job abandoned: a map nobody took from the printer is thrown out (taken / dropped ones stay).
    private void RemoveUntakenMap()
    {
        if (printedMap != null && printedMap.IsSpawned && printedMap.State == ItemState.Stowed)
        {
            var shelf = ItemShelf.Find(printedMap.Spot.Shelf);
            if (shelf != null && shelf.ForMaps) printedMap.Despawn();
        }
        printedMap = null;
    }

    private void FailActive(string why)
    {
        RemoveUntakenMap();
        // A pickup job's package goes away with the job (wherever it is).
        foreach (var b in returnBoxes) if (b != null && b.IsSpawned) b.Despawn();
        returnBoxes.Clear();
        var m = active.Value;
        hasActive.Value = false;
        int penalty = PenaltyFor(m);
        if (GameState.Instance != null)
            GameState.Instance.AddMoney(-penalty);
        Message = why + ": house " + m.House + " -" + GameState.FormatMoney(penalty);
        SoundRpc("Mission_Abandon");
        if (why == "Out of time") TimerRanOutRpc(penalty);
        if (GameState.Instance != null) GameState.Instance.SaveNow();   // between deliveries: save
    }

    private bool offersUseHouses;

    private void FillOffers()
    {
        offersUseHouses = DeliveryHouse.All.Count > 0;
        while (offers.Count < offerCount)
            offers.Add(Generate());
    }

    private MissionData Generate()
    {
        var m = new MissionData
        {
            Id = nextId++,
            House = (short)PickHouse(),
            Type = Random.value < 0.8f ? MissionType.Deliver : MissionType.Return,
            Distance = Mathf.Round(Random.Range(300f, 3000f) / 50f) * 50f,
        };
        // On a map: the real distance from the van (a bit more for the winding roads).
        var house = DeliveryHouse.Find(m.House);
        if (house != null && VanController.Main != null)
            m.Distance = Mathf.Max(50f, Mathf.Round(Vector3.Distance(VanController.Main.transform.position, house.DropPoint.position) * 1.35f / 50f) * 50f);

        if (m.Type == MissionType.Deliver)
        {
            m.Small = (byte)Random.Range(0, 3);
            m.Medium = (byte)Random.Range(0, 3);
            m.Large = (byte)Random.Range(0, 2);
            if (m.PackageCount == 0) m.Small = 1;
        }
        else
        {
            // 2 or 3 boxes to bring back (one big one at most); it pays once they are all on van shelves.
            int count = Random.Range(2, 4);
            for (int i = 0; i < count; i++)
            {
                int size = Random.Range(0, m.Large > 0 ? 2 : 3);
                if (size == 0) m.Small++; else if (size == 1) m.Medium++; else m.Large++;
            }
        }

        float score = m.Distance / 1000f + m.PackageCount * 0.35f;
        m.Difficulty = (byte)(score < 1.2f ? 1 : score < 2.2f ? 2 : 3);

        float time = baseTime + m.Distance / assumedSpeed + m.PackageCount * timePerPackage;
        m.TimeLimit = Mathf.Ceil(time / 10f) * 10f;

        // About $30 a job, random: a bit more for bigger orders and harder jobs.
        float pay = Random.Range(rewardRange.x, rewardRange.y) + (m.PackageCount - 1) * 2f + (m.Difficulty - 1) * 3f;
        if (m.Type == MissionType.Return) pay *= 0.85f;
        m.Reward = Mathf.Max(5, Mathf.RoundToInt(pay));
        return m;
    }

    // A house number that exists, not already on the board or in use.
    private int PickHouse()
    {
        var list = new System.Collections.Generic.List<int>();
        if (DeliveryHouse.All.Count > 0) list.AddRange(DeliveryHouse.All.Keys);
        else for (int i = 1; i <= forestHouses; i++) list.Add(i);
        foreach (var o in offers) list.Remove(o.House);
        if (hasActive.Value) list.Remove(active.Value.House);
        if (avoidHouses != null && list.Count > avoidHouses.Count + 1) list.RemoveAll(h => avoidHouses.Contains(h));
        return list.Count > 0 ? list[Random.Range(0, list.Count)] : Random.Range(1, forestHouses + 1);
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
