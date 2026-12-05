using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Tools > Dead Drop > Bake Cosmetics
// Takes every clothing mesh in Models/DeadDrop_Cosmetics.fbx (made in Blender/DeadDrop_Player.blend on the
// same rig), moves it into the player model's bind pose so it can ride the player's own bones, saves it
// under Models/Cosmetics, renders an icon for it and rebuilds Resources/CosmeticCatalog.asset.
// Re-run after exporting new clothes from Blender. Prices and names live in the table below.
public static class CosmeticsBaker
{
    private const string PlayerFbx = "Assets/Models/DeadDrop_Player.fbx";
    private const string CosmeticsFbx = "Assets/Models/DeadDrop_Cosmetics.fbx";
    private const string MeshFolder = "Assets/Models/Cosmetics";
    private const string IconFolder = "Assets/UI/Cosmetics";
    private const string CatalogPath = "Assets/Resources/CosmeticCatalog.asset";

    private struct Row
    {
        public string id, name, mesh; public CosmeticSlot slot; public int price; public bool onePiece; public string[] parts; public int[] tint;
        public Row(string id, string name, CosmeticSlot slot, int price, string mesh, bool onePiece = false)
        { this.id = id; this.name = name; this.slot = slot; this.price = price; this.mesh = mesh; this.onePiece = onePiece; parts = null; tint = null; }
        public static Row Default(string id, string name, CosmeticSlot slot, string[] parts, int[] tint)
        { var r = new Row(id, name, slot, 0, null); r.parts = parts; r.tint = tint; return r; }
    }

    // Shop order inside each tab. Price 0 = everyone owns it.
    private static readonly Row[] Table =
    {
        Row.Default("hair_short", "Short Hair", CosmeticSlot.Hair, new[] { "Cloth_Hair" }, new[] { 0, -1 }),
        new Row("hair_cap", "Ball Cap", CosmeticSlot.Hair, 120, "Hair_Cap"),
        new Row("hair_mohawk", "Mohawk", CosmeticSlot.Hair, 150, "Hair_Mohawk"),
        new Row("hair_afro", "Afro", CosmeticSlot.Hair, 200, "Hair_Afro"),
        new Row("hair_clown", "Clown Hair", CosmeticSlot.Hair, 250, "Hair_Clown"),

        Row.Default("shirt_tee", "Work Tee", CosmeticSlot.Shirt, new[] { "Cloth_Tee", "Cloth_Undershirt" }, new[] { 0, -1, 1 }),
        new Row("shirt_tank", "Tank Top", CosmeticSlot.Shirt, 100, "Shirt_Tank"),
        new Row("shirt_vest", "Hi-Vis Vest", CosmeticSlot.Shirt, 180, "Shirt_Vest"),
        new Row("shirt_hoodie", "Hoodie", CosmeticSlot.Shirt, 220, "Shirt_Hoodie"),
        new Row("shirt_jacket", "Work Jacket", CosmeticSlot.Shirt, 300, "Shirt_Jacket"),
        new Row("onepiece_maid", "Maid Outfit", CosmeticSlot.Shirt, 1000, "OnePiece_Maid", true),

        Row.Default("pants_jeans", "Jeans", CosmeticSlot.Pants, new[] { "Cloth_Pants" }, new[] { 0 }),
        new Row("pants_shorts", "Shorts", CosmeticSlot.Pants, 100, "Pants_Shorts"),
        new Row("pants_boxers", "Boxers", CosmeticSlot.Pants, 120, "Pants_Boxers"),
        new Row("pants_track", "Track Pants", CosmeticSlot.Pants, 160, "Pants_Track"),
        new Row("pants_cargo", "Cargo Pants", CosmeticSlot.Pants, 180, "Pants_Cargo"),

        Row.Default("shoes_boots", "Work Boots", CosmeticSlot.Shoes, new[] { "Cloth_Boots" }, new[] { 0, 1 }),
        new Row("shoes_flip", "Flip-Flops", CosmeticSlot.Shoes, 80, "Shoes_Flip"),
        new Row("shoes_rain", "Rain Boots", CosmeticSlot.Shoes, 140, "Shoes_Rain"),
        new Row("shoes_sneakers", "Sneakers", CosmeticSlot.Shoes, 150, "Shoes_Sneakers"),
        new Row("shoes_clown", "Clown Shoes", CosmeticSlot.Shoes, 250, "Shoes_Clown"),
    };

