using System;
using System.Collections.Generic;
using UnityEngine;

// Decor without colliders (trees: the camera is not pulled in front of it) turns
// see-through while it stands between the camera and the player shown on this PC. Looks only. On the follow camera.
[DefaultExecutionOrder(200)]
public sealed class SeeThroughDecor : MonoBehaviour
{
    private const float Alpha = 0.14f, FadeSpeed = 7f, ReturnSpeed = 3f, Margin = 0.3f;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap");

    private sealed class Part { public Renderer renderer; public Material[] own, ghost; public float shown = 1f; }

    private readonly List<Part> parts = new List<Part>();
    private readonly List<Material> made = new List<Material>();
    private Material template;
    private MaterialPropertyBlock block;

    // "names": the start of the decor objects' names.
    public static void Begin(ClimbCameraController camera, string names)
    {
        if (camera == null || camera.GetComponent<SeeThroughDecor>() != null) return;
        SeeThroughDecor view = camera.gameObject.AddComponent<SeeThroughDecor>();
        view.template = Resources.Load<Material>("NaWaBaSeeThrough");
        view.block = new MaterialPropertyBlock();
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.gameObject.scene == camera.gameObject.scene && Named(r.transform, names)) view.parts.Add(new Part { renderer = r });
    }

    private static bool Named(Transform t, string names)
    {
        for (; t != null; t = t.parent)
            if (t.name.StartsWith(names, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void LateUpdate()
    {
        if (template == null) return;
        Transform runner = ShownCharacter.Current;
        Vector3 eye = transform.position;
        Vector3 way = runner != null ? runner.position + Vector3.up * 0.8f - eye : Vector3.zero;
        var ray = new Ray(eye, way);
        foreach (Part part in parts)
        {
            if (part.renderer == null) continue;
            Bounds box = part.renderer.bounds;
            box.Expand(Margin);
            bool blocks = runner != null && box.IntersectRay(ray, out float at) && at < way.magnitude;
            float to = blocks ? 0f : 1f;
            if (part.shown == to) continue;
            part.shown = Mathf.MoveTowards(part.shown, to, Time.deltaTime * (blocks ? FadeSpeed : ReturnSpeed));
            Draw(part);
        }
    }

    private void Draw(Part part)
    {
        if (part.shown >= 1f)
        {
            part.renderer.sharedMaterials = part.own;
            for (int i = 0; i < part.own.Length; i++) part.renderer.SetPropertyBlock(null, i);
            return;
        }
        if (part.ghost == null)
        {
            part.own = part.renderer.sharedMaterials;
            part.ghost = Array.ConvertAll(part.own, Ghost);
        }
        part.renderer.sharedMaterials = part.ghost;
        for (int i = 0; i < part.ghost.Length; i++)
        {
            if (part.ghost[i] == null) continue;
            Color c = part.ghost[i].GetColor(BaseColor);
            c.a = Mathf.Lerp(Alpha, 1f, part.shown);
            block.Clear();
            block.SetColor(BaseColor, c);
            part.renderer.SetPropertyBlock(block, i);
        }
    }

    private Material Ghost(Material own)
    {
        if (own == null) return null;
        var ghost = new Material(template);
        ghost.SetColor(BaseColor, own.HasProperty(BaseColor) ? own.GetColor(BaseColor) : Color.white);
        if (own.HasProperty(BaseMap))
        {
            ghost.SetTexture(BaseMap, own.GetTexture(BaseMap));
            ghost.SetTextureScale(BaseMap, own.GetTextureScale(BaseMap));
            ghost.SetTextureOffset(BaseMap, own.GetTextureOffset(BaseMap));
        }
        made.Add(ghost);
        return ghost;
    }

    private void OnDestroy()
    {
        foreach (Material m in made) Destroy(m);
    }
}
