using System.Collections.Generic;
using UnityEngine;

// The name this player goes by (typed on the Play page). Kept on this PC between sessions.
// No name typed: the host calls them "Player N", N = the order they joined (host = Player 1).
public static class PlayerName
{
    public const int MaxLength = 16;
    private const string Key = "PlayerName";

    // The name typed on the Play page ("" = none).
    public static string Get() => Clean(PlayerPrefs.GetString(Key, ""));
    public static bool HasCustom => Get().Length > 0;

    public static void Set(string name)
    {
        string n = Clean(name);
        if (n.Length > 0) PlayerPrefs.SetString(Key, n);
        else PlayerPrefs.DeleteKey(Key);
        PlayerPrefs.Save();
    }

    // ---- host: join order for default names ----

    private static readonly Dictionary<ulong, int> joinOrder = new Dictionary<ulong, int>();

    public static void ResetOrder() => joinOrder.Clear();

    public static int OrderOf(ulong clientId)
    {
        if (!joinOrder.TryGetValue(clientId, out int n))
        {
            n = joinOrder.Count + 1;
            joinOrder[clientId] = n;
        }
        return n;
    }

    // What to call a player: their typed name, else "Player N".
    public static string Resolve(string typed, ulong clientId)
    {
        string n = Clean(typed);
        return n.Length > 0 ? n : "Player " + OrderOf(clientId);
    }

    // One line, no rich-text tags, not too long.
    public static string Clean(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char c in name.Trim())
        {
            if (c == '<' || c == '>' || char.IsControl(c)) continue;
            sb.Append(c);
            // Fits the network's 29-byte name field (accented letters take more than one byte).
            if (System.Text.Encoding.UTF8.GetByteCount(sb.ToString()) > 28) { sb.Length--; break; }
            if (sb.Length >= MaxLength) break;
        }
        return sb.ToString().Trim();
    }
}
