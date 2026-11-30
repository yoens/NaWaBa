using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Keeps every screen text (uGUI TextMeshPro) inside its box in both languages: when a scene loads,
// texts get TextMeshPro auto-size (largest = the size set in the scene, smallest = half of it),
// and button labels stay on one line inside the button face (away from its rounded corners and
// bottom lip). Texts in the 3D world (signs) and input fields are left alone. Nothing is saved;
// the scenes keep their own settings.
public static class UITextFit
{
    private static readonly Vector4 ButtonMargin = new Vector4(14f, 3f, 14f, 8f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Apply(SceneManager.GetActiveScene());
    }

    private static void OnLoaded(Scene scene, LoadSceneMode mode) => Apply(scene);

    public static void Apply(Scene scene)
    {
        if (!scene.IsValid()) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                Fit(text);
    }

    public static void Fit(TextMeshProUGUI text)
    {
        if (text == null) return;
        Canvas canvas = text.canvas != null ? text.canvas : text.GetComponentInParent<Canvas>(true);
        if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.WorldSpace) return;
        if (text.GetComponentInParent<TMP_InputField>(true) != null) return;   // scrolls instead

        if (!text.enableAutoSizing)
        {
            float size = text.fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMax = size;
            text.fontSizeMin = Mathf.Max(10f, Mathf.Round(size * 0.5f));
        }

        Selectable owner = text.GetComponentInParent<Selectable>(true);
        if (owner is Button || owner is Toggle)
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Truncate;   // the Korean font asset has no "…" glyph
            Vector4 m = text.margin;
            text.margin = new Vector4(Mathf.Max(m.x, ButtonMargin.x), Mathf.Max(m.y, ButtonMargin.y),
                Mathf.Max(m.z, ButtonMargin.z), Mathf.Max(m.w, ButtonMargin.w));
        }
    }
}
