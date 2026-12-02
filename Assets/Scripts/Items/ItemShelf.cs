using System.Collections.Generic;
using UnityEngine;

// A surface items snap onto, split into a grid of cells. Put the object at the centre of the
// surface (Y = top of the board) and set the area; the gizmo shows the cells when selected.
// Items take as many cells as their size needs, can be turned 90° with R, and must fit under
// the clearance (the board above).
public class ItemShelf : MonoBehaviour
{
    // SmallItems: flashlights, pistols, ammo, food. Tools: axes and shovels (the wall hangers).
    public enum Accepts { Packages, FuelCans, Anything, Maps, SmallItems, Tools }

    public static readonly List<ItemShelf> All = new List<ItemShelf>();

    [Tooltip("Unique number per shelf in the scene (used over the network).")]
    [SerializeField] private int id;
    [Tooltip("Usable surface: X = across, Y = along (metres).")]
    [SerializeField] private Vector2 area = new Vector2(0.36f, 0.9f);
    [SerializeField] private Vector2 cellSize = new Vector2(0.15f, 0.15f);
    [Tooltip("Free height above the surface.")]
    [SerializeField] private float clearance = 0.46f;
    [SerializeField] private Accepts accepts = Accepts.Packages;
    [Tooltip("Storage upgrade tier needed to use this shelf (0 = stock van).")]
    [SerializeField] private int unlockTier;
    [Tooltip("Shown while the shelf is locked (a strap, a net, a sign...). Optional.")]
    [SerializeField] private GameObject lockedVisual;
    [Tooltip("Wall hanger: the shelf's up points out of the wall, its Z points up. Each column is one hook; " +
             "items hang from the top edge whatever their length.")]
    [SerializeField] private bool hanger;

    public int Id => id;
    public bool ForMaps => accepts == Accepts.Maps;
    public float Clearance => clearance;
    public int Columns => Mathf.Max(1, Mathf.FloorToInt(area.x / cellSize.x + 0.001f));
    public int Rows => Mathf.Max(1, Mathf.FloorToInt(area.y / cellSize.y + 0.001f));
    public bool Unlocked => unlockTier <= UpgradeManager.StorageTier;

    private void OnEnable()
    {
        All.Add(this);
        UpgradeManager.Changed += RefreshLock;
        RefreshLock();
    }

    private void OnDisable()
    {
        All.Remove(this);
        UpgradeManager.Changed -= RefreshLock;
    }

    private void RefreshLock()
    {
        if (lockedVisual != null) lockedVisual.SetActive(!Unlocked);
    }

    public static ItemShelf Find(int shelfId)
    {
        foreach (var s in All)
        {
            if (s.id == shelfId)
                return s;
        }
        return null;
    }

    // Is a local point over this shelf's surface (with a little margin)?
    public bool IsOver(Vector3 localPoint, float margin = 0.05f) =>
        Mathf.Abs(localPoint.x) <= area.x * 0.5f + margin && Mathf.Abs(localPoint.z) <= area.y * 0.5f + margin;

    public bool Takes(CarryItem item)
    {
        if (item == null || !Unlocked) return false;
        if (accepts == Accepts.Anything) return true;
        if (accepts == Accepts.FuelCans) return item.Kind == ItemKind.FuelCan;
        if (accepts == Accepts.Maps) return item.Kind == ItemKind.Map;
        if (accepts == Accepts.Tools) return item.Kind == ItemKind.Axe || item.Kind == ItemKind.Shovel;
        if (accepts == Accepts.SmallItems) return item.Kind == ItemKind.Flashlight || item.Kind == ItemKind.Pistol || item.Kind == ItemKind.Ammo || item.Kind == ItemKind.Food;
        if (item.Kind == ItemKind.Map) return false;   // maps only go on the printer tray
        // Package shelves also hold the spare engine / gearbox crates.
        return item.Kind == ItemKind.Package || item.Kind == ItemKind.EnginePart || item.Kind == ItemKind.GearboxPart || item.Kind == ItemKind.Reviver;
    }

    // Cells the item covers (x across, y along).
    // "Rotated" stands the item up on its end (R while carrying): its length becomes its height.
    public static float Height(CarryItem item, bool upright) => upright ? item.Size.z : item.Size.y;
    public static float Length(CarryItem item, bool upright) => upright ? item.Size.y : item.Size.z;

    public Vector2Int Footprint(CarryItem item, bool rotated)
    {
        if (hanger) return new Vector2Int(1, Rows);   // one hook, the whole height
        float w = item.Size.x;
        float l = Length(item, rotated);
        return new Vector2Int(Mathf.Max(1, Mathf.CeilToInt(w / cellSize.x - 0.02f)),
                              Mathf.Max(1, Mathf.CeilToInt(l / cellSize.y - 0.02f)));
    }

    public bool Fits(CarryItem item, int x, int z, bool rotated, CarryItem ignore) =>
        Fits(item, x, z, rotated, ignore, out _);

    // Items stack: whatever is already under the footprint is the floor for this one.
    // It fits if it's inside the grid and its top stays under the clearance.
    public bool Fits(CarryItem item, int x, int z, bool rotated, CarryItem ignore, out float baseHeight)
    {
        baseHeight = 0f;
        if (hanger) rotated = false;
        if (!Takes(item) || Height(item, rotated) > clearance + 0.001f)
            return false;

        var fp = Footprint(item, rotated);
        if (x < 0 || z < 0 || x + fp.x > Columns || z + fp.y > Rows)
            return false;

        baseHeight = StackHeight(x, z, fp, item, ignore);
        return baseHeight + Height(item, rotated) <= clearance + 0.001f;
    }