    [MenuItem("Tools/Dead Drop/Bake Cosmetics")]
    public static void Bake()
    {
        Directory.CreateDirectory(MeshFolder);
        Directory.CreateDirectory(IconFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));

        var player = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerFbx));
        var cos = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CosmeticsFbx));
        player.hideFlags = cos.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            var tee = Find<SkinnedMeshRenderer>(player, "Cloth_Tee");
            var boneIndex = new Dictionary<string, int>();
            for (int i = 0; i < tee.bones.Length; i++) boneIndex[tee.bones[i].name] = i;

            var catalog = AssetDatabase.LoadAssetAtPath<CosmeticCatalog>(CatalogPath);
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<CosmeticCatalog>(); AssetDatabase.CreateAsset(catalog, CatalogPath); }
            catalog.items.Clear();

            foreach (var row in Table)
            {
                var item = new CosmeticItem { id = row.id, displayName = row.name, slot = row.slot, price = row.price, onePiece = row.onePiece };
                if (row.mesh == null)
                {
                    item.modelParts = row.parts;
                    item.tint = row.tint;
                    var mats = new List<Material>();
                    foreach (var p in row.parts) mats.AddRange(Find<SkinnedMeshRenderer>(player, p).sharedMaterials);
                    item.defaultColors = DefaultColors(mats, row.tint);
                }
                else
                {
                    var src = Find<SkinnedMeshRenderer>(cos, row.mesh);
                    if (src == null) { Debug.LogError("Cosmetics FBX has no " + row.mesh); continue; }
                    item.mesh = Rebind(src, tee, boneIndex, row.mesh);
                    item.materials = src.sharedMaterials;
                    item.tint = new int[item.materials.Length];
                    for (int i = 0; i < item.materials.Length; i++)
                    {
                        string n = item.materials[i] != null ? item.materials[i].name : "";
                        item.tint[i] = n.Contains("_Tint0") ? 0 : n.Contains("_Tint1") ? 1 : -1;
                    }
                    item.defaultColors = DefaultColors(new List<Material>(item.materials), item.tint);
                }
                catalog.items.Add(item);
            }
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            // icons: the item on the model, framed on its part of the body
            foreach (var item in catalog.items) item.icon = RenderIcon(item, catalog);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("Baked " + catalog.items.Count + " cosmetics.");
        }
        finally
        {
            Object.DestroyImmediate(player);
            Object.DestroyImmediate(cos);
        }
    }

    private static T Find<T>(GameObject root, string name) where T : Component
    {
        foreach (var c in root.GetComponentsInChildren<T>(true)) if (c.name == name) return c;
        return null;
    }

    private static Color[] DefaultColors(List<Material> mats, int[] tint)
    {
        var colors = new Color[2] { Color.white, Color.white };
        for (int ch = 0; ch < 2; ch++)
            for (int i = 0; i < mats.Count && i < tint.Length; i++)
                if (tint[i] == ch && mats[i] != null) { colors[ch] = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : mats[i].color; break; }
        return colors;
    }

    // Same shape, but expressed in the player's Cloth_Tee space and bone order, with the player's bind poses.
    private static Mesh Rebind(SkinnedMeshRenderer src, SkinnedMeshRenderer tee, Dictionary<string, int> boneIndex, string name)
    {
        var baked = new Mesh();
        src.BakeMesh(baked, true);
        var toTee = tee.transform.worldToLocalMatrix * src.transform.localToWorldMatrix;
        var verts = baked.vertices; var normals = baked.normals;
        for (int i = 0; i < verts.Length; i++)
        {
            verts[i] = toTee.MultiplyPoint3x4(verts[i]);
            normals[i] = toTee.MultiplyVector(normals[i]).normalized;
        }
        var weights = src.sharedMesh.boneWeights;
        var map = new int[src.bones.Length];
        for (int i = 0; i < map.Length; i++)
        {
            if (!boneIndex.TryGetValue(src.bones[i].name, out map[i])) { Debug.LogWarning(name + ": bone " + src.bones[i].name + " not on the player"); map[i] = 0; }
        }
        for (int i = 0; i < weights.Length; i++)
        {
            var w = weights[i];
            w.boneIndex0 = map[w.boneIndex0]; w.boneIndex1 = map[w.boneIndex1]; w.boneIndex2 = map[w.boneIndex2]; w.boneIndex3 = map[w.boneIndex3];
            weights[i] = w;
        }

        string path = MeshFolder + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool fresh = mesh == null;
        if (fresh) mesh = new Mesh();
        mesh.Clear();
        mesh.name = name;
        mesh.vertices = verts;
        mesh.normals = normals;
        var uv = src.sharedMesh.uv; if (uv != null && uv.Length == verts.Length) mesh.uv = uv;
        mesh.subMeshCount = src.sharedMesh.subMeshCount;
        for (int s = 0; s < mesh.subMeshCount; s++) mesh.SetTriangles(src.sharedMesh.GetTriangles(s), s);
        mesh.boneWeights = weights;
        mesh.bindposes = tee.sharedMesh.bindposes;
        mesh.RecalculateBounds();
        if (fresh) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        Object.DestroyImmediate(baked);
        return mesh;
    }

    private static Sprite RenderIcon(CosmeticItem item, CosmeticCatalog catalog)
    {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var body = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerFbx), scene);
        var applier = body.AddComponent<OutfitApplier>();
        var outfit = Outfit.Default();
        outfit.Set(item.slot, catalog.items.IndexOf(item));
        applier.Apply(outfit);

        // only the item (and the body under it, for shape) is in the picture
        var b = new Bounds(); bool first = true;
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            bool mine = item.mesh != null ? r.name == "Cosmetic " + item.id : System.Array.IndexOf(item.modelParts, r.name) >= 0;
            if (!mine) continue;
            var rb = BakedBounds(r);
            if (first) { b = rb; first = false; } else b.Encapsulate(rb);
        }
        if (first) b = new Bounds(new Vector3(0, 1, 0), Vector3.one);
        foreach (var r in body.GetComponentsInChildren<Renderer>())
        {
            bool mine = item.mesh != null ? r.name == "Cosmetic " + item.id : System.Array.IndexOf(item.modelParts, r.name) >= 0;
            if (!mine) r.gameObject.SetActive(false);
        }

        var lightGo = new GameObject("L"); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.5f;
        lightGo.transform.rotation = Quaternion.Euler(35, -30, 0);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(lightGo, scene);
        var camGo = new GameObject("C"); var cam = camGo.AddComponent<Camera>();
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camGo, scene);
        cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
        cam.orthographic = true; cam.nearClipPlane = 0.01f; cam.farClipPlane = 20f; cam.enabled = false;
        var dir = new Vector3(0.45f, 0.25f, -1f).normalized;   // front (the model faces -Z), a little from the side and above
        cam.transform.position = b.center + dir * 5f; cam.transform.LookAt(b.center);
        float maxX = 0, maxY = 0;
        for (int i = 0; i < 8; i++)
        {
            var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            var l = cam.transform.InverseTransformPoint(c); maxX = Mathf.Max(maxX, Mathf.Abs(l.x)); maxY = Mathf.Max(maxY, Mathf.Abs(l.y));
        }
        cam.orthographicSize = Mathf.Max(maxX, maxY) * 1.1f;
        var rt = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, 256, 256), 0, 0); tex.Apply();
        RenderTexture.active = null;
        string path = IconFolder + "/" + item.id + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);

        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti.textureType != TextureImporterType.Sprite || ti.mipmapEnabled)
        {
            ti.textureType = TextureImporterType.Sprite; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // Where the (skinned) item really is: its posed vertices, not its loose culling bounds.
    private static Bounds BakedBounds(Renderer r)
    {
        var smr = r as SkinnedMeshRenderer;
        if (smr == null) return r.bounds;
        var m = new Mesh();
        smr.BakeMesh(m, true);
        var verts = m.vertices;
        var b = new Bounds(smr.transform.TransformPoint(verts.Length > 0 ? verts[0] : Vector3.zero), Vector3.zero);
        foreach (var v in verts) b.Encapsulate(smr.transform.TransformPoint(v));
        Object.DestroyImmediate(m);
        return b;
    }
}
