using System.Collections.Generic;
using Unity.Netcode;
using TMPro;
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
                ShowName(body, m.Name.ToString(), m.ClientId == nm.LocalClientId, m.Ping);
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

    [SerializeField] private float nameHeight = 2.1f;

    // Name above the character; your own is yellow fading to orange.
    private void ShowName(GameObject body, string name, bool mine, int ping)
    {
        var t = body.transform.Find("Name Tag");
        TextMeshPro label;
        if (t == null)
        {
            var go = new GameObject("Name Tag");
            go.transform.SetParent(body.transform, false);
            go.transform.localPosition = Vector3.up * nameHeight;
            label = go.AddComponent<TextMeshPro>();
            label.fontSize = 2.2f;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.rectTransform.sizeDelta = new Vector2(4f, 0.6f);
            label.fontStyle = FontStyles.Bold;
        }
        else label = t.GetComponent<TextMeshPro>();
        if (label.text != name) label.text = name;
        label.enableVertexGradient = mine;
        label.color = Color.white;
        if (mine) label.colorGradient = new VertexGradient(new Color(1f, 0.92f, 0.3f), new Color(1f, 0.92f, 0.3f), new Color(1f, 0.55f, 0.12f), new Color(1f, 0.55f, 0.12f));
        var cam = Camera.main;
        if (cam != null) label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position);

        // Ping under the name (the host is 0ms).
        var pt = body.transform.Find("Ping Tag");
        TextMeshPro pingLabel;
        if (pt == null)
        {
            var pgo = new GameObject("Ping Tag");
            pgo.transform.SetParent(body.transform, false);
            pgo.transform.localPosition = Vector3.up * (nameHeight - 0.3f);
            pingLabel = pgo.AddComponent<TextMeshPro>();
            pingLabel.fontSize = 1.4f;
            pingLabel.alignment = TextAlignmentOptions.Center;
            pingLabel.textWrappingMode = TextWrappingModes.NoWrap;
            pingLabel.rectTransform.sizeDelta = new Vector2(3f, 0.4f);
            pingLabel.color = new Color(0.6f, 1f, 0.6f);
        }
        else pingLabel = pt.GetComponent<TextMeshPro>();
        string ms = ping + "ms";
        if (pingLabel.text != ms) pingLabel.text = ms;
        pingLabel.transform.rotation = label.transform.rotation;
    }

    // Placeholder: costumes come later. -1 = the default worker look.
    private static void ApplyCostume(GameObject body, int costume) { }
}
