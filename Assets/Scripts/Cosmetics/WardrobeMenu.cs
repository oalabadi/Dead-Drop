using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The LOCKER and SHOP pages (main menu > Costumes). Left: tabs (Hair, Shirts, Pants, Shoes) and the items.
// Right: your character, idle; hold the right mouse button and drag to turn it.
// Locker: click something you own to put it on and pick its colours (Apply / Cancel).
// Shop: click something to try it on, then BUY it with your credit. Bought items show up in the locker.
// The whole page is built from code when it first opens.
public class WardrobeMenu : MonoBehaviour
{
    public enum Mode { Locker, Shop }

    [SerializeField] private Mode mode;
    [Tooltip("The idle character model (same one that stands next to the van in the lobby).")]
    [SerializeField] private GameObject characterPrefab;
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Sprite arrowSprite;
    [Tooltip("Where the preview character stands, far from the menu scene.")]
    [SerializeField] private Vector3 stage = new Vector3(0f, -400f, 0f);

    private static readonly string[] TabNames = { "HAIR", "SHIRTS", "PANTS", "SHOES" };
    private static readonly Color Text = new Color(0.86f, 0.86f, 0.82f);
    private static readonly Color Dim = new Color(0.86f, 0.86f, 0.82f, 0.35f);
    private static readonly Color Card = new Color(1f, 1f, 1f, 0.015f);
    private static readonly Color CardOn = new Color(1f, 1f, 1f, 0.07f);
    private static readonly Color[] Palette =
    {
        new Color(0.04f, 0.04f, 0.045f), new Color(0.3f, 0.3f, 0.32f), new Color(0.62f, 0.62f, 0.6f), new Color(0.93f, 0.93f, 0.9f),
        new Color(0.45f, 0.08f, 0.08f), new Color(0.8f, 0.2f, 0.15f), new Color(0.95f, 0.5f, 0.12f), new Color(0.95f, 0.82f, 0.2f),
        new Color(0.2f, 0.32f, 0.15f), new Color(0.3f, 0.6f, 0.3f), new Color(0.15f, 0.45f, 0.55f), new Color(0.2f, 0.3f, 0.6f),
        new Color(0.12f, 0.14f, 0.28f), new Color(0.45f, 0.25f, 0.6f), new Color(0.85f, 0.4f, 0.65f), new Color(0.4f, 0.27f, 0.16f),
    };

    private bool built;
    private RectTransform listPage, colorPage, grid, swatches;
    private readonly List<TMP_Text> tabLabels = new List<TMP_Text>();
    private TMP_Text colorTitle, colorNote, buyLabel, shopNote;
    private Button buyButton;
    private readonly List<TMP_Text> channelLabels = new List<TMP_Text>();
    private Slider hue, sat, val;
    private Image satBack, valBack;
    private Texture2D satTex, valTex;
    private Sprite satSprite, valSprite;
    private RawImage preview;
    private RectTransform previewRect;

    private int tab;
    private int channel;
    private int selected = -1;   // shop: item being tried on
    private Outfit saved, working;
    private bool settingSliders;
    private CosmeticItem colorItem;

    private GameObject stageRoot;
    private OutfitApplier dummy;
    private RenderTexture rt;
    private float yaw;

    private CosmeticCatalog Cat => CosmeticCatalog.Instance;

    // ---------------- open / close ----------------

    private void OnEnable()
    {
        if (!built) Build();
        saved = Outfit.Mine();
        working = saved.Copy();
        selected = -1;
        yaw = 0f;
        ShowList();
        MakeStage();
        Dress();
    }

    private void OnDisable()
    {
        if (stageRoot != null) Destroy(stageRoot);
        stageRoot = null;
        dummy = null;
        if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
    }

    private void Update()
    {
        if (dummy == null) return;
        // RMB drag anywhere on the page turns the character
        var mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed)
            yaw -= mouse.delta.ReadValue().x * 0.35f;
        dummy.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    // ---------------- preview character ----------------

