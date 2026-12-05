using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// The team's items in the save: written with the save, given back when a game is loaded or a day is
// restarted (they're put on the factory's pickup platform). Packages, maps and the stock fuel cans
// aren't kept: those are handed out fresh.
public static class TeamItems
{
    public static bool Keeps(ItemKind kind) =>
        kind != ItemKind.Package && kind != ItemKind.Map && kind != ItemKind.FuelCan;

    // Host: what the team has right now.
    public static SavedItem[] Capture()
    {
        var list = new List<SavedItem>();
        foreach (var item in CarryItem.All)
        {
            if (item == null || !item.IsSpawned || !Keeps(item.Kind)) continue;
            var s = new SavedItem { kind = item.Kind.ToString() };
            if (item.TryGetComponent<AmmoBox>(out var box)) s.rounds = box.Rounds;
            if (item.TryGetComponent<Pistol>(out var gun)) s.rounds = gun.Ammo;
            if (item.TryGetComponent<MeleeWeapon>(out var melee)) s.condition = melee.Condition01;
            if (item.TryGetComponent<PartCondition>(out var part)) s.condition = part.Health01;
            if (item.TryGetComponent<SparePart>(out var crate)) s.condition = crate.Health01;
            list.Add(s);
        }
        return list.ToArray();
    }

    // Host: spawn the saved items (on the pickup platform, or next to the van).
    public static void Restore(SavedItem[] items, Transform fallback)
    {
        if (items == null) return;
        var nm = NetworkManager.Singleton;
        foreach (var s in items)
        {
            if (s == null || !System.Enum.TryParse<ItemKind>(s.kind, out var kind)) continue;
            var prefab = PrefabFor(nm, kind);
            if (prefab == null) continue;
            var platform = PickupPlatform.Current;
            Vector3 pos; Quaternion rot;
            if (platform != null) { var spot = platform.NextSpot(); pos = spot.position; rot = spot.rotation; }
            else { pos = fallback.position + fallback.right * -3f + Vector3.up; rot = fallback.rotation; }
            var obj = Object.Instantiate(prefab, pos, rot);
            obj.Spawn(false);
            if (obj.TryGetComponent<AmmoBox>(out var box) && s.rounds > 0) box.SetRounds(s.rounds);
            if (obj.TryGetComponent<Pistol>(out var gun)) gun.SetAmmo(s.rounds);
            if (obj.TryGetComponent<MeleeWeapon>(out var melee)) melee.SetCondition(s.condition);
            if (obj.TryGetComponent<PartCondition>(out var part)) part.SetHealth01(s.condition);
            if (obj.TryGetComponent<SparePart>(out var crate)) crate.SetHealth01(s.condition > 0f ? s.condition : 1f);
        }
    }

    private static NetworkObject PrefabFor(NetworkManager nm, ItemKind kind)
    {
        if (nm == null || nm.NetworkConfig.Prefabs == null) return null;
        foreach (var p in nm.NetworkConfig.Prefabs.Prefabs)
        {
            var go = p.Prefab;
            if (go == null) continue;
            var ci = go.GetComponent<CarryItem>();
            if (ci != null && ci.Kind == kind) return go.GetComponent<NetworkObject>();
        }
        return null;
    }
}
