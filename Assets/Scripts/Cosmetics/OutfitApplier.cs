using System.Collections.Generic;
using UnityEngine;

// Dresses a player model (the "Player" object with the rig and the Cloth_* parts) in an outfit.
// Default clothes are the model's own parts, shown or hidden; other items are skinned meshes added
// onto the same bones. Colours are baked into material copies, so a ragdoll copy keeps them.
public class OutfitApplier : MonoBehaviour
{
    private SkinnedMeshRenderer template;
    private readonly Dictionary<string, Renderer> parts = new Dictionary<string, Renderer>();
    private readonly List<(SkinnedMeshRenderer r, Renderer copyShadowFrom)> added = new List<(SkinnedMeshRenderer, Renderer)>();
    private string applied;

    public string Applied => applied;

    private void Index()
    {
        if (template != null) return;
        foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (r.transform.parent != transform || r.name.StartsWith("Cosmetic ")) continue;
            parts[r.name] = r;
            if (r.name == "Cloth_Tee") template = r;
        }
    }

    public void Apply(string outfit)
    {
        if (outfit == applied) return;
        Apply(Outfit.Parse(outfit));
    }

    public void Apply(Outfit outfit)
    {
        var cat = CosmeticCatalog.Instance;
        Index();
        if (cat == null || template == null) return;
        applied = outfit.ToString();

        foreach (var a in added) if (a.r != null) Destroy(a.r.gameObject);
        added.Clear();

        // every default part starts hidden; the chosen default items switch theirs back on
        var shown = new HashSet<string>();
        for (int s = 0; s < Outfit.Slots; s++)
        {
            if (s == (int)CosmeticSlot.Pants && outfit.PantsHidden) continue;
            var it = cat.Get(outfit.items[s]);
            if (it == null) continue;
            if (it.mesh == null)
            {
                int m = 0;
                foreach (var name in it.modelParts)
                {
                    if (!parts.TryGetValue(name, out var r)) continue;
                    shown.Add(name);
                    r.sharedMaterials = Tinted(OriginalMaterials(r), it, ref m, outfit, s);
                }
            }
            else
            {
                var go = new GameObject("Cosmetic " + it.id);
                go.layer = template.gameObject.layer;
                go.transform.SetParent(transform, false);
                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = it.mesh;
                smr.bones = template.bones;
                smr.rootBone = template.rootBone;
                var lb = template.localBounds; lb.Expand(1.2f);   // anywhere on the body
                smr.localBounds = lb;
                smr.updateWhenOffscreen = template.updateWhenOffscreen;
                int m = 0;
                smr.sharedMaterials = Tinted(it.materials, it, ref m, outfit, s);
                added.Add((smr, DefaultPartFor((CosmeticSlot)s, cat)));
            }
        }
        foreach (var kv in parts)
            if (IsClothing(kv.Key, cat)) kv.Value.gameObject.SetActive(shown.Contains(kv.Key));
        SyncShadows();
    }

    // The first-person camera hides the head and hair of your own body (shadow only). New hair follows.
    private void LateUpdate() => SyncShadows();

    private void SyncShadows()
    {
        foreach (var a in added)
            if (a.r != null && a.copyShadowFrom != null && a.r.shadowCastingMode != a.copyShadowFrom.shadowCastingMode)
                a.r.shadowCastingMode = a.copyShadowFrom.shadowCastingMode;
    }

    private Renderer DefaultPartFor(CosmeticSlot slot, CosmeticCatalog cat)
    {
        var d = cat.Get(cat.DefaultFor(slot));
        if (d != null && d.modelParts.Length > 0 && parts.TryGetValue(d.modelParts[0], out var r)) return r;
        return template;
    }

    private static bool IsClothing(string part, CosmeticCatalog cat)
    {
        foreach (var it in cat.items)
            foreach (var p in it.modelParts) if (p == part) return true;
        return false;
    }

    // The materials the model came with (before any tint was put on).
    private readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
    private Material[] OriginalMaterials(Renderer r)
    {
        if (!originals.TryGetValue(r, out var mats))
        {
            mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] != null && Cache.TryGetValue(mats[i], out var src)) mats[i] = src;
            originals[r] = mats;
        }
        return mats;
    }

    // Shared tinted copies: (material, colour) -> copy. Also remembers each copy's original.
    private static readonly Dictionary<(Material, Color), Material> Tints = new Dictionary<(Material, Color), Material>();
    private static readonly Dictionary<Material, Material> Cache = new Dictionary<Material, Material>();

    private static Material[] Tinted(Material[] source, CosmeticItem it, ref int m, Outfit outfit, int slot)
    {
        var result = new Material[source.Length];
        for (int i = 0; i < source.Length; i++, m++)
        {
            int ch = m < it.tint.Length ? it.tint[m] : -1;
            result[i] = ch < 0 || source[i] == null ? source[i] : Tint(source[i], outfit.GetColor(slot, ch));
        }
        return result;
    }

    public static Material Tint(Material mat, Color c)
    {
        c.a = 1f;
        if (Tints.TryGetValue((mat, c), out var t) && t != null) return t;
        t = new Material(mat) { name = mat.name + " #" + ColorUtility.ToHtmlStringRGB(c) };
        if (t.HasProperty("_BaseColor")) t.SetColor("_BaseColor", c);
        if (t.HasProperty("_Color")) t.SetColor("_Color", c);
        Tints[(mat, c)] = t;
        Cache[t] = mat;
        return t;
    }
}