    private void MakeStage()
    {
        if (characterPrefab == null) return;
        stageRoot = new GameObject("Wardrobe Stage (" + mode + ")");
        stageRoot.transform.position = stage + (mode == Mode.Shop ? Vector3.right * 40f : Vector3.zero);
        var body = Instantiate(characterPrefab, stageRoot.transform);
        body.transform.localPosition = Vector3.zero;
        dummy = body.GetComponent<OutfitApplier>();
        if (dummy == null) dummy = body.AddComponent<OutfitApplier>();

        Canvas.ForceUpdateCanvases();
        var size = previewRect.rect.size;
        rt = new RenderTexture(Mathf.Max(64, (int)size.x), Mathf.Max(64, (int)size.y), 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        preview.texture = rt;

        var camGo = new GameObject("Camera");
        camGo.transform.SetParent(stageRoot.transform, false);
        camGo.transform.localPosition = new Vector3(0f, 1.0f, -4.6f);
        camGo.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.fieldOfView = 26f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 15f;
        cam.targetTexture = rt;

        AddLight(new Vector3(-1.6f, 2.4f, -2.4f), 3.2f, new Color(1f, 0.95f, 0.88f));
        AddLight(new Vector3(1.8f, 1.4f, -1.5f), 1.4f, new Color(0.75f, 0.82f, 1f));
        AddLight(new Vector3(0f, 2.2f, 1.8f), 1.6f, Color.white);
    }

    private void AddLight(Vector3 at, float intensity, Color color)
    {
        var go = new GameObject("Light");
        go.transform.SetParent(stageRoot.transform, false);
        go.transform.localPosition = at;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 8f;
        l.intensity = intensity;
        l.color = color;
        l.shadows = LightShadows.None;
    }

    private void Dress()
    {
        if (dummy != null) dummy.Apply(working);
    }

    // ---------------- lists ----------------

    private static bool Owns(CosmeticItem it)
    {
        if (it.IsDefault) return true;
        foreach (var id in SaveSystem.LoadCostumes().ownedItems ?? new string[0]) if (id == it.id) return true;
        return false;
    }

    private void SelectTab(int t)
    {
        tab = t;
        for (int i = 0; i < tabLabels.Count; i++) tabLabels[i].color = i == tab ? Color.white : Dim;
        FillGrid();
    }

    private void ShowList()
    {
        listPage.gameObject.SetActive(true);
        colorPage.gameObject.SetActive(false);
        SelectTab(tab);
        UpdateBuy();
    }

    private void FillGrid()
    {
        for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);
        if (Cat == null) return;
        int n = 0;
        for (int i = 0; i < Cat.items.Count; i++)
        {
            var it = Cat.items[i];
            if ((int)it.slot != tab) continue;
            if (mode == Mode.Locker ? !Owns(it) : it.IsDefault) continue;
            MakeCard(i, it, n++);
        }
    }

    private void MakeCard(int index, CosmeticItem it, int n)
    {
        const float w = 170f, h = 210f, gap = 18f;
        var card = Rect("Item " + it.id, grid);
        card.anchorMin = card.anchorMax = new Vector2(0f, 1f);
        card.pivot = new Vector2(0f, 1f);
        card.sizeDelta = new Vector2(w, h);
        card.anchoredPosition = new Vector2((n % 4) * (w + gap), -(n / 4) * (h + gap));
        bool on = mode == Mode.Shop ? selected == index : working.items[(int)it.slot] == index;
        var bg = card.gameObject.AddComponent<Image>();
        bg.color = on ? CardOn : Card;
        var btn = card.gameObject.AddComponent<Button>();
        var cb = btn.colors; cb.highlightedColor = new Color(1.6f, 1.6f, 1.6f, 1f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f); btn.colors = cb;
        btn.onClick.AddListener(() => Pick(index));

        if (it.icon != null)
        {
            var icon = Rect("Icon", card);
            Place(icon, new Vector2(0f, -10f), new Vector2(130f, 130f), new Vector2(0.5f, 1f));
            var img = icon.gameObject.AddComponent<Image>();
            img.sprite = it.icon; img.preserveAspect = true; img.raycastTarget = false;
        }
        var name = Label(card, it.displayName.ToUpperInvariant(), 20, TextAlignmentOptions.Center);
        Place(name.rectTransform, new Vector2(0f, -146f), new Vector2(w - 8f, 28f), new Vector2(0.5f, 1f));
        string under = null; Color underColor = Dim;
        if (mode == Mode.Shop)
        {
            if (Owns(it)) under = "OWNED";
            else { under = "$" + it.price.ToString("N0"); underColor = DayScreens.CreditOrange; }
        }
        else if (it.Channels > 0) under = it.Channels == 1 ? "1 COLOR" : "2 COLORS";
        if (under != null)
        {
            var u = Label(card, under, 20, TextAlignmentOptions.Center);
            u.color = underColor;
            Place(u.rectTransform, new Vector2(0f, -174f), new Vector2(w - 8f, 26f), new Vector2(0.5f, 1f));
        }
    }

