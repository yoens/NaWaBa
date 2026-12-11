using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Bake shared, collider-free fixtures onto the saved castle and newly built layouts.
public static class KeepInteriorArt
{
    private const string Folder = "Assets/Materials/NaWaBa/";
    private const string UndoName = "Dress Keep Interior";

    private static Material Material(string name) =>
        AssetDatabase.LoadAssetAtPath<Material>(Folder + name + ".mat");

    // The outer bottom corner of the forged cheek should reverse inside the recess.
    internal static float AxeSwing(float cell)
    {
        const float drop = 2.6f + .72f, width = .61f;
        float radius = Mathf.Sqrt(drop * drop + width * width);
        float target = Mathf.Min(cell * .5f - .24f, radius);
        return Mathf.Clamp((Mathf.Asin(target / radius) - Mathf.Atan2(width, drop)) * Mathf.Rad2Deg, 10f, 55f);
    }

    internal static void AddCorridorDetails(Transform root, string[] rows, Vector2Int start, float cell)
    {
        var camera = root.gameObject.scene.GetRootGameObjects()
            .SelectMany(go => go.GetComponentsInChildren<ClimbCameraController>(true)).First();
        // The follow camera stays inside the corridors: walls, partitions and axe slots sit on the
        // Default layer, so it collides with Default as well as Ground, with a ball wide enough to
        // keep the lens off the dressed wall faces (2026-12-11, no more see-through walls).
        var view = new SerializedObject(camera);
        view.FindProperty("obstacleMask").intValue |= 1 << 0;
        view.FindProperty("collisionRadius").floatValue = 0.35f;
        view.ApplyModifiedProperties();
        var stone = Masonry("KeepAshlar");
        var dark = Material("CastleStoneDark");
        var iron = Material("KeepIron");
        Transform Group(string name)
        {
            var group = new GameObject(name);
            group.transform.SetParent(root, false);
            Undo.RegisterCreatedObjectUndo(group, UndoName);
            return group.transform;
        }
        var screen = new Fixture();
        screen.Part(stone, new(0,1.62f,0), new(cell,3.24f,.32f));
        screen.Part(dark, new(0,.13f,0), new(cell,.26f,.42f));
        screen.Part(dark, new(0,3.25f,0), new(cell,.16f,.42f));
        Transform maze = Group("Maze Partitions");
        foreach (var (a,b) in KeepLayout.Partitions(rows))
        {
            Vector2 centre = ((Vector2)a + (Vector2)b) * .5f - start;
            Renderer panel = screen.Place(maze, "Masonry Partition", new(centre.x*cell,0,-centre.y*cell),
                Quaternion.Euler(0,a.x == b.x ? 0 : 90,0));
            var box = Undo.AddComponent<BoxCollider>(panel.gameObject);
            box.center = Vector3.up * 1.65f;
            box.size = new Vector3(cell,3.3f,.42f);
        }

        var niche = new Fixture();
        // The two jambs and the lintel enclose an open, iron-lined blade slot.
        foreach (int side in new[] { -1, 1 })
        {
            niche.Part(stone,new(side*.55f,1.47f,.26f),new(.62f,2.94f,.52f));
            niche.Part(iron,new(side*.24f,1.5f,.24f),new(.045f,2.45f,.46f));
        }
        niche.Part(dark,new(0,.15f,.27f),new(1.82f,.3f,.54f));
        niche.Part(stone,new(0,2.87f,.29f),new(1.82f,.3f,.58f));
        niche.Part(dark,new(0,1.5f,.025f),new(.47f,2.48f,.05f));
        var recesses = Group("Axe Recesses");
        foreach (TrapPendulum pendulum in root.Find("Traps").GetComponentsInChildren<TrapPendulum>())
        {
            Transform trap = pendulum.transform.parent;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 position = trap.TransformPoint(Vector3.right * side * (cell*.5f-.15f));
                var mouth = niche.Place(recesses, "Axe Wall Slot", recesses.InverseTransformPoint(position),
                    Quaternion.Inverse(recesses.rotation) * Quaternion.LookRotation(-side*trap.right,trap.up));
                var box = Undo.AddComponent<BoxCollider>(mouth.gameObject);
                box.center = new Vector3(0,1.48f,.26f);
                box.size = new Vector3(1.72f,2.96f,.52f);
            }
        }
    }

    private static Material Masonry(string name)
    {
        Material mat = Material(name);
        if (mat != null) return mat;
        string relief = Folder + name + "Relief.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(relief);
        importer.textureType = TextureImporterType.NormalMap;
        importer.convertToNormalmap = true;
        importer.heightmapScale = 0.07f;
        importer.SaveAndReimport();
        mat = ClimbCourseBuilder.MaterialAsset(name, Color.white);
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + name + ".png"));
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(relief));
        mat.EnableKeyword("_NORMALMAP");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // One shared mesh per distinct fixture, with one submesh per finish.
    private sealed class Fixture
    {
        private readonly Dictionary<Material, List<CombineInstance>> pieces = new();
        private Mesh mesh;
        private Material[] finishes;

        internal void Part(Material finish, Vector3 at, Vector3 size, Vector3 angles = default, string shape = "Cube")
        {
            if (!pieces.TryGetValue(finish, out var group)) pieces.Add(finish, group = new());
            group.Add(new CombineInstance {
                mesh = Resources.GetBuiltinResource<Mesh>(shape + ".fbx"),
                transform = Matrix4x4.TRS(at, Quaternion.Euler(angles), size)
            });
        }

        internal void AxeCheeks(Material steel)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int side)
            {
                int k = vertices.Count;
                vertices.AddRange(new[] { a,b,c,d });
                if (side > 0) triangles.AddRange(new[] { k,k+1,k+2,k,k+2,k+3 });
                else triangles.AddRange(new[] { k,k+2,k+1,k,k+3,k+2 });
            }
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 Point(int row, int col, int face)
                {
                    float t = row / 10f * 2f - 1f;
                    float bow = 1f - t*t;
                    float outer = .61f + .25f * bow;
                    float inner = .10f + .49f * t*t;
                    float x = col == 0 ? inner : col == 1 ? Mathf.Max(inner, outer - .13f * bow) : outer;
                    return new Vector3(side*x, .72f*t, face*(col == 2 ? .014f : .089f));
                }
                for (int row = 0; row < 10; row++)
                {
                    foreach (int face in new[] { -1,1 })
                        for (int col = 0; col < 2; col++)
                            Quad(Point(row,col,face),Point(row,col+1,face),Point(row+1,col+1,face),Point(row+1,col,face),side*face);
                    foreach (int col in new[] { 0,2 })
                        Quad(Point(row,col,-1),Point(row+1,col,-1),Point(row+1,col,1),Point(row,col,1),col == 2 ? side : -side);
                }
            }
            var cheeks = new Mesh { vertices = vertices.ToArray(), triangles = triangles.ToArray() };
            cheeks.RecalculateNormals();
            if (!pieces.TryGetValue(steel, out var group)) pieces.Add(steel, group = new());
            group.Add(new CombineInstance { mesh = cheeks, transform = Matrix4x4.identity });
        }

        internal Renderer Place(Transform parent, string name, Vector3 at, Quaternion rotation)
        {
            if (mesh == null)
            {
                finishes = pieces.Keys.ToArray();
                var groups = new CombineInstance[finishes.Length];
                for (int i = 0; i < groups.Length; i++)
                {
                    var sub = new Mesh();
                    sub.CombineMeshes(pieces[finishes[i]].ToArray());
                    groups[i].mesh = sub;
                }
                mesh = new Mesh { name = name };
                mesh.CombineMeshes(groups, false, false);
                foreach (var group in groups) Object.DestroyImmediate(group.mesh);
            }
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(at, rotation);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterials = finishes;
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            return go.GetComponent<MeshRenderer>();
        }
    }

    public static void Apply(Transform root)
    {
        var floors = root.Find("Floors").Cast<Transform>().Where(f => f.name == "Floor").ToArray();
        if (floors.Length == 0) return;
        float cell = floors[0].localScale.x;
        var floorMat = Masonry("KeepFlagstone");
        var stone = Masonry("KeepAshlar");
        var dark = Material("CastleStoneDark");
        var iron = Material("KeepIron");
        var brass = Material("CityBagBrass");
        var wood = Material("KeepWood");
        var cloth = Material("OfficeRugRed");
        var amber = Material("ClampAmber");
        var wallCells = new HashSet<Vector2Int>();
        Vector2Int Cell(Vector3 p) => new(Mathf.RoundToInt(p.x / cell), Mathf.RoundToInt(p.z / cell));
        foreach (Transform wall in root.Find("Walls"))
            if (wall.name == "WallCollider") wallCells.Add(Cell(wall.localPosition));
        var gallery = new GameObject("Inner Curtain Walls");
        gallery.transform.SetParent(root, false);
        Undo.RegisterCreatedObjectUndo(gallery, UndoName);
        var walls = new Fixture[3];
        for (int i = 0; i < walls.Length; i++)
        {
            var f = walls[i] = new Fixture();
            f.Part(stone, new(0, 1.53f, 0), new(cell, 3.06f, .12f));
            f.Part(dark, new(0, .16f, .07f), new(cell, .32f, .15f));
            f.Part(dark, new(0, 3.06f, .04f), new(cell, .15f, .19f));
            f.Part(stone, new(0, 3.17f, .04f), new(cell, .12f, .25f));
            if (i == 1)
            {
                // A two-tailed standard with a brass lozenge and woven hem.
                f.Part(brass, new(0, 2.9f, .18f), new(1.12f, .07f, .07f));
                f.Part(cloth, new(0, 2.23f, .15f), new(.86f, 1.29f, .04f));
                foreach (int side in new[] { -1, 1 })
                {
                    f.Part(cloth, new(side * .24f, 1.53f, .15f), new(.38f, .22f, .04f));
                    f.Part(brass, new(side * .365f, 2.23f, .18f), new(.023f, 1.22f, .015f));
                }
                f.Part(brass, new(0, 2.28f, .18f), new(.31f,.31f,.024f), new(0,0,45));
                f.Part(cloth, new(0, 2.28f, .20f), new(.18f,.18f,.025f), new(0,0,45));
            }
            if (i == 2)
            {
                f.Part(dark, new(0, 1.94f, .14f), new(.31f,.53f,.13f));
                f.Part(brass, new(0, 1.92f, .32f), new(.075f,.08f,.46f));
                f.Part(amber, new(0, 2.22f, .5f), new(.23f,.43f,.23f));
                foreach (float x in new[] { -.13f,.13f })
                foreach (float z in new[] { .37f,.63f })
                    f.Part(dark, new(x,2.22f,z), new(.038f,.48f,.038f));
                foreach (float y in new[] { 1.98f,2.46f })
                    f.Part(brass, new(0,y,.5f), new(.34f,.065f,.34f));
            }
        }
        foreach (Transform floor in floors)
        {
            Renderer renderer = floor.GetComponent<Renderer>();
            Undo.RecordObject(renderer, UndoName);
            renderer.sharedMaterial = floorMat;
            Vector3 p = floor.localPosition + Vector3.up * floor.localScale.y * .5f;
            Vector2Int grid = Cell(p);
            foreach (var step in new[] { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left })
            {
                if (!wallCells.Contains(grid + step) || (grid == Vector2Int.zero && step == Vector2Int.down)) continue;
                Vector3 towardWall = new(step.x, 0, step.y);
                int pattern = Mathf.Abs(grid.x * 17 + grid.y * 23 + step.x * 7 + step.y * 3) % 8;
                int style = pattern == 0 ? 1 : pattern == 3 ? 2 : 0;
                walls[style].Place(gallery.transform, "Gallery Wall", p + towardWall * (cell * .5f - .065f),
                    Quaternion.LookRotation(-towardWall));
            }
        }

        var rail = new Fixture();
        var grate = new Fixture();
        foreach (int side in new[] { -1, 1 })
        {
            rail.Part(iron, new(0,.046f,side * .23f), new(cell - .38f,.055f,.065f));
            grate.Part(brass, new(0,.032f,side * 1.24f), new(cell - .4f,.025f,.065f));
        }
        for (float x = -cell * .5f + .38f; x < cell * .5f - .2f; x += .5f)
        {
            rail.Part(dark, new(x,.034f,0), new(.09f,.025f,.56f));
            foreach (int side in new[] { -1, 1 })
                grate.Part(iron, new(x,.045f,side * 1.12f), new(.09f,.028f,.09f), default, "Cylinder");
        }
        var muzzle = new Fixture();
        muzzle.Part(dark, new(.01f,0,0), new(.08f,.54f,.54f));
        muzzle.Part(brass, new(.07f,0,0), new(.37f,.055f,.37f), new(0,0,90), "Cylinder");
        muzzle.Part(dark, new(.13f,0,0), new(.21f,.011f,.21f), new(0,0,90), "Cylinder");
        var axle = new Fixture();
        axle.Part(iron, Vector3.zero, new(.43f,.25f,.43f), new(90,0,0), "Cylinder");
        foreach (int side in new[] { -1,1 })
            axle.Part(brass, new(0,0,side * .26f), new(.24f,.04f,.24f), new(90,0,0), "Cylinder");
        var axe = new Fixture();
        // Paired flared cheeks with forged edge strips and a central riveted socket.
        axe.AxeCheeks(iron);
        axe.Part(brass, Vector3.zero, new(.30f,.56f,.23f));
        axe.Part(iron, Vector3.zero, new(.18f,.14f,.18f), new(90,0,0), "Cylinder");
        var warning = new Fixture();
        foreach (int side in new[] { -1,1 })
            for (float x = -.72f; x <= .73f; x += .72f)
                warning.Part(amber, new(x,.048f,side * 1.245f), new(.36f,.025f,.085f));
        foreach (Transform trap in root.Find("Traps"))
        {
            switch (trap.name)
            {
                case "Trap Axe":
                    Transform pivot = trap.Find("Pivot");
                    Renderer blade = pivot.Find("Blade").GetComponent<Renderer>();
                    Undo.RecordObject(blade, UndoName);
                    blade.enabled = false;
                    axe.Place(pivot, "Forged Axe Head", blade.transform.localPosition, Quaternion.identity);
                    axle.Place(pivot, "Axle and Bearings", Vector3.zero, Quaternion.identity);
                    break;
                case "Trap Saw":
                    rail.Place(trap, "Guide Rails", Vector3.zero, Quaternion.identity);
                    axle.Place(trap.Find("Saw"), "Saw Hub", Vector3.zero, Quaternion.identity);
                    break;
                case "Trap Spikes":
                    grate.Place(trap, "Riveted Strike Plate", Vector3.zero, Quaternion.identity);
                    var signals = warning.Place(trap, "Spike Warning Inlays", Vector3.zero, Quaternion.identity);
                    var spikes = trap.GetComponent<TrapSpikes>();
                    Undo.RecordObject(spikes, UndoName);
                    spikes.SetWarningInlays(signals);
                    break;
                case "Trap Arrows":
                    foreach (Transform slit in trap)
                        if (slit.name == "ArrowSlit")
                            muzzle.Place(trap, "Recessed Bolt Port", slit.localPosition + Vector3.right * slit.localScale.x * .5f, Quaternion.identity);
                    break;
            }
        }
    }
}
