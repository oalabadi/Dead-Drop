using System;
using System.Collections.Generic;
using UnityEngine;

public enum CosmeticSlot : byte { Hair, Shirt, Pants, Shoes }

// One piece of clothing (or a hair style). Default items are the clothes already on the player model
// (shown by name); the rest carry their own skinned mesh, rebound onto the player's rig at runtime.
[Serializable]
public class CosmeticItem
{
    public string id;
    public string displayName;
    public CosmeticSlot slot;
    [Tooltip("Covers the shirt AND the pants (a dress, overalls...). Lives in the Shirt slot.")]
    public bool onePiece;
    [Tooltip("Shop price in credit ($). 0 = owned by everyone from the start.")]
    public int price;
    [Tooltip("Default items: the renderers on the player model to show (e.g. Cloth_Tee).")]
    public string[] modelParts = new string[0];
    [Tooltip("New items: the mesh, already in the player rig's bind pose (made by Tools > Dead Drop > Bake Cosmetics).")]
    public Mesh mesh;
    public Material[] materials = new Material[0];
    [Tooltip("Which colour each material follows: 0 = main, 1 = second, -1 = never recoloured. One entry per material (default items: per material of each part, in order).")]
    public int[] tint = new int[0];
    public Color[] defaultColors = new Color[0];
    public Sprite icon;

    public int Channels { get { int n = 0; foreach (var t in tint) n = Mathf.Max(n, t + 1); return n; } }
    public bool IsDefault => price <= 0;
}

[CreateAssetMenu(menuName = "Dead Drop/Cosmetic Catalog")]
public class CosmeticCatalog : ScriptableObject
{
    public List<CosmeticItem> items = new List<CosmeticItem>();

    private static CosmeticCatalog instance;
    public static CosmeticCatalog Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<CosmeticCatalog>("CosmeticCatalog");
            return instance;
        }
    }

    public CosmeticItem Get(int index) => index >= 0 && index < items.Count ? items[index] : null;
    public int IndexOf(string id) => items.FindIndex(i => i.id == id);

    // The look you start with in a slot.
    public int DefaultFor(CosmeticSlot slot) => items.FindIndex(i => i.slot == slot && i.IsDefault);
}
