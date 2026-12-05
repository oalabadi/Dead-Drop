using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// One game slot (up to 3). Only the host's slots are used; it's what the team plays on.
[Serializable]
public class GameSave
{
    public int version = 1;
    public string name = "Slot 1";
    public int day = 1;
    public int money = 250;
    public int deliveries;
    public int deliveriesToday;
    public int quota;   // today's profit quota (0 = not rolled yet)
    public double playSeconds;
    public int[] shopOwned = new int[0];
    public int fuelTier;
    public int storageTier;
    public int radarTier;
    public int staminaTier;
    public int healthTier;
    // The team's items (not packages, maps or the stock fuel cans), so they come back after a
    // restart or when the game is loaded again. hasItems = this save has a list (older saves don't).
    public bool hasItems;
    public SavedItem[] items = new SavedItem[0];
    public long created;
    public long lastPlayed;

    public string PlayTimeText
    {
        get
        {
            var t = TimeSpan.FromSeconds(playSeconds);
            return t.TotalHours >= 1 ? (int)t.TotalHours + "h " + t.Minutes + "m" : t.Minutes + "m";
        }
    }
}

// This player's own cosmetics (one file per player, not per slot).
[Serializable]
public class CostumeSave
{
    public int version = 1;
    public int equipped = -1;            // -1 = default look
    public int creditCents;              // personal credit earned at the end of each day (cents), for the shop
    public int[] owned = new int[0];     // (old, unused)
    public string outfit = "";           // what you wear (Outfit string: item + colours per slot)
    public string[] ownedItems = new string[0];   // shop items bought (ids from the cosmetic catalog)
}

// Reads and writes the save files in the game's AppData folder.
// Files are encrypted and signed: opening one shows gibberish, and changing even one byte makes
// the game refuse it (the slot shows as DAMAGED). That stops casual editing (money, items...).
// A determined cheater with a decompiler could still get around it; that's true of every game
// that saves on the player's own PC.
public static class SaveSystem
{
    public const int SlotCount = 3;
    public enum SlotState { Empty, Ok, Damaged }

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("DDS1");
    private static readonly byte[] CipherKey = Derive("dead-drop/cipher/7f3a91c2-van-night");
    private static readonly byte[] SignKey = Derive("dead-drop/sign/4be08d55-late-delivery");

    public static string Folder => Path.Combine(Application.persistentDataPath, "Saves");
    public static string SlotPath(int slot) => Path.Combine(Folder, "slot" + (slot + 1) + ".sav");
    public static string CostumePath => Path.Combine(Folder, "costumes.sav");

    // ---------------- game slots ----------------

    public static SlotState Peek(int slot, out GameSave save)
    {
        save = null;
        string path = SlotPath(slot);
        if (!File.Exists(path)) return SlotState.Empty;
        save = Read<GameSave>(path);
        return save != null ? SlotState.Ok : SlotState.Damaged;
    }

    public static GameSave Create(int slot)
    {
        long now = DateTime.UtcNow.Ticks;
        var save = new GameSave { name = "Slot " + (slot + 1), created = now, lastPlayed = now };
        Write(slot, save);
        return save;
    }

    public static void Write(int slot, GameSave save)
    {
        if (save == null) return;
        WriteFile(SlotPath(slot), save);
    }

    public static void Delete(int slot)
    {
        string path = SlotPath(slot);
        if (File.Exists(path)) File.Delete(path);
    }

    // ---------------- costumes ----------------

    public static CostumeSave LoadCostumes()
    {
        var c = File.Exists(CostumePath) ? Read<CostumeSave>(CostumePath) : null;
        return c ?? new CostumeSave();
    }

    public static void SaveCostumes(CostumeSave costumes) => WriteFile(CostumePath, costumes);

    // ---------------- file format: magic | iv | ciphertext | hmac ----------------

    private static void WriteFile(string path, object data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        byte[] plain = Encoding.UTF8.GetBytes(JsonUtility.ToJson(data));
        using (var aes = Aes.Create())
        {
            aes.Key = CipherKey;
            aes.GenerateIV();
            byte[] cipher;
            using (var enc = aes.CreateEncryptor())
                cipher = enc.TransformFinalBlock(plain, 0, plain.Length);

            byte[] body = Concat(Magic, aes.IV, cipher);
            byte[] sig;
            using (var h = new HMACSHA256(SignKey)) sig = h.ComputeHash(body);

            // Write to a temp file first so a crash mid-save can't wreck the old save.
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, Concat(body, sig));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }

    private static T Read<T>(string path) where T : class
    {
        try
        {
            byte[] all = File.ReadAllBytes(path);
            if (all.Length < Magic.Length + 16 + 16 + 32) return null;
            for (int i = 0; i < Magic.Length; i++) if (all[i] != Magic[i]) return null;

            int bodyLen = all.Length - 32;
            byte[] expected;
            using (var h = new HMACSHA256(SignKey)) expected = h.ComputeHash(all, 0, bodyLen);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= expected[i] ^ all[bodyLen + i];
            if (diff != 0) return null;   // edited by hand

            using (var aes = Aes.Create())
            {
                aes.Key = CipherKey;
                var iv = new byte[16];
                Buffer.BlockCopy(all, Magic.Length, iv, 0, 16);
                aes.IV = iv;
                int start = Magic.Length + 16;
                using (var dec = aes.CreateDecryptor())
                {
                    byte[] plain = dec.TransformFinalBlock(all, start, bodyLen - start);
                    return JsonUtility.FromJson<T>(Encoding.UTF8.GetString(plain));
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("Save file unreadable: " + path + " (" + e.Message + ")");
            return null;
        }
    }

    private static byte[] Derive(string text)
    {
        using (var sha = SHA256.Create()) return sha.ComputeHash(Encoding.UTF8.GetBytes(text));
    }

    private static byte[] Concat(params byte[][] parts)
    {
        int len = 0;
        foreach (var p in parts) len += p.Length;
        var result = new byte[len];
        int at = 0;
        foreach (var p in parts) { Buffer.BlockCopy(p, 0, result, at, p.Length); at += p.Length; }
        return result;
    }
}

// One item the team owns: what it is, plus rounds (gun / ammo) and condition 0-1 (tools, parts).
[Serializable]
public class SavedItem
{
    public string kind;
    public int rounds;
    public float condition = 1f;
}
