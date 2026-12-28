using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Buildings for the rooftop games made of the Kenney city prefabs in their own proportions
// (2026-12-28, user: better looking buildings from the prefabs). One storey of the kit is about 0.45
// units, so 6.5-8.5 m per unit gives storeys of 3-4 m. A tall building is a model on top of a second
// one reaching the street, never one model pulled to the height; a long plot is a row of buildings.
// Facades: the kit's palette with the wall colour changed (Assets/Data/CityFacades), half of them
// with lit windows for the dusk.
public static class CityTowerKit
{
    private const string Folder = "Assets/Data/CityFacades";
    private const string Palette = "Assets/Kenney/city_kit/FBX format/Textures/colormap.png";

    // Flat roofs: a slab or a deck can lie on them.
    public static readonly string[] Flat =
    {
        "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-d", "building-f", "building-g",
        "building-h", "building-i", "building-l",
    };
    // Any roof, for the city around.
    public static readonly string[] Around =
    {
        "building-a", "building-b", "building-c", "building-d", "building-e", "building-f", "building-g", "building-h",
        "building-i", "building-j", "building-k", "building-l", "building-m", "building-n", "building-skyscraper-a",
    };
    public static readonly string[] High =
        { "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d", "building-skyscraper-e", "building-m" };
    private static readonly string[] Shafts = { "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-d" };

    // ---------- facades ----------

    private static readonly string[] WallNames = { "Plaster", "Brick", "Sand", "Slate", "Teal", "Rose" };
    private static readonly Color[] Walls =
    {
        new Color(0.93f, 0.9f, 0.86f), new Color(0.74f, 0.43f, 0.34f), new Color(0.88f, 0.72f, 0.5f),
        new Color(0.5f, 0.57f, 0.7f), new Color(0.42f, 0.62f, 0.62f), new Color(0.82f, 0.6f, 0.58f),
    };
    private static readonly Color[] Bases =   // the dark ground storeys and bands
    {
        new Color(0.36f, 0.35f, 0.38f), new Color(0.4f, 0.27f, 0.25f), new Color(0.46f, 0.36f, 0.29f),
        new Color(0.27f, 0.31f, 0.4f), new Color(0.23f, 0.35f, 0.38f), new Color(0.42f, 0.3f, 0.33f),
    };

    public static Material Facade(System.Random random) => Facade(random.Next(Walls.Length), random.NextDouble() < 0.55);

