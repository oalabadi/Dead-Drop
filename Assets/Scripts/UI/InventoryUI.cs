using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The 3 inventory slots at the bottom middle of the screen, with their keys (1 2 3) above them.
// The selected slot is outlined; the gun and ammo show their rounds in the top-right corner.
// Short messages ("NO AMMO IN INVENTORY") appear just above the slots for a moment.
public class InventoryUI : MonoBehaviour
{
    private static InventoryUI current;

    private PlayerInventory inventory;
    private Image[] frames, icons;
    private TMP_Text[] counts, names;
    private RectTransform[] bars;   // tool wear: green to red along the bottom of the slot
    private TMP_Text message;
    private float messageUntil;

    private static readonly Color FrameOff = new Color(1f, 1f, 1f, 0.25f);
    private static readonly Color FrameOn = new Color(1f, 0.82f, 0.35f, 0.95f);
    private static readonly Color Fill = new Color(0f, 0f, 0f, 0.45f);

    public static void Flash(string text)
    {
        if (current == null || current.message == null) return;
        current.message.text = text;
        current.message.gameObject.SetActive(true);
        current.messageUntil = Time.unscaledTime + 1.8f;
    }

    public static void Create(PlayerInventory inv)
    {
        Canvas hud = null;
        foreach (var c in inv.GetComponentsInChildren<Canvas>(true))
            if (c.renderMode == RenderMode.ScreenSpaceOverlay && (hud == null || c.name == "HUD")) hud = c;
        if (hud == null) return;
        var go = new GameObject("Inventory", typeof(RectTransform));
        go.transform.SetParent(hud.transform, false);
        var ui = go.AddComponent<InventoryUI>();
        ui.inventory = inv;
        ui.Build();
        current = ui;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }

    private void Build()
    {
        var root = (RectTransform)transform;
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.anchoredPosition = new Vector2(0f, 22f);
        const float size = 70f, gap = 10f;
        root.sizeDelta = new Vector2(size * 3 + gap * 2, size + 30f);

        int n = CarryItem.Slots;
        frames = new Image[n]; icons = new Image[n]; counts = new TMP_Text[n]; names = new TMP_Text[n]; bars = new RectTransform[n];
        var outline = Ring();
        for (int i = 0; i < n; i++)
        {
            float x = (i - (n - 1) * 0.5f) * (size + gap);
            var slot = Rect("Slot" + (i + 1), root, new Vector2(x, size * 0.5f), new Vector2(size, size));
            var bg = slot.gameObject.AddComponent<Image>();
            bg.color = Fill; bg.raycastTarget = false;

            frames[i] = Rect("Frame", slot, Vector2.zero, new Vector2(size, size)).gameObject.AddComponent<Image>();
            frames[i].sprite = outline; frames[i].type = Image.Type.Sliced; frames[i].raycastTarget = false;

            icons[i] = Rect("Icon", slot, Vector2.zero, new Vector2(size - 14f, size - 14f)).gameObject.AddComponent<Image>();
            icons[i].preserveAspect = true; icons[i].raycastTarget = false;

            names[i] = Text("Name", slot, Vector2.zero, new Vector2(size - 6f, size - 6f), 13f, TextAlignmentOptions.Center);
            counts[i] = Text("Count", slot, new Vector2(size * 0.5f - 18f, size * 0.5f - 12f), new Vector2(34f, 20f), 16f, TextAlignmentOptions.TopRight);
            counts[i].fontStyle = FontStyles.Bold;

            var bar = new GameObject("Wear", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(slot, false);
            var br = (RectTransform)bar.transform;
            br.anchorMin = new Vector2(0f, 0f); br.anchorMax = new Vector2(1f, 0f); br.pivot = new Vector2(0f, 0f);
            br.offsetMin = new Vector2(5f, 4f); br.offsetMax = new Vector2(-5f, 8f);
            bar.GetComponent<Image>().raycastTarget = false;
            bars[i] = br;
            bar.SetActive(false);

            var key = Text("Key", root, new Vector2(x, size + 12f), new Vector2(size, 22f), 17f, TextAlignmentOptions.Center);
            key.text = (i + 1).ToString();
            key.color = new Color(1f, 1f, 1f, 0.8f);
        }
        message = Text("Message", root, new Vector2(0f, size + 46f), new Vector2(520f, 30f), 20f, TextAlignmentOptions.Center);
        message.color = new Color(1f, 0.45f, 0.38f);
        message.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (inventory == null || !inventory.IsSpawned) return;
        ulong me = inventory.OwnerClientId;
        for (int i = 0; i < frames.Length; i++)
        {
            var item = CarryItem.InSlot(me, i);
            bool selected = i == inventory.Active;
            frames[i].color = selected ? FrameOn : FrameOff;
            var sprite = inventory.IconFor(item);
            icons[i].enabled = sprite != null;
            icons[i].sprite = sprite;
            names[i].text = item != null && sprite == null ? ShortName(item.Kind) : "";

            string count = "";
            if (item != null && item.TryGetComponent<Pistol>(out var gun)) count = gun.Ammo.ToString();
            else if (item != null && item.TryGetComponent<AmmoBox>(out var box)) count = box.Rounds.ToString();
            counts[i].text = count;

            var melee = item != null ? item.GetComponent<MeleeWeapon>() : null;
            bars[i].gameObject.SetActive(melee != null);
            if (melee != null)
            {
                float c = melee.Condition01;
                bars[i].anchorMax = new Vector2(Mathf.Max(0.02f, c), 0f);
                bars[i].GetComponent<Image>().color = Color.Lerp(new Color(1f, 0.3f, 0.25f), new Color(0.45f, 0.95f, 0.45f), c);
            }
        }
        if (message.gameObject.activeSelf && Time.unscaledTime > messageUntil) message.gameObject.SetActive(false);
    }

    private static string ShortName(ItemKind kind)
    {
        switch (kind)
        {
            case ItemKind.Flashlight: return "LIGHT";
            case ItemKind.Pistol: return "GUN";
            case ItemKind.Food: return "FOOD";
            case ItemKind.Ammo: return "AMMO";
            case ItemKind.Axe: return "AXE";
            case ItemKind.Shovel: return "SHOVEL";
            case ItemKind.Map: return "MAP";
            default: return kind.ToString().ToUpperInvariant();
        }
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        if (name.StartsWith("Slot") || name == "Key" || name == "Message") r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
        r.sizeDelta = size;
        r.anchoredPosition = pos;
        return r;
    }

    private static TMP_Text Text(string name, Transform parent, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align)
    {
        var t = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        t.fontSize = fontSize;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    // A 2px square outline (9-sliced).
    private static Sprite Ring()
    {
        const int s = 16;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                bool edge = x < 2 || y < 2 || x >= s - 2 || y >= s - 2;
                tex.SetPixel(x, y, edge ? Color.white : Color.clear);
            }
        tex.filterMode = FilterMode.Point;
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(3, 3, 3, 3));
    }
}
