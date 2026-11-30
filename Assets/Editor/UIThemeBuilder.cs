using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Menu "NaWaBa/UI 디자인·언어 적용 (모든 화면)": one look for every screen.
//   1. Saves the NaWaBaUIArt pictures (the same ones the in-game IMGUI draws) as 9-sliced sprites
//      in Assets/UI/Theme, plus an outlined TextMeshPro material.
//   2. Makes Resources/NaWaBaUITheme.asset (fonts for the in-game screens).
//   3. Restyles the uGUI of every scene in the Build Profile: buttons, input fields, panels and
//      texts get the theme's sprites, font and colours. Positions, sizes, texts and Inspector
//      references are not touched; images with a custom picture (not Unity's default) stay.
public static class UIThemeBuilder
{
    private const string ArtDir = "Assets/UI/Theme";
    private const string ThemePath = "Assets/Resources/NaWaBaUITheme.asset";
    private const string FontPath = "Assets/Fonts/NotoSansKR-Bold.ttf";
    private const string TmpFontPath = "Assets/Fonts/NotoSansKR-Bold SDF (KR).asset";
    private const string OutlineMaterialPath = ArtDir + "/NotoSansKR Outline.mat";

    private static readonly UITone[] Tones =
        { UITone.Panel, UITone.Inset, UITone.Primary, UITone.Accent, UITone.Success, UITone.Danger, UITone.Neutral };

    private static readonly Dictionary<(UITone, UIState), Sprite> sprites = new Dictionary<(UITone, UIState), Sprite>();

