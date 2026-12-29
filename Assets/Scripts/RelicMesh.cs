using System;
using System.Collections.Generic;
using UnityEngine;

// Mesh kit for the island relics (RelicModel): turned metal, rings, tubes, gems, cut plates and
// bevelled blocks, collected into groups. Each group becomes one object with one submesh per
// material; a group can spin around its pivot or wave like cloth.
public sealed class RelicMesh
{
    public sealed class Group
    {
        public string name;
        public Vector3 pivot, axis;
        public float speed;      // degrees per second, 0 = still
        public bool cloth;
        public readonly List<Vector3> vertices = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly Dictionary<string, List<int>> triangles = new Dictionary<string, List<int>>();
    }

    public readonly List<Group> groups = new List<Group>();
    private Group now;
    private Matrix4x4 place = Matrix4x4.identity;

    public RelicMesh() => Begin("Body");

    public RelicMesh Begin(string name, Vector3 pivot = default, Vector3 axis = default, float speed = 0f, bool cloth = false)
    {
        now = new Group { name = name, pivot = pivot, axis = axis, speed = speed, cloth = cloth };
        groups.Add(now);
        place = Matrix4x4.identity;
        return this;
    }

    // Where the next shapes go, in the group's own space (from its pivot).
    public RelicMesh At(float x, float y, float z, float rx = 0f, float ry = 0f, float rz = 0f, float scale = 1f)
    {
        place = Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(rx, ry, rz), Vector3.one * scale);
        return this;
    }

    public RelicMesh At(Vector3 p, Quaternion r)
    {
        place = Matrix4x4.TRS(p, r, Vector3.one);
        return this;
    }

    // ---------- shapes ----------

    // A profile of (radius, height) pairs turned around Y. Every step of the profile keeps a crisp edge.
    public RelicMesh Turn(string material, int sides, params float[] profile)
    {
        int steps = profile.Length / 2 - 1;
        return Grid(material, sides, steps, (u, v) =>
        {
            float a = u * Mathf.PI * 2f / sides;
            return new Vector3(Mathf.Cos(a) * profile[v * 2], profile[v * 2 + 1], Mathf.Sin(a) * profile[v * 2]);
        }, sides > 8, false);
    }

    public RelicMesh Ball(string material, Vector3 centre, Vector3 radii, float pitch = 0f, float roll = 0f, int sides = 20)
    {
        Quaternion q = Quaternion.Euler(pitch, 0f, roll);
        int rows = Mathf.Max(6, sides / 2);
        return Grid(material, sides, rows, (u, v) =>
        {
            float a = u * Mathf.PI * 2f / sides, b = (v / (float)rows - 0.5f) * Mathf.PI;
            return centre + q * Vector3.Scale(radii, new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(b), Mathf.Sin(a) * Mathf.Cos(b)));
        }, true, true);
    }

    public RelicMesh Ball(string material, float x, float y, float z, float r, int sides = 14) =>
        Ball(material, new Vector3(x, y, z), Vector3.one * r, 0f, 0f, sides);

    // Ring around Y. height squashes or stretches its section.
    public RelicMesh Ring(string material, float radius, float thick, float y = 0f, float height = 1f, int sides = 40, int section = 8)
    {
        return Grid(material, sides, section, (u, v) =>
        {
            float a = u * Mathf.PI * 2f / sides, b = v * Mathf.PI * 2f / section;
            float r = radius + Mathf.Cos(b) * thick;
            return new Vector3(Mathf.Cos(a) * r, y + Mathf.Sin(b) * thick * height, Mathf.Sin(a) * r);
        }, true, section > 4);
    }

    // A round bar along a smooth path; the radius goes from r0 to r1.
    public RelicMesh Tube(string material, float r0, float r1, int steps, params Vector3[] path)
    {
        const int section = 10;
        var points = new Vector3[steps + 1];
        for (int i = 0; i <= steps; i++) points[i] = path.Length == 2 ? Vector3.Lerp(path[0], path[1], i / (float)steps) : Spline(path, i / (float)steps);
        var side = new Vector3[steps + 1];
        Vector3 n = Vector3.zero;
        for (int i = 0; i <= steps; i++)
        {
            Vector3 t = (points[Mathf.Min(steps, i + 1)] - points[Mathf.Max(0, i - 1)]).normalized;
            if (i == 0) n = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right);
            n = Vector3.ProjectOnPlane(n, t).normalized;
            side[i] = n;
        }
        return Grid(material, steps, section, (u, v) =>
        {
            Vector3 t = (points[Mathf.Min(steps, u + 1)] - points[Mathf.Max(0, u - 1)]).normalized;
            float b = v * Mathf.PI * 2f / section, r = Mathf.Lerp(r0, r1, u / (float)steps);
            return points[u] + (side[u] * Mathf.Cos(b) + Vector3.Cross(t, side[u]) * Mathf.Sin(b)) * r;
        }, true, true);
    }

    // A cut stone: girdle radius r, from y0 (point) over y1..y2 (girdle) to y3 (point).
    public RelicMesh Gem(string material, float r, float y0, float y1, float y2, float y3, int sides = 6) =>
        Turn(material, sides, 0f, y0, r, y1, r * 0.94f, y2, 0f, y3);

    // A block with cut edges.
    public RelicMesh Block(string material, Vector3 centre, Vector3 size, float cut = 0.02f)
    {
        Vector3 h = size * 0.5f;
        cut = Mathf.Min(cut, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
        for (int axis = 0; axis < 3; axis++)
            for (int s = -1; s <= 1; s += 2)
            {
                int b = (axis + 1) % 3, c = (axis + 2) % 3;
                Vector3 P(int sb, int sc)
                {
                    Vector3 p = Vector3.zero;
                    p[axis] = s * h[axis];
                    p[b] = sb * (h[b] - cut);
                    p[c] = sc * (h[c] - cut);
                    return centre + p;
                }
                Vector3 out1 = Vector3.zero;
                out1[axis] = s;
                Quad(material, P(-1, -1), P(1, -1), P(1, 1), P(-1, 1), out1);
                // The cut edges between this side and the next one around.
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector3 E(bool onThis, int sc)
                    {
                        Vector3 p = Vector3.zero;
                        p[axis] = s * (h[axis] - (onThis ? 0f : cut));
                        p[b] = e * (h[b] - (onThis ? cut : 0f));
                        p[c] = sc * (h[c] - cut);
                        return centre + p;
                    }
                    Vector3 out2 = out1;
                    out2[b] = e;
                    Quad(material, E(true, -1), E(false, -1), E(false, 1), E(true, 1), out2);
                }
            }
        for (int i = 0; i < 8; i++)
        {
            Vector3 s = new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1);
            Vector3 inner = h - Vector3.one * cut;
            Vector3 x = Vector3.Scale(s, new Vector3(h.x, inner.y, inner.z)), y = Vector3.Scale(s, new Vector3(inner.x, h.y, inner.z)),
                z = Vector3.Scale(s, new Vector3(inner.x, inner.y, h.z));
            Triangle(material, centre + x, centre + y, centre + z, s);
        }
        return this;
    }

    // A flat shape in XY (points around the origin, seen from the front), "deep" thick along Z. The
    // front and back rise to "dome" in the middle.
    public RelicMesh Plate(string material, float deep, float dome, params Vector2[] outline)
    {
        float area = 0f;
        Vector2 middle = Vector2.zero;
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            area += a.x * b.y - b.x * a.y;
            middle += a / outline.Length;
        }
        float turn = Mathf.Sign(area);
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            Vector2 side = new Vector2(b.y - a.y, a.x - b.x) * turn;
            Vector3 af = new Vector3(a.x, a.y, -deep * 0.5f), bf = new Vector3(b.x, b.y, -deep * 0.5f), back = Vector3.forward * deep;
            Quad(material, af, bf, bf + back, af + back, side);
            Triangle(material, new Vector3(middle.x, middle.y, -deep * 0.5f - dome), af, bf, Vector3.back);
            Triangle(material, new Vector3(middle.x, middle.y, deep * 0.5f + dome), af + back, bf + back, Vector3.forward);
        }
        return this;
    }

    public static Vector2[] Star(int points, float outer, float inner, float turn = 90f)
    {
        var p = new Vector2[points * 2];
        for (int i = 0; i < p.Length; i++)
        {
            float a = (turn + i * 180f / points) * Mathf.Deg2Rad;
            p[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? outer : inner);
        }
        return p;
    }

    // Feather or leaf standing on the origin.
    public static Vector2[] Leaf(float length, float width)
    {
        var p = new Vector2[14];
        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f, w = Mathf.Sin(Mathf.Pow(t, 0.75f) * Mathf.PI) * width * 0.5f + (i == 0 ? width * 0.12f : 0f);
            p[i] = new Vector2(w, t * length);
            p[13 - i] = new Vector2(-w, t * length + (i == 6 ? 0.0001f : 0f));
        }
        return p;
    }

    // Free sheet, drawn from both sides.
    public RelicMesh Sheet(string material, int across, int down, Func<float, float, Vector3> at)
    {
        Vector3 P(int u, int v) => at(u / (float)across, v / (float)down);
        Grid(material, across, down, P, true, true);
        return Grid(material, across, down, (u, v) => P(across - u, v), true, true);
    }

    // ---------- faces ----------

    private RelicMesh Grid(string material, int nu, int nv, Func<int, int, Vector3> at, bool smoothU, bool smoothV)
    {
        var p = new Vector3[nu + 1, nv + 1];
        for (int u = 0; u <= nu; u++) for (int v = 0; v <= nv; v++) p[u, v] = at(u, v);
        bool closedU = true, closedV = true;
        for (int v = 0; v <= nv; v++) closedU &= (p[0, v] - p[nu, v]).sqrMagnitude < 1e-8f;
        for (int u = 0; u <= nu; u++) closedV &= (p[u, 0] - p[u, nv]).sqrMagnitude < 1e-8f;
        var face = new Vector3[nu, nv];
        for (int u = 0; u < nu; u++)
            for (int v = 0; v < nv; v++)
                face[u, v] = Unit(Vector3.Cross(p[u + 1, v + 1] - p[u, v], p[u + 1, v] - p[u, v + 1]));
        Vector3 Normal(int fu, int fv, int du, int dv)
        {
            Vector3 n = Vector3.zero;
            for (int i = 0; i <= (smoothU ? 1 : 0); i++)
                for (int j = 0; j <= (smoothV ? 1 : 0); j++)
                {
                    int x = fu + (i == 0 ? 0 : du), y = fv + (j == 0 ? 0 : dv);
                    if (closedU) x = (x + nu) % nu;
                    if (closedV) y = (y + nv) % nv;
                    if (x >= 0 && x < nu && y >= 0 && y < nv) n += face[x, y];
                }
            return n.sqrMagnitude > 1e-6f ? n.normalized : face[fu, fv];
        }
        for (int u = 0; u < nu; u++)
            for (int v = 0; v < nv; v++)
            {
                int first = now.vertices.Count;
                Vertex(p[u, v], Normal(u, v, -1, -1));
                Vertex(p[u, v + 1], Normal(u, v, -1, 1));
                Vertex(p[u + 1, v + 1], Normal(u, v, 1, 1));
                Vertex(p[u + 1, v], Normal(u, v, 1, -1));
                Face(material, first, first + 1, first + 2);
                Face(material, first, first + 2, first + 3);
            }
        return this;
    }

    private void Quad(string material, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
    {
        Triangle(material, a, b, c, outward);
        Triangle(material, a, c, d, outward);
    }

    private void Triangle(string material, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, outward) < 0f) { (b, c) = (c, b); n = -n; }
        n = Unit(n);
        int first = now.vertices.Count;
        Vertex(a, n);
        Vertex(b, n);
        Vertex(c, n);
        Face(material, first, first + 1, first + 2);
    }

    // Vector3.normalized gives zero for the tiny faces of millimetre parts, and a zero normal turns
    // into a white glare under bloom.
    private static Vector3 Unit(Vector3 v)
    {
        float length = Mathf.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
        return length > 1e-14f ? v / length : Vector3.zero;
    }

    private void Vertex(Vector3 p, Vector3 n)
    {
        now.vertices.Add(place.MultiplyPoint3x4(p));
        now.normals.Add(place.MultiplyVector(n).normalized);
    }

    private void Face(string material, int a, int b, int c)
    {
        if (!now.triangles.TryGetValue(material, out List<int> list)) now.triangles[material] = list = new List<int>();
        list.Add(a);
        list.Add(b);
        list.Add(c);
    }

    // Catmull-Rom through all points.
    private static Vector3 Spline(Vector3[] p, float t)
    {
        float f = Mathf.Min(t * (p.Length - 1), p.Length - 1.0001f);
        int i = (int)f;
        f -= i;
        Vector3 a = p[Mathf.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Mathf.Min(p.Length - 1, i + 2)];
        return 0.5f * (2f * b + (c - a) * f + (2f * a - 5f * b + 4f * c - d) * (f * f) + (3f * b - a - 3f * c + d) * (f * f * f));
    }
}
