using UnityEngine;

// Decorative strokes in local metres. They never take part in puzzle raycasts or landing checks.
internal static class MirrorEngraving
{
    internal static Transform Stroke(Transform parent, string name, Material material, float width, Vector3[] path)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(parent, false);
        line.useWorldSpace = false;
        line.sharedMaterial = material;
        line.widthMultiplier = width;
        line.numCornerVertices = 4;
        line.numCapVertices = 3;
        line.generateLightingData = true;
        line.positionCount = path.Length;
        line.SetPositions(path);
        return line.transform;
    }

    internal static Transform Arc(Transform parent, string name, Material material, float width, float radius,
        float start, float end)
    {
        Vector3[] points = new Vector3[49];
        for (int i = 0; i < points.Length; i++)
        {
            float angle = Mathf.Lerp(start, end, i / 48f) * Mathf.Deg2Rad;
            points[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
        }
        return Stroke(parent, name, material, width, points);
    }
}
