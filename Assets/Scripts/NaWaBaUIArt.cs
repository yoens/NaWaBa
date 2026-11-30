using System.Collections.Generic;
using UnityEngine;

// Colour tones of the shared UI (panels, buttons, ribbons).
public enum UITone
{
    Panel = 0,     // dark slate card (HUD, result, map panel)
    Primary = 1,   // blue: main action
    Accent = 2,    // gold: titles, highlights
    Success = 3,   // green: start / go
    Danger = 4,    // red: fail / take back
    Neutral = 5,   // grey slate: back / secondary
    Inset = 6,     // dark sunken field (input, gauges)
}

public enum UIState { Normal = 0, Hover = 1, Pressed = 2, Disabled = 3 }

// The NaWaBa UI look, drawn in code so the in-game IMGUI and the uGUI menus share it exactly:
// rounded cards with a dark outline, a soft gloss and a "depth" lip at the bottom (the Kenney UI
// style). The editor menu "NaWaBa/UI 디자인 적용" saves the same pictures as sprites for uGUI.
public static class NaWaBaUIArt
{
    public const int Size = 64;
    public const int Radius = 12;
    public const int Edge = 3;
    public const int Depth = 6;
    // 9-slice border in pixels (left, right, top, bottom).
    public static readonly Vector4 Border = new Vector4(Radius + 3, Radius + 3, Radius + 3, Radius + 3 + Depth);

    // ---------- palette ----------
    public static readonly Color Text = new Color(0.96f, 0.97f, 1f);
    public static readonly Color SubText = new Color(0.78f, 0.84f, 0.95f);
    public static readonly Color Gold = new Color(1f, 0.84f, 0.32f);
    public static readonly Color Hint = new Color(0.8f, 0.96f, 0.86f);
    public static readonly Color Bad = new Color(1f, 0.45f, 0.4f);
    public static readonly Color Good = new Color(0.55f, 0.95f, 0.55f);
    public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.6f);

    public static Color Base(UITone tone)
    {
        switch (tone)
        {
            case UITone.Primary: return new Color(0.22f, 0.58f, 0.95f);
            case UITone.Accent: return new Color(0.98f, 0.73f, 0.2f);
            case UITone.Success: return new Color(0.3f, 0.75f, 0.38f);
            case UITone.Danger: return new Color(0.88f, 0.3f, 0.3f);
            case UITone.Neutral: return new Color(0.42f, 0.47f, 0.58f);
            case UITone.Inset: return new Color(0.07f, 0.09f, 0.14f);
            default: return new Color(0.13f, 0.16f, 0.25f);
        }
    }

    private static float Alpha(UITone tone) => tone == UITone.Panel ? 0.93f : tone == UITone.Inset ? 0.9f : 1f;

    // ---------- textures (cached) ----------
    private static readonly Dictionary<int, Texture2D> cache = new Dictionary<int, Texture2D>();
    private static Texture2D white;

    public static Texture2D White
    {
        get
        {
            if (white != null) return white;
            white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            white.SetPixel(0, 0, Color.white);
            white.Apply();
            return white;
        }
    }

    public static Texture2D Get(UITone tone, UIState state = UIState.Normal)
    {
        int key = (int)tone * 8 + (int)state;
        if (cache.TryGetValue(key, out Texture2D t) && t != null) return t;
        t = Make(tone, state);
        t.hideFlags = HideFlags.HideAndDontSave;
        cache[key] = t;
        return t;
    }

    // A new texture (the caller owns it; the editor saves these as PNG).
    public static Texture2D Make(UITone tone, UIState state)
    {
        Color baseColor = Base(tone);
        if (state == UIState.Hover) baseColor = Color.Lerp(baseColor, Color.white, 0.16f);
        if (state == UIState.Pressed) baseColor = Color.Lerp(baseColor, Color.black, 0.12f);
        if (state == UIState.Disabled)
        {
            float g = baseColor.grayscale * 0.8f + 0.12f;
            baseColor = new Color(g, g, g * 1.05f);
        }
        bool flat = tone == UITone.Panel || tone == UITone.Inset;
        bool pressed = state == UIState.Pressed;
        bool inset = tone == UITone.Inset;
        float alpha = Alpha(tone) * (state == UIState.Disabled ? 0.75f : 1f);

        Color top = inset ? Color.Lerp(baseColor, Color.black, 0.25f) : Color.Lerp(baseColor, Color.white, flat ? 0.05f : 0.12f);
        Color bottom = inset ? baseColor : Color.Lerp(baseColor, Color.black, flat ? 0.1f : 0.08f);
        Color edge = Color.Lerp(baseColor, Color.black, flat ? 0.55f : 0.45f);
        Color lip = Color.Lerp(baseColor, Color.black, flat ? 0.45f : 0.38f);
        Color highlight = new Color(1f, 1f, 1f, inset ? 0.05f : flat ? 0.1f : 0.32f);

        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        var px = new Color[Size * Size];
        float faceTop = pressed ? Depth : 0f;
        float faceBottom = Size - (pressed ? 0f : Depth);
        float lipTop = Depth;
        for (int y = 0; y < Size; y++)          // y = 0 at the top of the picture
        {
            for (int x = 0; x < Size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float dFace = RoundRect(p, 0f, faceTop, Size, faceBottom, Radius);
                float dLip = pressed ? 1f : RoundRect(p, 0f, lipTop, Size, Size, Radius);
                Color c = new Color(0f, 0f, 0f, 0f);
                // Lip (the depth under the face).
                float aLip = Mathf.Clamp01(0.5f - dLip);
                if (aLip > 0f) c = Over(c, WithAlpha(Color.Lerp(lip, Color.black, 0.15f), aLip));
                float aFace = Mathf.Clamp01(0.5f - dFace);
                if (aFace > 0f)
                {
                    float inside = -dFace;
                    float t = Mathf.InverseLerp(faceTop, faceBottom, p.y);
                    Color face = Color.Lerp(top, bottom, t);
                    // Gloss: upper half a bit lighter (buttons only).
                    if (!flat && t < 0.5f) face = Color.Lerp(face, Color.white, 0.08f);
                    if (inside < Edge) face = edge;
                    else if (inside < Edge + 1.6f && p.y < faceTop + Size * 0.5f)
                        face = Over(face, highlight);
                    c = Over(c, WithAlpha(face, aFace));
                }
                c.a *= alpha;
                px[(Size - 1 - y) * Size + x] = c;      // texture rows go bottom-up
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, false);
        return tex;
    }

    // Signed distance to a rounded rectangle (negative inside).
    private static float RoundRect(Vector2 p, float x0, float y0, float x1, float y1, float r)
    {
        var c = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
        var h = new Vector2((x1 - x0) * 0.5f - r, (y1 - y0) * 0.5f - r);
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x) - h.x, Mathf.Abs(p.y - c.y) - h.y);
        Vector2 outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
        return outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

    private static Color Over(Color under, Color over)
    {
        float a = over.a + under.a * (1f - over.a);
        if (a <= 0.0001f) return new Color(0f, 0f, 0f, 0f);
        Color rgb = (over * over.a + under * under.a * (1f - over.a)) / a;
        rgb.a = a;
        return rgb;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        cache.Clear();
        white = null;
    }
}
