using System.Text;
using UnityEngine;

// What a player wears: one item per slot plus up to two colours each.
// Sent over the network and saved as a short string: "item.RRGGBB.RRGGBB;" per slot (Hair, Shirt, Pants, Shoes).
public struct Outfit
{
    public const int Slots = 4;
    public int[] items;
    public Color[] colorA, colorB;

    public static Outfit Default()
    {
        var o = new Outfit { items = new int[Slots], colorA = new Color[Slots], colorB = new Color[Slots] };
        var cat = CosmeticCatalog.Instance;
        for (int s = 0; s < Slots; s++)
        {
            o.items[s] = cat != null ? cat.DefaultFor((CosmeticSlot)s) : -1;
            o.ResetColors(s);
        }
        return o;
    }

    public Outfit Copy()
    {
        return new Outfit { items = (int[])items.Clone(), colorA = (Color[])colorA.Clone(), colorB = (Color[])colorB.Clone() };
    }

    public CosmeticItem Item(CosmeticSlot slot) => CosmeticCatalog.Instance != null ? CosmeticCatalog.Instance.Get(items[(int)slot]) : null;

    // A one-piece in the shirt slot hides whatever is in the pants slot.
    public bool PantsHidden { get { var shirt = Item(CosmeticSlot.Shirt); return shirt != null && shirt.onePiece; } }

    public void Set(CosmeticSlot slot, int item)
    {
        items[(int)slot] = item;
        ResetColors((int)slot);
    }

    public void ResetColors(int slot)
    {
        var it = CosmeticCatalog.Instance != null ? CosmeticCatalog.Instance.Get(items[slot]) : null;
        colorA[slot] = it != null && it.defaultColors.Length > 0 ? it.defaultColors[0] : Color.white;
        colorB[slot] = it != null && it.defaultColors.Length > 1 ? it.defaultColors[1] : Color.white;
    }

    public Color GetColor(int slot, int channel) => channel == 0 ? colorA[slot] : colorB[slot];
    public void SetColor(int slot, int channel, Color c) { if (channel == 0) colorA[slot] = c; else colorB[slot] = c; }

    public override string ToString()
    {
        var sb = new StringBuilder();
        for (int s = 0; s < Slots; s++)
            sb.Append(items[s]).Append('.').Append(ColorUtility.ToHtmlStringRGB(colorA[s])).Append('.').Append(ColorUtility.ToHtmlStringRGB(colorB[s])).Append(';');
        return sb.ToString();
    }

    // Anything missing or broken falls back to the default look for that slot.
    public static Outfit Parse(string text)
    {
        var o = Default();
        if (string.IsNullOrEmpty(text)) return o;
        var cat = CosmeticCatalog.Instance;
        var parts = text.Split(';');
        for (int s = 0; s < Slots && s < parts.Length; s++)
        {
            var f = parts[s].Split('.');
            if (f.Length < 3 || !int.TryParse(f[0], out int item)) continue;
            var it = cat != null ? cat.Get(item) : null;
            if (it == null || (int)it.slot != s) continue;
            o.items[s] = item;
            o.ResetColors(s);
            if (ColorUtility.TryParseHtmlString("#" + f[1], out var a)) o.colorA[s] = a;
            if (ColorUtility.TryParseHtmlString("#" + f[2], out var b)) o.colorB[s] = b;
        }
        return o;
    }

    // This player's saved outfit.
    public static Outfit Mine() => Parse(SaveSystem.LoadCostumes().outfit);
}
