using Unity.Netcode;
using UnityEngine;

// The game scene keeps its own NetworkManager so it can still be played directly for testing.
// When the game was started from the main menu, the menu's NetworkManager is already running,
// so this copy removes itself before it can interfere.
[DefaultExecutionOrder(-10000)]
public class NetworkManagerGuard : MonoBehaviour
{
    private void Awake()
    {
        var existing = NetworkManager.Singleton;
        if (existing != null && existing.gameObject != gameObject)
            DestroyImmediate(gameObject);
    }
}
