using UnityEngine;

// The stars around a space stage: one mesh of small quads facing the centre, made when the stage
// starts (nothing stored in the scene). Unlit look comes from the material (emissive).
public class SpaceStarfield : MonoBehaviour
{
    [SerializeField] private Material material;
    [SerializeField, Range(50, 4000)] private int count = 1400;
    [SerializeField, Min(50f)] private float radius = 420f;
    [SerializeField] private float minSize = 0.6f, maxSize = 2.2f;
    [SerializeField] private int seed = 5;

    public void Configure(Material starMaterial, int stars, float distance, int randomSeed)
    {
        material = starMaterial;
        count = stars;
        radius = distance;
        seed = randomSeed;
    }

    private void Start()
    {
        var random = new System.Random(seed);
        var vertices = new Vector3[count * 4];
        var normals = new Vector3[count * 4];
        var triangles = new int[count * 6];
        for (int i = 0; i < count; i++)
        {
            // An even direction on the sphere.
            float z = (float)random.NextDouble() * 2f - 1f, a = (float)random.NextDouble() * Mathf.PI * 2f;
            float rr = Mathf.Sqrt(1f - z * z);
            Vector3 dir = new Vector3(rr * Mathf.Cos(a), z, rr * Mathf.Sin(a));
            Vector3 centre = dir * radius * (0.9f + 0.2f * (float)random.NextDouble());
            float size = Mathf.Lerp(minSize, maxSize, Mathf.Pow((float)random.NextDouble(), 3f));
            Vector3 right = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized * size;
            Vector3 up = Vector3.Cross(right, dir).normalized * size;
            vertices[i * 4] = centre - right - up;
            vertices[i * 4 + 1] = centre - right + up;
            vertices[i * 4 + 2] = centre + right + up;
            vertices[i * 4 + 3] = centre + right - up;
            // Set by hand (never recalculated: both windings share the vertices, which would give
            // zero normals -> NaN light -> black quads and bloom glare).
            for (int k = 0; k < 4; k++) normals[i * 4 + k] = -dir;
            // Facing the centre (both windings: never culled away).
            triangles[i * 6] = i * 4; triangles[i * 6 + 1] = i * 4 + 1; triangles[i * 6 + 2] = i * 4 + 2;
            triangles[i * 6 + 3] = i * 4; triangles[i * 6 + 4] = i * 4 + 2; triangles[i * 6 + 5] = i * 4 + 3;
        }
        var mesh = new Mesh { name = "Stars", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = vertices;
        var both = new int[triangles.Length * 2];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            both[i] = triangles[i]; both[i + 1] = triangles[i + 1]; both[i + 2] = triangles[i + 2];
            both[triangles.Length + i] = triangles[i]; both[triangles.Length + i + 1] = triangles[i + 2];
            both[triangles.Length + i + 2] = triangles[i + 1];
        }
        mesh.triangles = both;
        mesh.normals = normals;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2.5f);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material != null ? material : RuntimeMaterials.Lit(Color.white);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // The stars stay round the camera (they are "infinitely" far).
    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam != null) transform.position = cam.transform.position;
    }
}
