using System.Collections.Generic;
using UnityEngine;

// Shared look of every IMGUI screen (Status / Hint / Banner / Result titles go through Loc.T) in the game (stage HUD, result screen, world map panel,
// chapter cards). Call Begin() first in OnGUI; then use W / H instead of Screen.width / height.
// Above 1080p everything is scaled up so it keeps its size on the screen (never scaled down).
public static class NaWaBaGUI
{
    private const float ReferenceHeight = 1080f;

    private static GUISkin skin;
    private static Font skinFont;
    private static readonly Dictionary<int, GUIStyle> toneStyles = new Dictionary<int, GUIStyle>();
    private static readonly Dictionary<int, GUIStyle> buttonStyles = new Dictionary<int, GUIStyle>();
    private static readonly Dictionary<int, GUIStyle> textStyles = new Dictionary<int, GUIStyle>();
    private static readonly Dictionary<(string, int, bool, bool, int, int), int> fitCache =
        new Dictionary<(string, int, bool, bool, int, int), int>();
    private static GUIStyle sliderStyle, thumbStyle;

    public static float Scale { get; private set; } = 1f;

    // ---------- relay to game players (host in a stage with game players) ----------
    // Status / Hint / Banner drawn in the last frame, sent in the world message (GameHostTurns).
    public static bool Relaying { get; set; }
    private static readonly List<GameHudItem> relayed = new List<GameHudItem>();
    private static int relayedFrame = -10;

    private static void Relay(int kind, string text, UITone tone, float y, float height, int size)
    {
        if (!Relaying || Event.current == null || Event.current.type != EventType.Repaint) return;
        if (relayedFrame != Time.frameCount)
        {
            relayed.Clear();
            relayedFrame = Time.frameCount;
        }
        if (relayed.Count >= GameHudItem.MaxItems || string.IsNullOrEmpty(text)) return;
        if (text.Length > GameHudItem.MaxText) text = text.Substring(0, GameHudItem.MaxText);
        // Hints and banners by share of the height: the other screen may be another size.
        float at = kind == 0 || y < 0f ? y : y / Mathf.Max(1f, H);
        relayed.Add(new GameHudItem { kind = kind, text = text, tone = (int)tone, y = at, height = height, size = size });
    }

    // From Update: what the stage HUD showed in the last frame (none when nothing was drawn).
    public static GameHudItem[] TakeRelayed() =>
        relayedFrame >= Time.frameCount - 1 ? relayed.ToArray() : new GameHudItem[0];

    // A game player's PC: draws the host's HUD lines.
    public static void DrawRelayed(GameHudItem[] items)
    {
        if (items == null) return;
        foreach (GameHudItem item in items)
        {
            if (item == null || string.IsNullOrEmpty(item.text)) continue;
            switch (item.kind)
            {
                case 0: Status(item.text, Mathf.Clamp(item.y, 0f, H - 40f)); break;
                case 1: Hint(item.text, item.y < 0f ? -1f : Mathf.Clamp01(item.y) * H, Mathf.Clamp01(item.height)); break;
                case 2:
                    UITone tone = System.Enum.IsDefined(typeof(UITone), item.tone) ? (UITone)item.tone : UITone.Panel;
                    Banner(item.text, tone, Mathf.Clamp01(item.y) * H, Mathf.Clamp(item.height, 30f, 200f),
                        Mathf.Clamp(item.size, 12, 64));
                    break;
            }
        }
    }
    public static float W => Screen.width / Scale;
    public static float H => Screen.height / Scale;

    // Screen pixels (e.g. Camera.WorldToScreenPoint, mouse) -> GUI units, y measured from the top.
    public static Vector2 FromScreen(Vector2 pixels) =>
        new Vector2(pixels.x / Scale, (Screen.height - pixels.y) / Scale);

    public static void Begin()
    {
        Scale = Mathf.Max(1f, Screen.height / ReferenceHeight);
        GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
        EnsureSkin();
        GUI.skin = skin;
    }

    // ---------- building blocks ----------

    // A card / ribbon in a tone (9-sliced picture).
    public static void Panel(Rect rect, UITone tone = UITone.Panel, UIState state = UIState.Normal)
    {
        if (Event.current.type != EventType.Repaint) return;
        ToneStyle(tone, state).Draw(rect, false, false, false, false);
    }

