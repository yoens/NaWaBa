using System.Collections.Generic;
using UnityEngine;

// Joins the lobby ship's four stairs to the decks (2026-12-29: the fore stairs ended under a lip that
// needed a jump, the stern stairs ended short of the deck with a gap). At run time every
// "Stairs Slope" is fitted from the lower deck to the edge of the upper one, wherever they stand in
// the scene, and the wooden steps are made again so that the last tread is level with the deck.
public sealed class LobbyStairs : MonoBehaviour
{
    private const float Rail = 0.45f, BoardWidth = 0.15f, Fall = 4.5f;

    private struct Flight { public Vector3 foot, ahead, side; public float run, length, half; }
    private readonly List<Flight> flights = new List<Flight>();
    private readonly List<Mesh> made = new List<Mesh>();
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private Mesh cube;
    private ClimbActorController player;
    private Rigidbody body;
    private float groundedAt = -1f;
    private bool jumped;

    private void Start()
    {
        GameObject ship = GameObject.Find("LobbyShip (built)");
        Transform walk = ship != null ? ship.transform.Find("Walk (colliders)") : null;
        if (walk == null) { enabled = false; return; }
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube = box.GetComponent<MeshFilter>().sharedMesh;
        box.SetActive(false);
        Destroy(box);
        Physics.SyncTransforms();
        for (int n = 1; ; n++)
        {
            Transform slope = walk.Find("Stairs Slope " + n);
            if (slope == null) break;
            var collider = slope.GetComponent<BoxCollider>();
            if (collider != null) Fit(slope, collider, ship.transform.Find("Stairs " + n));
        }
    }

    private void OnDestroy()
    {
        foreach (Mesh mesh in made) Destroy(mesh);
    }

    // Height of the ship itself (no stairs) under a point.
    private bool Deck(Vector3 from, Collider stairs, out float y)
    {
        y = float.MinValue;
        int count = Physics.RaycastNonAlloc(from, Vector3.down, hits, 20f, 1 << 6, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (hits[i].collider != stairs) y = Mathf.Max(y, hits[i].point.y);
        return y > float.MinValue;
    }

    private void Fit(Transform slope, BoxCollider box, Transform old)
    {
        Vector3 ahead = Vector3.ProjectOnPlane(slope.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, ahead);
        Vector3 middle = slope.position + slope.up * (box.size.y * 0.5f);
        float tan = slope.forward.y / Mathf.Max(0.01f, Vector3.Dot(slope.forward, ahead));
        float reach = box.size.z * 0.5f * Vector3.Dot(slope.forward, ahead), half = box.size.x * 0.5f;
        Vector3 low = middle - slope.forward * (box.size.z * 0.5f);
        if (tan < 0.1f || !Deck(low - ahead * 0.8f + Vector3.up * 1.5f, box, out float floor)) return;
        Vector3 foot = low + ahead * ((floor - low.y) / tan);
        foot.y = floor;
        float far = reach * 2f + 2.5f, eye = middle.y + tan * reach + 1.5f;
        Vector3 At(float along, float across) => new Vector3(foot.x, eye, foot.z) + ahead * along + side * across;
        if (!Deck(At(far, 0f), box, out float deck) || deck - floor < 1f) return;

        // Where the upper deck begins, over the whole width.
        float edge = 0f;
        foreach (float across in new[] { -half * 0.8f, 0f, half * 0.8f })
        {
            float along = far;
            while (along > 1f && Deck(At(along - 0.05f, across), box, out float y) && Mathf.Abs(y - deck) < 0.03f) along -= 0.05f;
            edge = Mathf.Max(edge, along);
        }
        float rise = deck - floor, run = Mathf.Min(rise / tan, edge);   // a landing fills what is left

        Vector3 top = foot + ahead * run + Vector3.up * rise, way = (top - foot).normalized;
        Vector3 bottom = foot - way * 0.15f;
        slope.rotation = Quaternion.LookRotation(way, Vector3.up);
        box.size = new Vector3(box.size.x, box.size.y, Vector3.Distance(bottom, top));
        slope.position = (bottom + top) * 0.5f - slope.up * (box.size.y * 0.5f);
        if (edge - run > 0.02f)
        {
            var landing = new GameObject("Stairs Landing") { layer = slope.gameObject.layer };
            landing.transform.SetParent(slope.parent, false);
            landing.transform.SetPositionAndRotation(foot + ahead * ((run + edge) * 0.5f) + Vector3.up * (rise - 0.2f), Quaternion.LookRotation(ahead));
            landing.AddComponent<BoxCollider>().size = new Vector3(half * 2f, 0.4f, edge - run);   // flush: a lip of a centimetre catches the feet
        }
        flights.Add(new Flight { foot = foot, ahead = ahead, side = side, run = run, length = edge, half = half });
        if (old != null) Rebuild(old, foot, ahead, rise, run, edge, half);
    }

    private void Rebuild(Transform old, Vector3 foot, Vector3 ahead, float rise, float run, float edge, float half)
    {
        Material Paint(string part) => old.Find(part) is Transform t && t.TryGetComponent(out Renderer r) ? r.sharedMaterial : null;
        Material wood = Paint("Step"), dark = Paint("Step Edge"), board = Paint("Side Board");
        if (wood == null || dark == null || board == null) return;
        foreach (Renderer r in old.GetComponentsInChildren<Renderer>()) r.enabled = false;
        Transform stairs = new GameObject("Steps (fitted)").transform;
        stairs.SetParent(old, false);
        stairs.SetPositionAndRotation(foot, Quaternion.LookRotation(ahead));
        stairs.localScale = Vector3.one;

        int count = Mathf.Max(4, Mathf.CeilToInt(rise / 0.35f));
        float width = half * 2f - 0.3f;
        for (int i = 0; i < count; i++)
        {
            // The last tread is the deck's height and runs up to it.
            float z0 = run * i / count, z1 = i == count - 1 ? edge : run * (i + 1) / count, y = rise * (i + 1) / count - (i == count - 1 ? 0.005f : 0f);
            Part("Step", wood, stairs, new Vector3(0f, (y - 0.3f) * 0.5f, (z0 + z1) * 0.5f), new Vector3(width, y + 0.3f, z1 - z0));
            Part("Step Edge", dark, stairs, new Vector3(0f, y - 0.02f, z0 + 0.05f), new Vector3(width, 0.06f, 0.12f));
        }
        foreach (float s in new[] { -1f, 1f }) Board(stairs, board, s * (half - BoardWidth * 0.5f), rise, run, edge);
    }

    private void Part(string name, Material paint, Transform parent, Vector3 at, Vector3 size)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localScale = size;
        go.GetComponent<MeshFilter>().sharedMesh = cube;
        go.GetComponent<MeshRenderer>().sharedMaterial = paint;
    }

