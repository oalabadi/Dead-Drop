using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// The platform at the end of the factory's conveyor belt. Every day at the factory (the first
// day and each return) the host fills it with a fresh random stock of packages (more than 10,
// random sizes) for the team to load. Whatever's left behind when the van leaves is taken back.
public class PackagePlatform : MonoBehaviour
{
    public static PackagePlatform Current { get; private set; }

    [SerializeField] private NetworkObject smallPackage;
    [SerializeField] private NetworkObject mediumPackage;
    [SerializeField] private NetworkObject largePackage;
    [SerializeField] private Vector2Int count = new Vector2Int(11, 16);
    [Tooltip("Top surface (x, z) in metres.")]
    [SerializeField] private Vector2 area = new Vector2(3.2f, 2.2f);

    private void OnEnable()
    {
        Current = this;
        MapTravel.DayStarted += OnDayStarted;
    }

    private void OnDisable()
    {
        if (Current == this) Current = null;
        MapTravel.DayStarted -= OnDayStarted;
    }

    private void OnDayStarted(int day) => Fill();

    // Host: a new stock of packages.
    public void Fill()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        int n = Random.Range(count.x, count.y + 1);
        // Grid of spots, two layers, shuffled.
        var spots = new List<Vector3>();
        int cols = 4, rows = 3;
        for (int layer = 0; layer < 2; layer++)
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    spots.Add(new Vector3(-area.x / 2f + area.x * (c + 0.5f) / cols, 0.05f + layer * 0.5f, -area.y / 2f + area.y * (r + 0.5f) / rows));
        for (int i = 0; i < n && i < spots.Count; i++)
        {
            int pick = Random.Range(0, 3);
            var prefab = pick == 0 ? smallPackage : pick == 1 ? mediumPackage : largePackage;
            if (prefab == null) continue;
            var pos = transform.TransformPoint(spots[i]);
            var rot = transform.rotation * Quaternion.Euler(0f, Random.Range(-8f, 8f) + (Random.value < 0.5f ? 90f : 0f), 0f);
            var obj = Instantiate(prefab, pos, rot);
            obj.Spawn(false);   // can be shelved in the van and ride along
        }
    }
}
