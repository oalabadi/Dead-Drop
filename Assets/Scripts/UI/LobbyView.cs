using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Main menu: shows everyone in the lobby as a character standing next to the van, each with
// their own costume (costumes don't exist yet; ApplyCostume is where they'll be put on).
public class LobbyView : MonoBehaviour
{
    [SerializeField] private GameObject characterPrefab;
    [Tooltip("Where players stand, in join order (host first).")]
    [SerializeField] private Transform[] standPoints;

    private readonly Dictionary<ulong, GameObject> shown = new Dictionary<ulong, GameObject>();
    private readonly Dictionary<ulong, int> shownCostume = new Dictionary<ulong, int>();
    private readonly HashSet<ulong> seen = new HashSet<ulong>();

    private void LateUpdate()
    {
        var lobby = LobbyState.Instance;
        var nm = NetworkManager.Singleton;
        bool active = lobby != null && lobby.IsSpawned && nm != null && nm.IsListening;

        seen.Clear();
        if (active)
        {
            var members = lobby.Members;
            for (int i = 0; i < members.Count && i < standPoints.Length; i++)
            {
                var m = members[i];
                seen.Add(m.ClientId);
                if (!shown.TryGetValue(m.ClientId, out var body) || body == null)
                {
                    body = Instantiate(characterPrefab, standPoints[i].position, standPoints[i].rotation, transform);
                    body.name = "Lobby Player " + m.ClientId;
                    shown[m.ClientId] = body;
                    shownCostume[m.ClientId] = int.MinValue;
                }
                body.transform.SetPositionAndRotation(standPoints[i].position, standPoints[i].rotation);
                if (shownCostume[m.ClientId] != m.Costume)
                {
                    ApplyCostume(body, m.Costume);
                    shownCostume[m.ClientId] = m.Costume;
                }
            }
        }

        // Anyone who left (or the whole lobby closed).
        var gone = new List<ulong>();
        foreach (var kv in shown) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (var id in gone)
        {
            if (shown[id] != null) Destroy(shown[id]);
            shown.Remove(id);
            shownCostume.Remove(id);
        }
    }

    // Placeholder: costumes come later. -1 = the default worker look.
    private static void ApplyCostume(GameObject body, int costume) { }
}
