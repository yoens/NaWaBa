using UnityEngine;

// A name above a character (IMGUI, from OnGUI after NaWaBaGUI.Begin): lobby members, the runner,
// and this PC's own character (user request 2026-12-01: the host sees its nickname on itself too).
public static class NameTag
{
    public static void Draw(Transform target, string name, Color color, float height = 2.2f, float maxDistance = 60f)
    {
        if (target == null || string.IsNullOrEmpty(name) || NaWaBaSettings.IsOpen) return;
        Camera view = Camera.main;
        if (view == null) return;
        Vector3 screen = view.WorldToScreenPoint(target.position + Vector3.up * height);
        if (screen.z <= 0f || screen.z > maxDistance) return;
        Vector2 at = NaWaBaGUI.FromScreen(screen);
        NaWaBaGUI.Label(new Rect(at.x - 110f, at.y - 16f, 220f, 32f), name, 18, color);
    }
}
