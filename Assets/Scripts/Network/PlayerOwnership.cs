using Unity.Netcode;
using UnityEngine;

// Every player prefab has its own camera, HUD and input scripts.
// Only the player that owns this object keeps them on; everyone else sees a plain body.
public class PlayerOwnership : NetworkBehaviour
{
    [SerializeField] private Camera playerCamera;
    [SerializeField] private AudioListener audioListener;
    [SerializeField] private GameObject hud;

    [Tooltip("Scripts that only run for the local player (movement, look, interact...).")]
    [SerializeField] private Behaviour[] ownerOnly;

    [Header("Spawn")]
    [Tooltip("Next to the driver door, so nobody spawns in the van's way.")]
    [SerializeField] private Vector3 spawnPoint = new Vector3(-3f, 0f, 2f);
    [SerializeField] private Vector3 spawnSpacing = new Vector3(0f, 0f, -1.2f);

    public override void OnNetworkSpawn()
    {
        bool mine = IsOwner;

        // Lobby camera off first, so there's never a frame with two audio listeners.
        // (The player's camera and listener are disabled in the prefab and only switched on here.)
        if (mine)
            SetLobbyCamera(false);

        if (playerCamera != null) playerCamera.enabled = mine;
        if (audioListener != null) audioListener.enabled = mine;
        if (hud != null) hud.SetActive(mine);
        foreach (var b in ownerOnly)
        {
            if (b != null)
                b.enabled = mine;
        }

        gameObject.name = mine ? "Player (You)" : $"Player {OwnerClientId}";

        if (mine)
        {
            MoveToSpawn();
            MapTravel.Arrived += OnArrived;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner)
        {
            MapTravel.Arrived -= OnArrived;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            SetLobbyCamera(true);
        }
    }

    public override void OnDestroy()
    {
        MapTravel.Arrived -= OnArrived;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        base.OnDestroy();
    }

    // A new map: its lobby camera stays off while we have our own.
    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) => SetLobbyCamera(false);

    // The van reached a new map. Riders and seated players came along inside it; anyone who was
    // outside is put next to the van.
    private void OnArrived()
    {
        bool inVan = VanRider.Local != null && VanRider.Local.Van != null;
        bool seated = PlayerSeating.Local != null && PlayerSeating.Local.IsSeated;
        if (!inVan && !seated)
            MoveToSpawn();
    }

    // The scene keeps a simple camera for the menu; hide it while we have our own.
    private static void SetLobbyCamera(bool on)
    {
        var lobby = GameObject.Find("LobbyCamera");
        if (lobby == null)
            lobby = FindLobbyCameraInactive();
        if (lobby != null)
            lobby.SetActive(on);
    }

    private static GameObject FindLobbyCameraInactive()
    {
        foreach (var cam in Resources.FindObjectsOfTypeAll<Camera>())
        {
            if (cam.name == "LobbyCamera" && cam.gameObject.scene.IsValid())
                return cam.gameObject;
        }
        return null;
    }

    // Owner: the player's own camera, ears and HUD (off while spectating as a dead player).
    public void SetOwnCamera(bool on)
    {
        if (!IsOwner) return;
        if (playerCamera != null) playerCamera.enabled = on;
        if (audioListener != null) audioListener.enabled = on;
        // Keep the HUD itself on (the pause menu and game-over screen live there); hide the rest.
        if (hud != null)
        {
            hud.SetActive(true);
            foreach (Transform child in hud.transform)
            {
                if (child.name == "PauseMenu" || child.name == "Alerts") continue;
                if (!on) { hudState[child] = child.gameObject.activeSelf; child.gameObject.SetActive(false); }
                else child.gameObject.SetActive(!hudState.TryGetValue(child, out bool was) || was);
            }
        }
    }

    // Which HUD parts were on before they were hidden for spectating.
    private readonly System.Collections.Generic.Dictionary<Transform, bool> hudState = new System.Collections.Generic.Dictionary<Transform, bool>();

    // Owner: back on your feet next to the van (after being dead).
    public void MoveNextToVan()
    {
        var van = VanController.Main;
        if (van == null) { MoveToSpawn(); return; }
        var controller = GetComponent<CharacterController>();
        var vt = van.transform;
        // Back inside the van's room (spread a little so players don't stack).
        var room = vt.Find("Room_EntryPoint");
        var pos = room != null ? room.position + vt.forward * (-0.35f * (OwnerClientId % 3)) + Vector3.up * 0.05f
                               : vt.TransformPoint(spawnPoint + spawnSpacing * (OwnerClientId % 4));
        if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out var hit, 10f, ~0, QueryTriggerInteraction.Ignore))
            pos = hit.point;
        if (controller != null) controller.enabled = false;
        transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, vt.eulerAngles.y, 0f));
        if (controller != null) controller.enabled = true;
    }

    private void MoveToSpawn()
    {
        // Spread players out so they don't spawn inside each other.
        var offset = spawnSpacing * (OwnerClientId % 4);
        var controller = GetComponent<CharacterController>();

        // Relative to the map's van spawn (the van is placed there).
        var spawn = MapSpawn.Current;
        Vector3 pos = spawnPoint + offset;
        Quaternion rot = Quaternion.identity;
        if (spawn != null)
        {
            pos = spawn.Position + spawn.Rotation * pos;
            rot = spawn.Rotation;
        }

        if (controller != null) controller.enabled = false;
        transform.SetPositionAndRotation(pos, rot);
        if (controller != null) controller.enabled = true;
    }
}
