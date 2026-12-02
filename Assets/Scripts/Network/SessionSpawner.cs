using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Host: the first time a map scene is loaded in a session, spawns the things that belong to the
// whole session rather than to one map: the GameManager (money, missions, map travel), the van and
// the van's starting cargo. They're spawned with "destroy with scene" off, so they ride along
// when the team moves between maps.
// Sits on every NetworkManager (main menu, and the map scenes' own ones for direct testing).
[RequireComponent(typeof(NetworkManager))]
public class SessionSpawner : MonoBehaviour
{
    [Serializable]
    public class CargoItem
    {
        public NetworkObject prefab;
        [Tooltip("Position in the van's space (the item snaps onto the shelf under it).")]
        public Vector3 localPosition;
        public Vector3 localEuler;
    }

    [SerializeField] private NetworkObject gameManagerPrefab;
    [SerializeField] private NetworkObject vanPrefab;
    [SerializeField] private CargoItem[] startingCargo = new CargoItem[0];

    private NetworkManager nm;

    private void Awake()
    {
        nm = GetComponent<NetworkManager>();
        nm.OnServerStarted += OnServerStarted;
        nm.OnServerStopped += OnServerStopped;
    }

    private void OnDestroy()
    {
        if (nm == null) return;
        nm.OnServerStarted -= OnServerStarted;
        nm.OnServerStopped -= OnServerStopped;
        if (nm.SceneManager != null) nm.SceneManager.OnLoadEventCompleted -= OnLoaded;
    }

    private void OnServerStarted()
    {
        if (nm.SceneManager != null)
        {
            nm.SceneManager.OnLoadEventCompleted -= OnLoaded;
            nm.SceneManager.OnLoadEventCompleted += OnLoaded;
        }
        // Played a map scene directly (testing): it's already loaded.
        if (GameLaunch.IsGameScene(SceneManager.GetActiveScene().name))
            SpawnSession();
    }

    private void OnServerStopped(bool _)
    {
        if (nm.SceneManager != null) nm.SceneManager.OnLoadEventCompleted -= OnLoaded;
    }

    private void OnLoaded(string scene, LoadSceneMode mode, List<ulong> done, List<ulong> timedOut)
    {
        if (GameLaunch.IsGameScene(scene))
            SpawnSession();
    }

    private void SpawnSession()
    {
        // Already running: moving between maps is MapTravel's job.
        if (MapTravel.Instance != null && MapTravel.Instance.IsSpawned)
            return;

        var spawn = MapSpawn.Current;
        Vector3 pos = spawn != null ? spawn.Position : Vector3.zero;
        Quaternion rot = spawn != null ? spawn.Rotation : Quaternion.identity;

        if (gameManagerPrefab != null)
        {
            Instantiate(gameManagerPrefab).Spawn(false);
            // A new session that starts at the factory: "DAY X".
            if (SceneManager.GetActiveScene().name == GameLaunch.GameScene && MapTravel.Instance != null)
                MapTravel.Instance.AnnounceDay();
        }

        if (vanPrefab == null)
            return;
        var van = Instantiate(vanPrefab, pos, rot);
        van.name = "DeadDrop_Van";
        van.Spawn(false);

        // The spare engine / gearbox crates are a one-time gift for a brand-new game; after that
        // they have to be bought in the shop.
        var save = GameLaunch.CurrentSave;
        bool newGame = save == null || (save.day <= 1 && save.deliveries == 0);
        // A save that lists the team's items gets exactly those back (no free crates on top).
        bool savedItems = save != null && save.hasItems;
        foreach (var c in startingCargo)
        {
            if (c == null || c.prefab == null) continue;
            var kind = c.prefab.GetComponent<CarryItem>();
            bool spare = kind != null && (kind.Kind == ItemKind.EnginePart || kind.Kind == ItemKind.GearboxPart);
            if (spare && (!newGame || savedItems)) continue;
            var item = Instantiate(c.prefab, van.transform.TransformPoint(c.localPosition), rot * Quaternion.Euler(c.localEuler));
            item.Spawn(false);
        }
        if (savedItems) TeamItems.Restore(save.items, van.transform);
    }
}