    private void Pick(int index)
    {
        var it = Cat.Get(index);
        if (it == null) return;
        int slot = (int)it.slot;
        if (mode == Mode.Locker)
        {
            if (saved.items[slot] == index) { working.items[slot] = index; working.colorA[slot] = saved.colorA[slot]; working.colorB[slot] = saved.colorB[slot]; }
            else working.Set(it.slot, index);
            Dress();
            OpenColors(it);
        }
        else
        {
            // try it on: only that slot changes, the rest stays what you wear
            working = saved.Copy();
            working.Set(it.slot, index);
            selected = index;
            Dress();
            FillGrid();
            UpdateBuy();
        }
    }

    // ---------------- colours (locker) ----------------

    private void OpenColors(CosmeticItem it)
    {
        colorItem = it;
        listPage.gameObject.SetActive(false);
        colorPage.gameObject.SetActive(true);
        colorTitle.text = it.displayName.ToUpperInvariant();
        int channels = it.Channels;
        for (int i = 0; i < channelLabels.Count; i++)
            channelLabels[i].transform.parent.gameObject.SetActive(i < channels && channels > 1);
        bool colorable = channels > 0;
        colorNote.gameObject.SetActive(!colorable);
        swatches.gameObject.SetActive(colorable);
        hue.transform.parent.gameObject.SetActive(colorable);
        SelectChannel(0);
    }

    private void SelectChannel(int c)
    {
        channel = c;
        for (int i = 0; i < channelLabels.Count; i++) channelLabels[i].color = i == channel ? Color.white : Dim;
        if (colorItem == null || colorItem.Channels == 0) return;
        SetSliders(working.GetColor((int)colorItem.slot, channel));
    }

    private void SetSliders(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        settingSliders = true;
        hue.value = h; sat.value = s; val.value = v;
        settingSliders = false;
        UpdateSliderBacks();
    }

    private void OnSlider()
    {
        UpdateSliderBacks();
        if (settingSliders || colorItem == null) return;
        SetColor(Color.HSVToRGB(hue.value, sat.value, val.value));
    }

    private void SetColor(Color c)
    {
        working.SetColor((int)colorItem.slot, channel, c);
        Dress();
    }

    private void UpdateSliderBacks()
    {
        if (satBack == null) return;
        float v = Mathf.Max(0.25f, val.value);
        satBack.sprite = Gradient(Color.HSVToRGB(hue.value, 0f, v), Color.HSVToRGB(hue.value, 1f, v), ref satTex, ref satSprite);
        valBack.sprite = Gradient(Color.black, Color.HSVToRGB(hue.value, sat.value, 1f), ref valTex, ref valSprite);
    }

    private void Apply()
    {
        saved = working.Copy();
        var save = SaveSystem.LoadCostumes();
        save.outfit = saved.ToString();
        SaveSystem.SaveCostumes(save);
        if (LobbyState.Instance != null) LobbyState.Instance.SetMyOutfit();
        ShowList();
    }

    private void Cancel()
    {
        working = saved.Copy();
        Dress();
        ShowList();
    }

    // ---------------- buying (shop) ----------------

    private void UpdateBuy()
    {
        if (buyButton == null) return;
        var it = Cat != null ? Cat.Get(selected) : null;
        buyButton.gameObject.SetActive(it != null);
        if (it == null) { shopNote.text = ""; return; }
        bool owned = Owns(it);
        int cents = SaveSystem.LoadCostumes().creditCents;
        bool afford = cents >= it.price * 100;
        var orange = DayScreens.CreditOrange;
        buyLabel.text = owned ? "OWNED" : "BUY $" + it.price.ToString("N0");
        buyLabel.color = owned ? Dim : afford ? orange : new Color(orange.r, orange.g, orange.b, 0.35f);
        buyButton.interactable = !owned && afford;
        shopNote.text = owned ? "It's in your locker." : afford ? "" : "Not enough credit.";
    }

    private void Buy()
    {
        var it = Cat.Get(selected);
        if (it == null || Owns(it)) return;
        var save = SaveSystem.LoadCostumes();
        if (save.creditCents < it.price * 100) return;
        save.creditCents -= it.price * 100;
        var owned = new List<string>(save.ownedItems ?? new string[0]) { it.id };
        save.ownedItems = owned.ToArray();
        SaveSystem.SaveCostumes(save);
        foreach (var label in GetComponentsInChildren<CreditsLabel>(true)) label.Refresh();
        FillGrid();
        UpdateBuy();
        shopNote.text = "Bought! It's in your locker.";
    }

    // ---------------- building the page ----------------