    [MenuItem("NaWaBa/UI 디자인·언어 적용 (모든 화면)")]
    public static void Apply()
    {
        var scenes = new List<string>();
        foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            if (s.enabled && File.Exists(s.path)) scenes.Add(s.path);

        if (!EditorUtility.DisplayDialog("NaWaBa UI 디자인·언어 적용",
                $"UI 그림·글꼴을 만들고, Build Profile의 씬 {scenes.Count}개의 uGUI(버튼·입력칸·패널·글자)를 같은 디자인으로 바꿉니다.\n\n" +
                "· 위치·크기·문구·연결(Inspector 참조)은 그대로 둡니다.\n" +
                "· 직접 넣은 그림(기본 Unity 그림이 아닌 것)이 있는 패널·배경은 건드리지 않습니다.\n" +
                "· 버튼 그림·색, 글꼴·글자색이 바뀌고, 글자는 칸을 넘지 않게 자동 크기가 켜집니다.\n" +
                "· 아는 문구(BACK, START …)에는 언어 전환용 LocalizedText가 붙습니다.\n" +
                "· 각 씬은 저장되며 되돌리려면 git을 사용하세요.",
                "적용", "취소"))
            return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        MakeSprites();
        NaWaBaUITheme theme = MakeTheme();

        string startScene = SceneManager.GetActiveScene().path;
        var report = new List<string>();
        try
        {
            for (int i = 0; i < scenes.Count; i++)
            {
                EditorUtility.DisplayProgressBar("NaWaBa UI 디자인", scenes[i], (i + 0.5f) / scenes.Count);
                Scene scene = EditorSceneManager.OpenScene(scenes[i], OpenSceneMode.Single);
                Counts c = Restyle(scene, theme);
                if (c.Total > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
                report.Add($"{Path.GetFileNameWithoutExtension(scenes[i])}: 버튼 {c.buttons} · 입력 {c.inputs} · 패널 {c.panels} · 글자 {c.texts}");
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            if (!string.IsNullOrEmpty(startScene) && File.Exists(startScene))
                EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
        }
        Debug.Log("[NaWaBa UI] 디자인 적용 완료\n" + string.Join("\n", report), theme);
    }

    // ---------- art ----------

    private static void MakeSprites()
    {
        EnsureFolder(ArtDir);
        sprites.Clear();
        var paths = new List<(UITone, UIState, string)>();
        foreach (UITone tone in Tones)
            foreach (UIState state in States(tone))
            {
                string path = $"{ArtDir}/ui_{tone.ToString().ToLowerInvariant()}_{state.ToString().ToLowerInvariant()}.png";
                Texture2D tex = NaWaBaUIArt.Make(tone, state);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                paths.Add((tone, state, path));
            }
        AssetDatabase.Refresh();

        Vector4 b = NaWaBaUIArt.Border;   // left, right, top, bottom
        foreach ((UITone tone, UIState state, string path) in paths)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = new Vector4(b.x, b.w, b.y, b.z);   // Unity order: left, bottom, right, top
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            sprites[(tone, state)] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }

    private static IEnumerable<UIState> States(UITone tone)
    {
        yield return UIState.Normal;
        if (tone == UITone.Panel || tone == UITone.Inset) yield break;
        yield return UIState.Hover;
        yield return UIState.Pressed;
        yield return UIState.Disabled;
    }

    private static NaWaBaUITheme MakeTheme()
    {
        EnsureFolder("Assets/Resources");
        NaWaBaUITheme theme = AssetDatabase.LoadAssetAtPath<NaWaBaUITheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<NaWaBaUITheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }
        if (theme.font == null) theme.font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (theme.tmpFont == null) theme.tmpFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
        if (theme.font == null) Debug.LogWarning($"[NaWaBa UI] 글꼴 없음: {FontPath} (게임 화면은 기본 글꼴로 표시)");
        if (theme.tmpFont == null) Debug.LogWarning($"[NaWaBa UI] TMP 글꼴 없음: {TmpFontPath} (메뉴 글꼴은 바꾸지 않음)");

        if (theme.tmpFont != null && theme.tmpFont.material != null)
        {
            Material outline = AssetDatabase.LoadAssetAtPath<Material>(OutlineMaterialPath);
            if (outline == null)
            {
                outline = new Material(theme.tmpFont.material);
                AssetDatabase.CreateAsset(outline, OutlineMaterialPath);
            }
            else
            {
                outline.shader = theme.tmpFont.material.shader;
                outline.CopyPropertiesFromMaterial(theme.tmpFont.material);
            }
            outline.name = "NotoSansKR Outline";
            SetFloat(outline, "_FaceDilate", 0.12f);
            SetFloat(outline, "_OutlineWidth", 0.16f);
            SetColor(outline, "_OutlineColor", new Color(0.04f, 0.06f, 0.11f, 1f));
            outline.EnableKeyword("UNDERLAY_ON");
            SetColor(outline, "_UnderlayColor", new Color(0f, 0f, 0f, 0.55f));
            SetFloat(outline, "_UnderlayOffsetX", 0.5f);
            SetFloat(outline, "_UnderlayOffsetY", -0.6f);
            SetFloat(outline, "_UnderlaySoftness", 0.25f);
            EditorUtility.SetDirty(outline);
            theme.tmpOutlineMaterial = outline;
        }
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        return theme;
    }

    private static void SetFloat(Material m, string name, float value) { if (m.HasProperty(name)) m.SetFloat(name, value); }
    private static void SetColor(Material m, string name, Color value) { if (m.HasProperty(name)) m.SetColor(name, value); }

    // ---------- scenes ----------

    private struct Counts
    {
        public int buttons, inputs, panels, texts;
        public int Total => buttons + inputs + panels + texts;
    }

    private static Counts Restyle(Scene scene, NaWaBaUITheme theme)
    {
        var c = new Counts();
        var handled = new HashSet<Graphic>();
        // Screen-space canvases only: world-space canvases and 3D TextMeshPro (signs, labels in
        // the maps) belong to the levels and keep their look.
        var roots = new List<GameObject>();
        foreach (GameObject go in scene.GetRootGameObjects())
            foreach (Canvas canvas in go.GetComponentsInChildren<Canvas>(true))
                if (canvas.renderMode != RenderMode.WorldSpace && (canvas.transform.parent == null || canvas.transform.parent.GetComponentInParent<Canvas>(true) == null))
                    roots.Add(canvas.gameObject);

        foreach (GameObject root in roots)
        {
            foreach (TMP_InputField input in root.GetComponentsInChildren<TMP_InputField>(true))
            {
                StyleInput(input, theme, handled);
                c.inputs++;
            }
            foreach (Selectable s in root.GetComponentsInChildren<Selectable>(true))
            {
                if (!(s is Button) && !(s is Toggle)) continue;
                StyleButton(s, theme, handled);
                c.buttons++;
            }
        }
        foreach (GameObject root in roots)
        {
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                if (handled.Contains(image) || !IsPanel(image)) continue;
                Undo.RecordObject(image, "NaWaBa UI");
                image.sprite = Sprite(UITone.Panel, UIState.Normal);
                image.type = Image.Type.Sliced;
                image.color = Color.white;
                image.pixelsPerUnitMultiplier = Multiplier(image.rectTransform);
                handled.Add(image);
                c.panels++;
            }
            foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (handled.Contains(text)) continue;
                StyleText(text, theme, IsTitle(text) ? NaWaBaUIArt.Gold : NaWaBaUIArt.Text, true, Fit.Body);
                handled.Add(text);
                c.texts++;
            }
        }
        return c;
    }

    private static void StyleButton(Selectable s, NaWaBaUITheme theme, HashSet<Graphic> handled)
    {
        UITone tone = ToneFor(s.name);
        if (s.targetGraphic is Image image)
        {
            Undo.RecordObject(image, "NaWaBa UI");
            image.sprite = Sprite(tone, UIState.Normal);
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = Multiplier(image.rectTransform);
            handled.Add(image);

            Undo.RecordObject(s, "NaWaBa UI");
            s.transition = Selectable.Transition.SpriteSwap;
            s.spriteState = new SpriteState
            {
                highlightedSprite = Sprite(tone, UIState.Hover),
                pressedSprite = Sprite(tone, UIState.Pressed),
                selectedSprite = Sprite(tone, UIState.Normal),
                disabledSprite = Sprite(tone, UIState.Disabled),
            };
        }
        foreach (TMP_Text label in s.GetComponentsInChildren<TMP_Text>(true))
        {
            StyleText(label, theme, Color.white, true, Fit.Button);
            handled.Add(label);
        }
    }

    private static void StyleInput(TMP_InputField input, NaWaBaUITheme theme, HashSet<Graphic> handled)
    {
        if (input.targetGraphic is Image image)
        {
            Undo.RecordObject(image, "NaWaBa UI");
            image.sprite = Sprite(UITone.Inset, UIState.Normal);
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.pixelsPerUnitMultiplier = Multiplier(image.rectTransform);
            handled.Add(image);
            Undo.RecordObject(input, "NaWaBa UI");
            input.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = input.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.92f, 0.95f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.8f, 0.8f, 0.8f, 0.8f);
            input.colors = colors;
        }
        if (input.textComponent != null)
        {
            StyleText(input.textComponent, theme, NaWaBaUIArt.Text, false, Fit.None);
            handled.Add(input.textComponent);
        }
        if (input.placeholder is TMP_Text placeholder)
        {
            StyleText(placeholder, theme, new Color(NaWaBaUIArt.SubText.r, NaWaBaUIArt.SubText.g, NaWaBaUIArt.SubText.b, 0.6f), false, Fit.Body);
            handled.Add(placeholder);
        }
        Undo.RecordObject(input, "NaWaBa UI");
        input.selectionColor = new Color(0.22f, 0.58f, 0.95f, 0.5f);
        input.caretColor = NaWaBaUIArt.Gold;
        input.customCaretColor = true;
    }

    private enum Fit { None, Button, Body }

    // Font, colour, auto-size (a longer translation shrinks instead of running out of its box)
    // and the language component for texts the string table knows.
    private static void StyleText(TMP_Text text, NaWaBaUITheme theme, Color color, bool outline, Fit fit)
    {
        Undo.RecordObject(text, "NaWaBa UI");
        if (theme.tmpFont != null)
        {
            text.font = theme.tmpFont;
            text.fontSharedMaterial = outline && theme.tmpOutlineMaterial != null ? theme.tmpOutlineMaterial : theme.tmpFont.material;
        }
        text.color = color;
        if (fit != Fit.None)
        {
            float max = text.enableAutoSizing ? Mathf.Max(text.fontSizeMax, text.fontSize) : text.fontSize;
            text.enableAutoSizing = true;
            text.fontSizeMax = max;
            text.fontSizeMin = Mathf.Max(10f, Mathf.Round(max * 0.5f));
            if (fit == Fit.Button)
            {
                // Stay on the face of the button (above its bottom lip), one line.
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.margin = new Vector4(12f, 2f, 12f, 7f);
                text.overflowMode = TextOverflowModes.Truncate;   // the Korean font asset has no "…" glyph
            }
        }
        Localize(text);
        EditorUtility.SetDirty(text);
    }

    // Scene texts that differ from the string table only by a typo.
    private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
    {
        { "CHARCTER", "CHARACTER" },
    };

    private static void Localize(TMP_Text text)
    {
        string raw = (text.text ?? "").Trim();
        if (Aliases.TryGetValue(raw, out string alias)) raw = alias;
        if (raw.Length == 0 || !Known(raw)) return;
        LocalizedText localized = text.GetComponent<LocalizedText>();
        if (localized == null) localized = Undo.AddComponent<LocalizedText>(text.gameObject);
        Undo.RecordObject(localized, "NaWaBa UI");
        var so = new SerializedObject(localized);
        so.FindProperty("key").stringValue = raw;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static bool Known(string raw)
    {
        foreach ((string en, string ko) in NaWaBaStrings.Pairs)
            if (en == raw || ko == raw) return true;
        return false;
    }

    // A plain panel: an Image with no picture or Unity's default one (or an earlier theme one),
    // not a backdrop stretched over a whole canvas, and not part of a scroll view mask.
    private static bool IsPanel(Image image)
    {
        if (image.GetComponent<Mask>() != null || image.GetComponent<Selectable>() != null) return false;
        Sprite sprite = image.sprite;
        string path = sprite != null ? AssetDatabase.GetAssetPath(sprite) : "";
        bool plain = sprite == null || path == "Resources/unity_builtin_extra" || path.StartsWith(ArtDir);
        if (!plain) return false;
        RectTransform rt = image.rectTransform;
        bool fullStretch = rt.anchorMin == Vector2.zero && rt.anchorMax == Vector2.one &&
                           rt.parent != null && rt.parent.GetComponent<Canvas>() != null;
        return !fullStretch;
    }

    private static bool IsTitle(TMP_Text text) =>
        text.name.IndexOf("title", System.StringComparison.OrdinalIgnoreCase) >= 0;

    private static UITone ToneFor(string name)
    {
        string n = name.ToLowerInvariant();
        if (n.Contains("start")) return UITone.Success;
        if (n.Contains("reclaim") || n.Contains("takeback") || n.Contains("remove")) return UITone.Danger;
        if (n.Contains("back") || n.Contains("return") || n.Contains("lobby") || n.Contains("previous") ||
            n.Contains("next") || n.Contains("reconnect") || n.Contains("retry")) return UITone.Neutral;
        if (n.Contains("copy") || n.Contains("difficulty")) return UITone.Accent;
        return UITone.Primary;
    }

    // Small buttons get thinner corners so the 9-slice borders do not overlap.
    private static float Multiplier(RectTransform rt)
    {
        Vector4 b = NaWaBaUIArt.Border;
        float need = b.z + b.w, have = Mathf.Abs(rt.rect.height) * 0.9f;
        float needW = b.x + b.y, haveW = Mathf.Abs(rt.rect.width) * 0.9f;
        float m = 1f;
        if (have > 1f) m = Mathf.Max(m, need / have);
        if (haveW > 1f) m = Mathf.Max(m, needW / haveW);
        return Mathf.Clamp(m, 1f, 4f);
    }

    private static Sprite Sprite(UITone tone, UIState state) =>
        sprites.TryGetValue((tone, state), out Sprite s) ? s : sprites[(tone, UIState.Normal)];

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