    // A side board with upright ends: along the steps, then level beside the landing.
    private void Board(Transform parent, Material paint, float x, float rise, float run, float edge)
    {
        float tan = rise / run, bend = Mathf.Min(0.5f / tan, run * 0.5f);
        var line = new List<Vector3> { new Vector3(0f, Rail, 0f), new Vector3(bend, bend * tan + Rail, 0f), new Vector3(run, rise + Rail, rise - 0.5f) };
        if (edge - run > 0.05f) line.Add(new Vector3(edge, rise + Rail, rise - 0.5f));   // x = along, y = top, z = underside
        var v = new List<Vector3>();
        var t = new List<int>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int k = v.Count;
            v.AddRange(new[] { a, b, c, d });
            t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
        }
        const float w = BoardWidth * 0.5f;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            Vector3 a = line[i], b = line[i + 1];
            Quad(new Vector3(w, a.z, a.x), new Vector3(w, a.y, a.x), new Vector3(w, b.y, b.x), new Vector3(w, b.z, b.x));
            Quad(new Vector3(-w, b.z, b.x), new Vector3(-w, b.y, b.x), new Vector3(-w, a.y, a.x), new Vector3(-w, a.z, a.x));
            Quad(new Vector3(-w, a.y, a.x), new Vector3(-w, b.y, b.x), new Vector3(w, b.y, b.x), new Vector3(w, a.y, a.x));
            Quad(new Vector3(w, a.z, a.x), new Vector3(w, b.z, b.x), new Vector3(-w, b.z, b.x), new Vector3(-w, a.z, a.x));
        }
        Vector3 s = line[0], e = line[line.Count - 1];
        Quad(new Vector3(-w, s.z, s.x), new Vector3(-w, s.y, s.x), new Vector3(w, s.y, s.x), new Vector3(w, s.z, s.x));
        Quad(new Vector3(w, e.z, e.x), new Vector3(w, e.y, e.x), new Vector3(-w, e.y, e.x), new Vector3(-w, e.z, e.x));
        var mesh = new Mesh { name = "Side Board" };
        made.Add(mesh);
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject("Side Board", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(x, 0f, 0f);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = paint;
    }

    // Walking over the top or bottom edge of a flight must not turn into a short flight through the
    // air: keep the feet down there, unless this is a jump.
    private void FixedUpdate()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<ClimbActorController>();
            if (player == null) return;
            body = player.GetComponent<Rigidbody>();
        }
        if (body == null || body.isKinematic || player.Frozen || player.Mirrored) return;
        if (player.IsGrounded) { groundedAt = Time.time; jumped = false; return; }
        Vector3 velocity = body.linearVelocity;
        if (velocity.y > 3.6f) jumped = true;   // walking up the steepest flight stays below this
        if (jumped || Time.time - groundedAt > 0.3f || !OnFlight(body.position)) return;
        body.linearVelocity = new Vector3(velocity.x, -Fall, velocity.z);
    }

    private bool OnFlight(Vector3 at)
    {
        foreach (Flight f in flights)
        {
            Vector3 from = at - f.foot;
            float along = Vector3.Dot(from, f.ahead);
            if (along > -1f && along < f.length + 1.2f && Mathf.Abs(Vector3.Dot(from, f.side)) < f.half + 0.3f && from.y > -0.2f) return true;
        }
        return false;
    }
}
