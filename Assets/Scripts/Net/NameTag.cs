using UnityEngine;

// A name above a character (IMGUI, from OnGUI after NaWaBaGUI.Begin): lobby members, the runner,
// and this PC's own character (user request 2026-12-01: the host sees its nickname on itself too).
public static class NameTag
{
    // The debris flight: the name sits where the pilot aims (and turns with the craft while docking),
    // so it is not drawn on the pilot's own screen. Everyone watching still sees it.
    public static bool HiddenForPilot =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Stage_Debris";

    public static void Draw(Transform target, string name, Color color, float height = 2.2f, float maxDistance = 60f)
    {
        if (target == null || string.IsNullOrEmpty(name) || NaWaBaSettings.IsOpen) return;
        Camera view = Camera.main;
        if (view == null) return;
        Vector3 screen = view.WorldToScreenPoint(target.position + Vector3.up * height);
        if (screen.z <= 0f || screen.z > maxDistance) return;
        Vector2 at = NaWaBaGUI.FromScreen(screen);
        if (GameSession.IsGamePlayer && GameStageClient.Instance != null)
        {
            if (at.y < 56f) return;
            // Keep the memorization row clear during the crypt run.
            if (GameStageClient.Instance.gameObject.scene.name == "Stage_Crypt")
                at.y = Mathf.Max(at.y, 168f);
        }
        NaWaBaGUI.Label(new Rect(at.x - 110f, at.y - 16f, 220f, 32f), name, 18, color);
    }
}