    // Top of the highest stowed item under this footprint (0 = the bare shelf).
    public float StackHeight(int x, int z, Vector2Int fp, CarryItem item, CarryItem ignore)
    {
        float top = 0f;
        foreach (var other in CarryItem.All)
        {
            if (other == ignore || other == item || other.State != ItemState.Stowed || other.Spot.Shelf != id)
                continue;
            if (Overlaps(x, z, fp, other))
                top = Mathf.Max(top, other.Spot.Base + Height(other, other.Spot.Rotated));
        }
        return top;
    }

    // Is anything stacked on top of this item?
    public bool HasSomethingOnTop(CarryItem item)
    {
        var s = item.Spot;
        var fp = Footprint(item, s.Rotated);
        float top = s.Base + Height(item, s.Rotated) - 0.01f;
        foreach (var other in CarryItem.All)
        {
            if (other == item || other.State != ItemState.Stowed || other.Spot.Shelf != id)
                continue;
            if (other.Spot.Base >= top && Overlaps(s.X, s.Z, fp, other))
                return true;
        }
        return false;
    }

    private bool Overlaps(int x, int z, Vector2Int fp, CarryItem other)
    {
        var ofp = Footprint(other, other.Spot.Rotated);
        return x < other.Spot.X + ofp.x && other.Spot.X < x + fp.x &&
               z < other.Spot.Z + ofp.y && other.Spot.Z < z + fp.y;
    }

    // Best cell for an item centred on a point given in this shelf's local space.
    public void CellAt(Vector3 localPoint, CarryItem item, bool rotated, out int x, out int z)
    {
        var fp = Footprint(item, rotated);
        x = Mathf.RoundToInt((localPoint.x + area.x * 0.5f) / cellSize.x - fp.x * 0.5f);
        z = Mathf.RoundToInt((localPoint.z + area.y * 0.5f) / cellSize.y - fp.y * 0.5f);
        x = Mathf.Clamp(x, 0, Mathf.Max(0, Columns - fp.x));
        z = Mathf.Clamp(z, 0, Mathf.Max(0, Rows - fp.y));
    }

    // Where the item's bottom-centre goes, in this shelf's local space.
    public Vector3 LocalSpot(CarryItem item, int x, int z, bool rotated, float baseHeight)
    {
        var fp = Footprint(item, rotated);
        if (hanger)   // hangs from the top edge
            return new Vector3(-area.x * 0.5f + (x + 0.5f) * cellSize.x, baseHeight, area.y * 0.5f - item.Size.z * 0.5f);
        return new Vector3(-area.x * 0.5f + (x + fp.x * 0.5f) * cellSize.x, baseHeight,
                           -area.y * 0.5f + (z + fp.y * 0.5f) * cellSize.y);
    }

    public void WorldSpot(CarryItem item, int x, int z, bool rotated, float baseHeight, out Vector3 position, out Quaternion rotation)
    {
        bool up = rotated && !hanger;
        var local = LocalSpot(item, x, z, up, baseHeight);
        // Stood up: tipped onto its back end. Its pivot (bottom centre) then sits half its length
        // up and half its height along the shelf, so the box lands on the footprint.
        if (up) local += new Vector3(0f, item.Size.z * 0.5f, item.Size.y * 0.5f);
        position = transform.TransformPoint(local);
        rotation = transform.rotation * (up ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.identity);
    }

    // Ray against the space above the shelf (local box from the surface up to the clearance).
    public bool RayHit(Ray worldRay, out float distance, out Vector3 localPoint)
    {
        var o = transform.InverseTransformPoint(worldRay.origin);
        var d = transform.InverseTransformDirection(worldRay.direction);
        var min = new Vector3(-area.x * 0.5f, 0f, -area.y * 0.5f);
        var max = new Vector3(area.x * 0.5f, clearance, area.y * 0.5f);

        float tMin = 0f, tMax = float.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            if (Mathf.Abs(d[i]) < 1e-6f)
            {
                if (o[i] < min[i] || o[i] > max[i]) { distance = 0f; localPoint = default; return false; }
                continue;
            }
            float t1 = (min[i] - o[i]) / d[i], t2 = (max[i] - o[i]) / d[i];
            if (t1 > t2) { var tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) { distance = 0f; localPoint = default; return false; }
        }

        localPoint = o + d * tMin;
        distance = tMin * transform.TransformVector(d).magnitude;
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.7f);
        for (int x = 0; x < Columns; x++)
        {
            for (int z = 0; z < Rows; z++)
            {
                var c = new Vector3(-area.x * 0.5f + (x + 0.5f) * cellSize.x, 0.005f, -area.y * 0.5f + (z + 0.5f) * cellSize.y);
                Gizmos.DrawWireCube(c, new Vector3(cellSize.x * 0.95f, 0.001f, cellSize.y * 0.95f));
            }
        }
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.25f);
        Gizmos.DrawWireCube(new Vector3(0f, clearance * 0.5f, 0f), new Vector3(area.x, clearance, area.y));
    }
}