    private void Build()
    {
        built = true;
        var root = (RectTransform)transform;
        // the page fills the screen (the main column hides while it's open)
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = Vector2.zero; root.sizeDelta = Vector2.zero;

        var title = Label(root, mode == Mode.Locker ? "LOCKER" : "SHOP", 54, TextAlignmentOptions.Left);
        title.characterSpacing = 6f;
        Place(title.rectTransform, new Vector2(150f, -70f), new Vector2(600f, 76f), new Vector2(0f, 1f), new Vector2(0f, 0.5f));

        for (int i = 0; i < TabNames.Length; i++)
        {
            int t = i;
            var b = Rect("Tab " + TabNames[i], root);
            Place(b, new Vector2(150f + i * 190f, -160f), new Vector2(170f, 50f), new Vector2(0f, 1f), new Vector2(0f, 0.5f));
            var img = b.gameObject.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0);
            b.gameObject.AddComponent<Button>().onClick.AddListener(() => SelectTab(t));
            var l = Label(b, TabNames[i], 32, TextAlignmentOptions.Left);
            l.characterSpacing = 4f;
            Stretch(l.rectTransform);
            tabLabels.Add(l);
        }

        // list page
        listPage = Rect("List", root);
        Place(listPage, new Vector2(150f, -230f), new Vector2(800f, 760f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        grid = Rect("Grid", listPage);
        Stretch(grid);
        if (mode == Mode.Shop)
        {
            var bb = Rect("Buy", listPage);
            Place(bb, new Vector2(0f, -490f), new Vector2(420f, 70f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            var bimg = bb.gameObject.AddComponent<Image>(); bimg.color = new Color(1f, 0.6f, 0.15f, 0.08f);
            buyButton = bb.gameObject.AddComponent<Button>();
            buyButton.onClick.AddListener(Buy);
            buyLabel = Label(bb, "BUY", 40, TextAlignmentOptions.Center);
            buyLabel.characterSpacing = 4f;
            Stretch(buyLabel.rectTransform);
            shopNote = Label(listPage, "", 24, TextAlignmentOptions.Left);
            shopNote.color = Dim;
            Place(shopNote.rectTransform, new Vector2(0f, -572f), new Vector2(800f, 34f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        }

        // colour page (locker)
        colorPage = Rect("Colors", root);
        Place(colorPage, new Vector2(150f, -230f), new Vector2(800f, 760f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        var back = Rect("Back", colorPage);
        Place(back, new Vector2(0f, -4f), new Vector2(48f, 48f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        var backImg = back.gameObject.AddComponent<Image>(); backImg.sprite = arrowSprite; backImg.color = Text; backImg.preserveAspect = true;
        back.gameObject.AddComponent<Button>().onClick.AddListener(Cancel);
        colorTitle = Label(colorPage, "", 36, TextAlignmentOptions.Left);
        colorTitle.characterSpacing = 4f;
        Place(colorTitle.rectTransform, new Vector2(70f, 0f), new Vector2(700f, 56f), new Vector2(0f, 1f), new Vector2(0f, 1f));

        for (int i = 0; i < 2; i++)
        {
            int c = i;
            var b = Rect("Channel " + (i + 1), colorPage);
            Place(b, new Vector2(i * 200f, -80f), new Vector2(180f, 44f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            var img = b.gameObject.AddComponent<Image>(); img.color = new Color(0, 0, 0, 0);
            b.gameObject.AddComponent<Button>().onClick.AddListener(() => SelectChannel(c));
            var l = Label(b, "COLOR " + (i + 1), 26, TextAlignmentOptions.Left);
            Stretch(l.rectTransform);
            channelLabels.Add(l);
        }
        colorNote = Label(colorPage, "This one can't be recolored.", 26, TextAlignmentOptions.Left);
        colorNote.color = Dim;
        Place(colorNote.rectTransform, new Vector2(0f, -90f), new Vector2(700f, 40f), new Vector2(0f, 1f), new Vector2(0f, 1f));

        swatches = Rect("Swatches", colorPage);
        Place(swatches, new Vector2(0f, -150f), new Vector2(560f, 140f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        for (int i = 0; i < Palette.Length; i++)
        {
            var col = Palette[i];
            var s = Rect("Swatch", swatches);
            Place(s, new Vector2((i % 8) * 70f, -(i / 8) * 70f), new Vector2(58f, 58f), new Vector2(0f, 1f), new Vector2(0f, 1f));
            var img = s.gameObject.AddComponent<Image>(); img.color = col;
            s.gameObject.AddComponent<Button>().onClick.AddListener(() => { SetSliders(col); SetColor(col); });
        }

        var sliders = Rect("Sliders", colorPage);
        Place(sliders, new Vector2(0f, -310f), new Vector2(560f, 220f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        Image hueBack;
        hue = MakeSlider(sliders, "HUE", 0f, out hueBack);
        sat = MakeSlider(sliders, "SATURATION", -75f, out satBack);
        val = MakeSlider(sliders, "BRIGHTNESS", -150f, out valBack);
        hueBack.sprite = HueStrip();

        var apply = TextButton(colorPage, "APPLY", new Vector2(0f, -600f), Apply);
        var cancel = TextButton(colorPage, "CANCEL", new Vector2(240f, -600f), Cancel);
        apply.color = Color.white;
        cancel.color = Text;

        // character preview (behind everything else on the page)
        previewRect = Rect("Preview", root);
        previewRect.anchorMin = new Vector2(0.52f, 0.06f);
        previewRect.anchorMax = new Vector2(0.97f, 0.9f);
        previewRect.offsetMin = previewRect.offsetMax = Vector2.zero;
        preview = previewRect.gameObject.AddComponent<RawImage>();
        preview.raycastTarget = false;
        previewRect.SetAsFirstSibling();

        // darken the menu scene behind the page so the character reads on its own
        var shade = Rect("Shade", root);
        Stretch(shade);
        var shadeImg = shade.gameObject.AddComponent<Image>();
        shadeImg.color = new Color(0f, 0f, 0f, 0.82f);
        shadeImg.raycastTarget = false;
        shade.SetAsFirstSibling();
    }

    private Slider MakeSlider(RectTransform parent, string name, float y, out Image background)
    {
        var label = Label(parent, name, 20, TextAlignmentOptions.Left);
        label.color = new Color(Text.r, Text.g, Text.b, 0.6f);
        Place(label.rectTransform, new Vector2(0f, y), new Vector2(560f, 26f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        var go = Rect(name + " Slider", parent);
        Place(go, new Vector2(0f, y - 30f), new Vector2(560f, 26f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        background = go.gameObject.AddComponent<Image>();
        var area = Rect("Handle Area", go); Stretch(area); area.offsetMin = new Vector2(6f, 0f); area.offsetMax = new Vector2(-6f, 0f);
        var handle = Rect("Handle", area);
        handle.sizeDelta = new Vector2(10f, 34f);
        var himg = handle.gameObject.AddComponent<Image>(); himg.color = Color.white;
        var outline = handle.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, 0.8f); outline.effectDistance = new Vector2(2f, 2f);
        var s = go.gameObject.AddComponent<Slider>();
        s.handleRect = handle;
        s.targetGraphic = himg;
        s.minValue = 0f; s.maxValue = 1f;
        s.transition = Selectable.Transition.None;
        s.onValueChanged.AddListener(_ => OnSlider());
        return s;
    }

    private TMP_Text TextButton(RectTransform parent, string text, Vector2 at, UnityEngine.Events.UnityAction click)
    {
        var b = Rect(text, parent);
        Place(b, at, new Vector2(220f, 64f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        var img = b.gameObject.AddComponent<Image>(); img.color = new Color(1f, 1f, 1f, 0.06f);
        b.gameObject.AddComponent<Button>().onClick.AddListener(click);
        var l = Label(b, text, 32, TextAlignmentOptions.Center);
        l.characterSpacing = 4f;
        Stretch(l.rectTransform);
        return l;
    }

    // ---------------- small UI helpers ----------------

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private TMP_Text Label(Transform parent, string text, float size, TextAlignmentOptions align)
    {
        var r = Rect("Label", parent);
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text; t.fontSize = size; t.alignment = align; t.color = Text;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Ellipsis;
        t.raycastTarget = false;
        return t;
    }

    private static void Place(RectTransform r, Vector2 pos, Vector2 size, Vector2 anchor, Vector2? pivot = null)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot ?? anchor;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    private static Sprite HueStrip()
    {
        var tex = new Texture2D(256, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 256; x++) tex.SetPixel(x, 0, Color.HSVToRGB(x / 255f, 0.85f, 0.95f));
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 256, 1), new Vector2(0.5f, 0.5f));
    }

    private static Sprite Gradient(Color a, Color b, ref Texture2D tex, ref Sprite sprite)
    {
        if (tex == null) tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++) tex.SetPixel(x, 0, Color.Lerp(a, b, x / 63f));
        tex.Apply();
        if (sprite == null) sprite = Sprite.Create(tex, new Rect(0, 0, 64, 1), new Vector2(0.5f, 0.5f));
        return sprite;
    }
}
