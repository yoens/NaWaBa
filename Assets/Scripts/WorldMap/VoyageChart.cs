using UnityEngine;

internal static class VoyageChart
{
    private static Texture2D sheet;
    private static readonly Vector2[] ports = {
        new Vector2(190,420), new Vector2(419,305), new Vector2(668,475),
        new Vector2(918,316), new Vector2(1160,447), new Vector2(1400,314)
    };

    internal static readonly Color Ink = new Color(.24f,.13f,.075f);
    internal static readonly Color Paper = new Color(.96f,.85f,.65f);
    internal static readonly Color Edge = new Color(.57f,.50f,.36f);
    internal static readonly Color Red = new Color(.52f,.24f,.15f);
    internal static float Scale => Mathf.Min(Screen.width / 1152f, Screen.height / 720f);
    internal static float W => Screen.width / Scale;
    internal static float H => Screen.height / Scale;

    internal static Vector2 Port(int region)
    {
        Vector2 p = region >= 0 && region < ports.Length ? ports[region] : new Vector2(800,590);
        return new Vector2(p.x / 1600f * W, p.y / 900f * H);
    }

    internal static void Prepare()
    {
        if (sheet == null) sheet = Resources.Load<Texture2D>("VoyageChart");
    }

    internal static void DrawMovingIsland(int region, float elapsed, Material motion, RenderTexture image)
    {
        if (Event.current.type != EventType.Repaint || sheet == null) return;
        Vector2 port = Port(region);
        const float width = .15f, height = .20f;
        motion.SetVector("_ChartRect", new Vector4(port.x / W, 1f - port.y / H, width, height));
        motion.SetFloat("_Phase", elapsed * 1.75f);
        var previous = RenderTexture.active;
        Graphics.Blit(sheet, image, motion);
        RenderTexture.active = previous;
        GUI.DrawTexture(new Rect(port.x - W * width / 2, port.y - H * height / 2, W * width, H * height), image);
    }

    internal static void Frame(Rect rect)
    {
        NaWaBaGUI.Fill(rect, Edge);
        NaWaBaGUI.Fill(new Rect(rect.x+1.5f,rect.y+1.5f,rect.width-3f,rect.height-3f), Paper);
    }

    internal static bool Button(Rect rect, string text, UITone tone, int size)
    {
        bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        bool accent = tone == UITone.Success || tone == UITone.Danger;
        Color background = accent ? Red : Paper;
        if (!GUI.enabled) background = new Color(.78f,.75f,.65f);
        else if (rect.Contains(Event.current.mousePosition))
            background = Color.Lerp(background, Ink, .14f);
        NaWaBaGUI.Fill(rect, Edge);
        NaWaBaGUI.Fill(new Rect(rect.x+1,rect.y+1,rect.width-2,rect.height-2),background);
        NaWaBaGUI.Label(rect,text,size,accent && GUI.enabled ? Color.white : Ink,shadow:false);
        return clicked;
    }

    internal static void Draw(float progress)
    {
        if (Event.current.type != EventType.Repaint) return;
        Prepare();
        if (sheet == null) return;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
        if (t >= 1f)
        {
            GUI.DrawTexture(new Rect(0,0,W,H), sheet);
            return;
        }
        float height = H * Mathf.Lerp(.42f,1f,t);
        float top = Mathf.Lerp(H + 8f,0f,Mathf.Clamp01(t * 2.4f));
        float width = W * Mathf.Lerp(.09f,1f,t);
        float left = (W - width) * .5f;
        Color tint = GUI.color;
        for (int i = 0; i < 4; i++)
        {
            float shade = Mathf.Lerp(i % 2 == 0 ? .62f : .93f, 1f, t);
            GUI.color = new Color(shade,shade,shade,1f);
            const int strips = 12;
            for (int j = 0; j < strips; j++)
            {
                float u = (i + j / (float)strips) / 4f;
                float fold = (i % 2 == 0 ? j : strips-j) / (float)strips;
                float ridge = fold * H * .085f * (1f-t);
                GUI.DrawTextureWithTexCoords(new Rect(left+u*width,top+ridge,width/(4*strips)+.5f,height-ridge*.55f),
                    sheet,new Rect(u,0,1f/(4*strips),1));
            }
        }
        GUI.color = tint;
    }
}
