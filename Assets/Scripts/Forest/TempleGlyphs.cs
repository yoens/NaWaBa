using UnityEngine;

internal static class TempleGlyphs
{
    // Jaguar mask, coiled snake, eagle in flight, monkey mask, then four compass reliefs.
    private static readonly string[] Masks = {
        "##.....##/###...###/.#######./.##.#.##./.#.....#./.##.#.##./..##.##../...###.../....#....",
        "...####../..##..###/..#....../..#####../......##./.####..#./##..####./.##....../..#####..",
        "#.......#/.##...##./####.####/.#######./..##.##../...###.../....##.../...###.../..#...#..",
        "..#####../.#######./##.....##/#.#...#.#/##.....##/.##...##./..#####../..#...#../...###...",
        "....#..../.#.....#./...###.../..#####../#.#####.#/..#####../...###.../.#.....#./....#....",
        "....###../..###..../.###...../.##....../.##....../.###...../..####..#/...#####./.....##..",
        "........./..##...##/.#..#.#../#....#.../........./..##...##/.#..#.#../#....#.../.........",
        "......#../.....###./..#..#.#./.###.#.##/.#.#.#..#/#...#...#/........./#########/.........",
        "...#...../..###..../..####.../...###.../....#..../...###.../....#..../....#..../....#...."
    };
    private static readonly Color[] Ink = { new Color(1,.77f,.29f),new Color(.54f,.94f,.51f),new Color(.55f,.86f,1),new Color(1,.65f,.51f) };
    private static readonly Texture2D[] textures=new Texture2D[Masks.Length];
    private static readonly Material[] materials=new Material[Masks.Length];
    public static Texture2D Texture(int id)
    {
        if(textures[id]!=null) return textures[id];
        // The four guardian beasts are painted reliefs (Resources/TempleGlyphs/Beast0..3, drawn by
        // Tools/templeglyphs/beasts.py); the pixel masks stay as the fallback and for the other glyphs.
        if(id<4)
        {
            var painted=Resources.Load<Texture2D>("TempleGlyphs/Beast"+id);
            if(painted!=null) { painted.wrapMode=TextureWrapMode.Clamp; painted.filterMode=FilterMode.Trilinear; return textures[id]=painted; }
        }
        var tex=new Texture2D(13,13,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color[169]; var rows=Masks[id].Split('/');
        for(int y=0;y<13;y++) for(int x=0;x<13;x++)
        {
            bool on=x>=2 && x<11 && y>=2 && y<11 && rows[10-y][x-2]=='#';
            pixels[y*13+x]=on ? Ink[id%4] : new Color(.09f,.13f,.13f);
        }
        tex.SetPixels(pixels); tex.Apply(); return textures[id]=tex;
    }
    public static Material Material(int id)
    {
        if(materials[id]!=null) return materials[id];
        var mat=new Material(RuntimeMaterials.Template);
        mat.color=Color.white; mat.mainTexture=Texture(id);
        if(mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap",Texture(id));
        if(mat.HasProperty("_EmissionMap")) { mat.EnableKeyword("_EMISSION");mat.SetTexture("_EmissionMap",Texture(id));mat.SetColor("_EmissionColor",Color.white*.65f); }
        return materials[id]=mat;
    }
}
