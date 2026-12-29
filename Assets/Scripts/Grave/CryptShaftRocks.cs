using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Rock ledges on the bare walls of the crypt's drops, so a fall has something rushing past
// (2026-12-29). Built when the scene starts from the course's numbers; looks only, no colliders.
// Both arms of a fork get the same rocks mirrored, so they never tell which way is right.
public static class CryptShaftRocks
{
    private const string CeilingName = "Cave Ceiling (built)";
    private const float Row = 0.8f;                        // height between ledges
    private const float LowTop = 4f;                       // the lower passage's walls end here

    public static void Build(CryptCourse course)
    {
        // The rock of the shaft itself: its material and its spot in the colour texture.
        Material rock = null;
        Vector2 spot = Vector2.zero;
        foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (r.name != CeilingName || r.gameObject.scene != course.gameObject.scene) continue;
            Mesh ceiling = r.GetComponent<MeshFilter>().sharedMesh;
            if (ceiling == null || !ceiling.isReadable) continue;
            var uvs = new List<Vector2>();
            ceiling.GetUVs(0, uvs);
            if (uvs.Count == 0) continue;
            rock = r.sharedMaterial;
            spot = uvs[0];
        }
        if (rock == null) return;                          // no covered shafts in this scene

        var vertices = new List<Vector3>();
        var triangles = new[] { new List<int>(), new List<int>() };
        float t = course.Tile;
        for (int k = 0; k < course.ForkCount; k++)
        {
            Vector3 fork = course.Fork(k);
            float bottom = LowTop - course.Drop + 0.3f, top = LowTop - 0.3f;
            foreach (int side in new[] { -1, 1 })
            {
                var random = new System.Random(71 + k);    // the same for both arms
                int n = 0;
                for (float y = bottom; y < top; y += Row, n++)
                {
                    // Two side walls and the wall ahead, a little higher from one to the next.
                    Ledge(new Vector3(Range(random, 1.7f, 2.3f) * t, y, -0.5f * t), Vector3.forward);
                    Ledge(new Vector3(Range(random, 1.7f, 2.3f) * t, y + Row * 0.35f, 0.5f * t), Vector3.back);
                    Ledge(new Vector3(2.5f * t, y + Row * 0.7f, Range(random, -0.25f, 0.25f) * t), Vector3.left);
                }

                void Ledge(Vector3 at, Vector3 out_)
                {
                    Vector3 along = Vector3.Cross(Vector3.up, out_);
                    float wide = Range(random, 0.7f, 1.5f), high = Range(random, 0.16f, 0.34f), deep = Range(random, 0.25f, 0.55f);
                    Rock(at, along * wide, Vector3.up * high, out_ * deep, random, triangles[n % 2]);
                }

                // An uneven eight-cornered stone, half in the wall; narrower at the front.
                void Rock(Vector3 at, Vector3 x, Vector3 y, Vector3 z, System.Random rnd, List<int> into)
                {
                    var c = new Vector3[8];
                    for (int i = 0; i < 8; i++)
                    {
                        float sx = (i & 1) == 0 ? -1f : 1f, sy = (i & 2) == 0 ? -1f : 1f, front = (i & 4) == 0 ? 0f : 1f;
                        float narrow = Mathf.Lerp(1f, Range(rnd, 0.45f, 0.8f), front);
                        Vector3 p = at + x * (sx * narrow) + y * (sy * narrow) + z * (front > 0f ? Range(rnd, 0.75f, 1f) : -0.3f);
                        c[i] = new Vector3(p.x * side, p.y, p.z) + fork;
                    }
                    Vector3 middle = Vector3.zero;
                    foreach (Vector3 p in c) middle += p / 8f;
                    Face(0, 1, 3, 2); Face(4, 5, 7, 6); Face(0, 1, 5, 4); Face(2, 3, 7, 6); Face(0, 2, 6, 4); Face(1, 3, 7, 5);

                    void Face(int a, int b, int d, int e)
                    {
                        Triangle(c[a], c[b], c[d]);
                        Triangle(c[a], c[d], c[e]);
                    }
                    void Triangle(Vector3 a, Vector3 b, Vector3 d)
                    {
                        if (Vector3.Dot(Vector3.Cross(b - a, d - a), (a + b + d) / 3f - middle) < 0f) (b, d) = (d, b);
                        into.Add(vertices.Count); vertices.Add(a);
                        into.Add(vertices.Count); vertices.Add(b);
                        into.Add(vertices.Count); vertices.Add(d);
                    }
                }
            }
        }

        var mesh = new Mesh { name = "Shaft Rocks", indexFormat = IndexFormat.UInt32, subMeshCount = 2 };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles[0], 0);
        mesh.SetTriangles(triangles[1], 1);
        var uv = new List<Vector2>(vertices.Count);
        for (int i = 0; i < vertices.Count; i++) uv.Add(spot);
        mesh.SetUVs(0, uv);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        var holder = new GameObject("Shaft Rocks");
        holder.transform.SetParent(course.transform, false);
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = holder.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { Shade(rock, 1.5f), Shade(rock, 0.62f) };
        renderer.shadowCastingMode = ShadowCastingMode.Off;   // like the shaft
    }

    private static Material Shade(Material rock, float by)
    {
        var shade = new Material(rock);
        Color c = shade.HasProperty("_BaseColor") ? shade.GetColor("_BaseColor") : Color.white;
        shade.SetColor("_BaseColor", new Color(c.r * by, c.g * by, c.b * by, c.a));
        return shade;
    }

    private static float Range(System.Random random, float from, float to) => from + (to - from) * (float)random.NextDouble();
}