    public static Material Facade(int wall, bool lit)
    {
        string name = "CityFacade_" + WallNames[wall] + (lit ? "_Lit" : "");
        Material m = ClimbCourseBuilder.MaterialAsset(name, Color.white);
        if (m.GetTexture("_BaseMap") != null) return m;       // made before (kept as the user left it)
        m.SetTexture("_BaseMap", Texture(wall));
        m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        if (lit)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetTexture("_EmissionMap", Glow());
            m.SetColor("_EmissionColor", new Color(1.15f, 0.8f, 0.42f));
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Texture2D Texture(int wall) => Saved("Facade_" + WallNames[wall], (x, y, c) =>
    {
        // Palette cells of 32 x 128 px, the row counted from the top.
        if (y != 2) return c;
        if (x == 6 || x == 7) return Tint(c, Walls[wall]);                       // white walls
        if (x == 2 || x == 3) return Tint(c * 2.9f, Bases[wall]);                // dark storeys
        if (x == 0 || x == 1) return Color.Lerp(c, Bases[wall] * 1.35f, 0.45f);  // trims
        return c;
    });

    private static Texture2D Glow() => Saved("Glow_Windows", (x, y, c) => y == 1 && x >= 8 && x <= 11 ? new Color(c.b, c.b, c.b) : Color.black);

    private static Color Tint(Color c, Color by) => new Color(c.r * by.r, c.g * by.g, c.b * by.b, 1f);

    private static Texture2D Saved(string name, System.Func<int, int, Color, Color> paint)
    {
        string path = Folder + "/" + name + ".png";
        var made = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (made != null) return made;
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Data", "CityFacades");
        var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        t.LoadImage(File.ReadAllBytes(Palette));
        Color[] pixels = t.GetPixels();
        int w = t.width, h = t.height;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = paint(x * 16 / w, (h - 1 - y) * 4 / h, pixels[y * w + x]);
                pixels[y * w + x] = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
            }
        t.SetPixels(pixels);
        File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static void Paint(GameObject piece, Material facade)
    {
        if (piece == null) return;
        foreach (Renderer r in piece.GetComponentsInChildren<Renderer>())
        {
            Material[] all = r.sharedMaterials;
            for (int i = 0; i < all.Length; i++) all[i] = facade;
            r.sharedMaterials = all;
        }
    }

    // ---------- buildings ----------

    // Buildings filling a plot from the street up to "top" (all heights local to the parent): a row
    // along the longer side when the plot is long. No colliders.
    public static void Plot(Transform parent, string name, float x0, float x1, float z0, float z1, float street, float top,
        System.Random random, string[] models = null, float yaw = float.NaN)
    {
        Transform group = ForestBuildKit.New(name, parent).transform;
        float w = x1 - x0, d = z1 - z0;
        int count = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(w, d) / Mathf.Clamp(Mathf.Min(w, d), 6f, 10f)));
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count, b = (i + 1f) / count;
            Rect r = w >= d ? Rect.MinMaxRect(Mathf.Lerp(x0, x1, a), z0, Mathf.Lerp(x0, x1, b), z1)
                            : Rect.MinMaxRect(x0, Mathf.Lerp(z0, z1, a), x1, Mathf.Lerp(z0, z1, b));
            models ??= Flat;
            Tower(group, r, street, top, models[random.Next(models.Length)], Facade(random), random, yaw);
        }
    }

    // One building on a rectangle: the model at its own proportions under "top", and a wider block
    // under it down to the street.
    public static void Tower(Transform parent, Rect plot, float street, float top, string model, Material facade, System.Random random,
        float yaw = float.NaN)
    {
        if (float.IsNaN(yaw)) yaw = random.Next(4) * 90f;
        float height = Natural(model, plot, yaw);
        if (height > (top - street) * 0.7f)
        {
            Piece(parent, model, plot, street, top, yaw, facade);
            return;
        }
        Piece(parent, model, plot, top - height, top, yaw, facade);
        float grow = Mathf.Min(plot.width, plot.height) * 0.05f;
        var below = Rect.MinMaxRect(plot.xMin - grow, plot.yMin - grow, plot.xMax + grow, plot.yMax + grow);
        Piece(parent, Shafts[random.Next(Shafts.Length)], below, street, top - height + 0.4f, yaw, facade);
    }

    private static float Natural(string model, Rect plot, float yaw)
    {
        Bounds b = ForestBuildKit.Measure(ForestBuildKit.Kit(CityBuildKit.CityFolder, model));
        bool turned = Mathf.RoundToInt(yaw / 90f) % 2 != 0;
        float w = turned ? plot.height : plot.width, d = turned ? plot.width : plot.height;
        return b.size.y * Mathf.Sqrt(w / b.size.x * (d / b.size.z));
    }

    private static void Piece(Transform parent, string model, Rect plot, float bottom, float top, float yaw, Material facade) =>
        Paint(CityBuildKit.Fitted(parent, CityBuildKit.CityFolder, model, new Vector3(plot.center.x, bottom, plot.center.y),
            new Vector3(plot.width, top - bottom, plot.height), yaw, false), facade);

    // A building of the city around, in its own shape: "scale" metres per unit, its roof at "top".
    public static void Free(Transform parent, string model, Vector3 at, float scale, float street, System.Random random)
    {
        Bounds b = ForestBuildKit.Measure(ForestBuildKit.Kit(CityBuildKit.CityFolder, model));
        float yaw = random.Next(4) * 90f;
        bool turned = Mathf.RoundToInt(yaw / 90f) % 2 != 0;
        float w = (turned ? b.size.z : b.size.x) * scale, d = (turned ? b.size.x : b.size.z) * scale;
        Tower(parent, new Rect(at.x - w * 0.5f, at.z - d * 0.5f, w, d), street, at.y, model, Facade(random), random, yaw);
    }

    public static float Reach(string model, float scale)
    {
        Bounds b = ForestBuildKit.Measure(ForestBuildKit.Kit(CityBuildKit.CityFolder, model));
        return Mathf.Max(b.size.x, b.size.z) * scale;
    }
}