    // A flat rectangle (bars, flashes, dimming).
    public static void Fill(Rect rect, Color color)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, NaWaBaUIArt.White);
        GUI.color = old;
    }

    // Text with a soft drop shadow so it reads over the 3D view.
    public static void Label(Rect rect, string text, int size, Color color,
        TextAnchor align = TextAnchor.MiddleCenter, bool bold = true, bool shadow = true, bool wrap = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        size = Fit(text, size, bold, wrap, rect.width, rect.height);
        GUIStyle style = TextStyle(size, align, bold, wrap);
        if (shadow)
        {
            float o = Mathf.Max(1f, size / 14f);
            style.normal.textColor = new Color(0f, 0f, 0f, NaWaBaUIArt.Shadow.a * color.a);
            GUI.Label(new Rect(rect.x + o, rect.y + o, rect.width, rect.height), text, style);
        }
        style.normal.textColor = color;
        GUI.Label(rect, text, style);
    }

    public static Vector2 Measure(string text, int size, bool bold = true) =>
        TextStyle(size, TextAnchor.MiddleCenter, bold, false).CalcSize(new GUIContent(text ?? ""));

    // The largest font size (at most "size", at least half of it) at which the text fits the box,
    // so a longer translation never runs out of its panel or button.
    public static int Fit(string text, int size, bool bold, bool wrap, float width, float height)
    {
        if (string.IsNullOrEmpty(text) || width <= 1f) return size;
        var key = (text, size, bold, wrap, Mathf.RoundToInt(width), Mathf.RoundToInt(height));
        if (fitCache.TryGetValue(key, out int cached)) return cached;
        if (fitCache.Count > 800) fitCache.Clear();
        int min = Mathf.Max(9, Mathf.CeilToInt(size * 0.5f));
        var content = new GUIContent(text);
        int s = size;
        for (; s > min; s--)
        {
            GUIStyle style = TextStyle(s, TextAnchor.MiddleCenter, bold, wrap);
            bool fits;
            if (wrap) fits = style.CalcHeight(content, width) <= height + 1f;
            else
            {
                Vector2 need = style.CalcSize(content);
                fits = need.x <= width && (height <= 1f || need.y <= height + 2f);
            }
            if (fits) break;
        }
        fitCache[key] = s;
        return s;
    }

    public static bool Button(Rect rect, string text, UITone tone = UITone.Primary, int size = 20)
    {
        int fitted = Fit(text, size, true, false, rect.width - 28f, rect.height - NaWaBaUIArt.Depth - 4f);
        GUIStyle style = ButtonStyle(tone, fitted);
        return GUI.Button(rect, text, style);
    }

    // A volume-style slider (0..1): dark track, gold fill, gold knob.
    public static float Slider(Rect rect, float value)
    {
        value = Mathf.Clamp01(value);
        var track = new Rect(rect.x, rect.y + rect.height * 0.5f - 10f, rect.width, 20f);
        Panel(track, UITone.Inset);
        if (value > 0.001f)
            Fill(new Rect(track.x + 5f, track.y + 5f, Mathf.Max(0f, (track.width - 10f) * value), track.height - 12f), NaWaBaUIArt.Gold);
        EnsureSliderStyles();
        return GUI.HorizontalSlider(rect, value, 0f, 1f, sliderStyle, thumbStyle);
    }

    // ---------- common pieces ----------

    // The stage status line at the top (HANDOFF, CHECKPOINT ...), on a dark pill.
    public static void Status(string text, float y = 18f)
    {
        if (string.IsNullOrEmpty(text)) return;
        Relay(0, text, UITone.Panel, y, 0f, 0);
        text = Loc.T(text);
        string[] lines = text.Split('\n');
        float width = 0f;
        foreach (string line in lines) width = Mathf.Max(width, Measure(line, 26).x);
        width = Mathf.Min(width, W - 100f);
        float height = 20f + lines.Length * 34f;
        var rect = new Rect((W - width) / 2f - 34f, y, width + 68f, height);
        Panel(rect);
        Label(new Rect(rect.x + 20f, rect.y + 6f, rect.width - 40f, height - 18f), text, 26, NaWaBaUIArt.Text);
    }

    // A control hint near the bottom of the screen. faint 1 = barely there (ControlHintFade); it
    // goes to game players in the relayed line's "height".
    private const float FaintHint = 0.2f;
    public static void Hint(string text, float y = -1f, float faint = 0f)
    {
        if (string.IsNullOrEmpty(text)) return;
        Relay(1, text, UITone.Panel, y, faint, 0);
        Color old = GUI.color;
        GUI.color = new Color(old.r, old.g, old.b, old.a * Mathf.Lerp(1f, FaintHint, faint));
        text = Loc.T(text);
        if (y < 0f) y = H - 128f;
        float width = Mathf.Min(W - 32f, Measure(text, 17).x + 48f);
        var rect = new Rect((W - width) / 2f, y, width, 40f);
        Panel(rect, UITone.Inset);
        Label(new Rect(rect.x + 16f, rect.y, rect.width - 32f, rect.height - 4f), text, 17, NaWaBaUIArt.Hint);
        GUI.color = old;
    }

    // A wide ribbon with big text (fail, countdown, new region ...). y = top in GUI units.
    public static void Banner(string text, UITone tone, float y, float height = 70f, int size = 32)
    {
        Relay(2, text, tone, y, height, size);
        text = Loc.T(text);
        float width = Mathf.Min(W - 32f, Mathf.Max(420f, Measure(text, size).x + 120f));
        var rect = new Rect((W - width) / 2f, y, width, height);
        Panel(rect, tone);
        Label(new Rect(rect.x + 24f, rect.y, rect.width - 48f, rect.height - NaWaBaUIArt.Depth), text, size, Color.white);
    }

    // The result screen of a region: dimmed game, a card with a gold title ribbon, one line per
    // entry and two buttons. Returns 1 = left button (MAP), 2 = right button (LOBBY), 0 = none.
    public static int Result(string title, IList<string> lines, string left = "MAP", string right = "LOBBY")
    {
        RecordResult(title, lines);
        return ResultCard(title, lines, left, right);
    }

    // A game player's PC: the host's result card, without the host's buttons (the host chooses).
    public static void ResultView(string title, IList<string> lines) => ResultCard(title, lines, null, null);

    // What the host's result card showed in the last frame, for game players (GameHostTurns).
    private static string resultTitle;
    private static string[] resultLines;
    private static int resultFrame = -10;

    private static void RecordResult(string title, IList<string> lines)
    {
        if (!Relaying || Event.current == null || Event.current.type != EventType.Repaint) return;
        resultFrame = Time.frameCount;
        if (resultTitle == title && resultLines != null && lines != null && resultLines.Length == lines.Count)
        {
            bool same = true;
            for (int i = 0; i < lines.Count && same; i++) same = resultLines[i] == lines[i];
            if (same) return;
        }
        resultTitle = title;
        resultLines = new string[lines != null ? lines.Count : 0];
        for (int i = 0; i < resultLines.Length; i++) resultLines[i] = lines[i];
    }

    public static bool TakeResult(out string title, out string[] lines)
    {
        bool showing = resultFrame >= Time.frameCount - 1;
        title = showing ? resultTitle : null;
        lines = showing ? resultLines : null;
        return showing;
    }

    private static int ResultCard(string title, IList<string> lines, string left, string right)
    {
        title = Loc.T(title);
        Fill(new Rect(0f, 0f, W, H), new Color(0.02f, 0.03f, 0.08f, 0.45f));
        int count = lines != null ? lines.Count : 0;
        float width = Mathf.Min(760f, W - 40f);
        float height = 190f + count * 32f;
        var card = new Rect((W - width) / 2f, (H - height) / 2f + 20f, width, height);
        Panel(card);

        float ribbonWidth = Mathf.Min(width - 60f, Mathf.Max(360f, Measure(title, 36).x + 120f));
        var ribbon = new Rect((W - ribbonWidth) / 2f, card.y - 34f, ribbonWidth, 76f);
        Panel(ribbon, UITone.Accent);
        Label(new Rect(ribbon.x + 24f, ribbon.y, ribbon.width - 48f, ribbon.height - NaWaBaUIArt.Depth), title, 36, Color.white);

        float y = card.y + 62f;
        for (int i = 0; i < count; i++)
        {
            bool first = i == 0;
            Label(new Rect(card.x + 34f, y, width - 68f, 30f), lines[i], 19,
                first ? NaWaBaUIArt.Gold : NaWaBaUIArt.Text, TextAnchor.MiddleLeft, first, false);
            y += 32f;
        }

        float by = card.yMax - 78f;
        if (left == null)
        {
            Label(new Rect(card.x + 34f, by, width - 68f, 54f), Loc.T("THE HOST CHOOSES WHAT COMES NEXT"), 20, NaWaBaUIArt.Hint);
            return 0;
        }
        float buttonWidth = (width - 34f * 2f - 24f) / 2f;
        int pressed = 0;
        if (Button(new Rect(card.x + 34f, by, buttonWidth, 54f), Loc.T(left), UITone.Primary, 22)) pressed = 1;
        if (Button(new Rect(card.x + 34f + buttonWidth + 24f, by, buttonWidth, 54f), Loc.T(right), UITone.Neutral, 22)) pressed = 2;
        return pressed;
    }

    // ---------- styles ----------

    private static void EnsureSkin()
    {
        NaWaBaUITheme theme = NaWaBaUITheme.Instance;
        Font font = theme != null ? theme.font : null;
        if (skin != null && skinFont == font) return;
        skinFont = font;
        toneStyles.Clear();
        buttonStyles.Clear();
        textStyles.Clear();
        fitCache.Clear();
        sliderStyle = thumbStyle = null;

        skin = Object.Instantiate(GUI.skin);
        skin.hideFlags = HideFlags.HideAndDontSave;
        if (font != null) skin.font = font;

        skin.label.normal.textColor = NaWaBaUIArt.Text;
        skin.label.richText = false;

        skin.box = new GUIStyle(ToneStyle(UITone.Panel, UIState.Normal)) { font = font };

        GUIStyle button = ButtonStyle(UITone.Primary, 18);
        skin.button = new GUIStyle(button);
    }

    private static void EnsureSliderStyles()
    {
        if (sliderStyle != null) return;
        sliderStyle = new GUIStyle { stretchWidth = true, padding = new RectOffset(0, 0, 0, 0) };
        thumbStyle = new GUIStyle { border = Border(), fixedWidth = 30f, fixedHeight = 34f };
        thumbStyle.normal.background = NaWaBaUIArt.Get(UITone.Accent, UIState.Normal);
        thumbStyle.hover.background = NaWaBaUIArt.Get(UITone.Accent, UIState.Hover);
        thumbStyle.active.background = NaWaBaUIArt.Get(UITone.Accent, UIState.Pressed);
    }

    private static RectOffset Border()
    {
        Vector4 b = NaWaBaUIArt.Border;
        return new RectOffset((int)b.x, (int)b.y, (int)b.z, (int)b.w);
    }

    private static GUIStyle ToneStyle(UITone tone, UIState state)
    {
        int key = (int)tone * 8 + (int)state;
        if (toneStyles.TryGetValue(key, out GUIStyle s)) return s;
        s = new GUIStyle { border = Border() };
        s.normal.background = NaWaBaUIArt.Get(tone, state);
        toneStyles[key] = s;
        return s;
    }

    private static GUIStyle ButtonStyle(UITone tone, int size)
    {
        int key = (int)tone * 1000 + size;
        if (buttonStyles.TryGetValue(key, out GUIStyle s)) return s;
        s = new GUIStyle
        {
            border = Border(),
            alignment = TextAnchor.MiddleCenter,
            fontSize = size,
            fontStyle = FontStyle.Bold,
            padding = new RectOffset(14, 14, 6, 6 + NaWaBaUIArt.Depth),
            font = skinFont,
            clipping = TextClipping.Clip,
        };
        s.normal.background = NaWaBaUIArt.Get(tone, UIState.Normal);
        s.hover.background = NaWaBaUIArt.Get(tone, UIState.Hover);
        s.active.background = NaWaBaUIArt.Get(tone, UIState.Pressed);
        s.focused.background = s.normal.background;
        s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = Color.white;
        buttonStyles[key] = s;
        return s;
    }

    private static GUIStyle TextStyle(int size, TextAnchor align, bool bold, bool wrap)
    {
        int key = size * 1000 + (int)align * 10 + (bold ? 1 : 0) + (wrap ? 2 : 0);
        if (textStyles.TryGetValue(key, out GUIStyle s)) return s;
        s = new GUIStyle
        {
            font = skinFont,
            fontSize = size,
            fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
            alignment = align,
            wordWrap = wrap,
            richText = false,
            clipping = TextClipping.Overflow,
        };
        textStyles[key] = s;
        return s;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        skin = null;
        skinFont = null;
        toneStyles.Clear();
        buttonStyles.Clear();
        textStyles.Clear();
        fitCache.Clear();
        sliderStyle = thumbStyle = null;
        Scale = 1f;
    }
}
