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
            MoveToSpawn();
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner)
            SetLobbyCamera(true);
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

    private void MoveToSpawn()
    {
        // Spread players out so they don't spawn inside each other.
        var offset = spawnSpacing * (OwnerClientId % 4);
        var controller = GetComponent<CharacterController>();

        if (controller != null) controller.enabled = false;
        transform.position = spawnPoint + offset;
        if (controller != null) controller.enabled = true;
    }
}
