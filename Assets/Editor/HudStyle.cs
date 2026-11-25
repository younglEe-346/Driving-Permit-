using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

/// <summary>
/// The look of all text and panels, made as assets at build time (no hand-made art):
///   * Barlow (SIL Open Font License, Assets/Fonts/Barlow) as TextMeshPro font assets, Regular /
///     SemiBold / Bold, set as TextMeshPro's default font so every label in the game uses it;
///     Liberation Sans stays as the fallback for symbols Barlow lacks (the dots in the status bar);
///   * UI sprites drawn in code: a rounded panel (9-sliced), a ring and a disc (the speed-limit
///     roundel) and an indicator arrow;
///   * road-sign faces painted in code: the blue pedestrian-crossing sign, the red STOP octagon and
///     the blue roundabout sign (Vienna Convention, as used in Morocco).
/// </summary>
public static class HudStyle
{
    const string FontSrc = "Assets/Fonts/Barlow";
    const string FontOut = "Assets/Generated/Fonts";
    const string TexOut = "Assets/Generated/Textures";
    const string MatOut = "Assets/Generated/Materials";

    // ---- colours (one palette for the whole HUD)
    public static readonly Color PanelColor = new Color(0.04f, 0.06f, 0.09f, 0.74f);
    public static readonly Color PanelSolid = new Color(0.035f, 0.045f, 0.06f, 0.97f);
    public static readonly Color TileColor = new Color(1f, 1f, 1f, 0.06f);
    public static readonly Color TextMain = Color.white;
    public static readonly Color TextDim = new Color(0.70f, 0.76f, 0.82f);
    public static readonly Color Green = new Color(0.30f, 0.90f, 0.45f);
    public static readonly Color Amber = new Color(1f, 0.78f, 0.20f);
    public static readonly Color Red = new Color(1f, 0.33f, 0.33f);
    public static readonly Color Blue = new Color(0.30f, 0.66f, 1f);

    public static TMP_FontAsset Regular { get; private set; }
    public static TMP_FontAsset SemiBold { get; private set; }
    public static TMP_FontAsset Bold { get; private set; }

    public static Sprite PanelSprite { get; private set; }
    public static Sprite DiscSprite { get; private set; }
    public static Sprite RingSprite { get; private set; }
    public static Sprite IndicatorSprite { get; private set; }

    /// <summary>Makes (or reloads) the fonts and sprites; call once before building the HUD.</summary>
    public static void Prepare()
    {
        EnsureFolder(FontOut);
        EnsureFolder(TexOut);
        EnsureFolder(MatOut);
        Regular = FontAsset("Barlow-Regular");
        SemiBold = FontAsset("Barlow-SemiBold");
        Bold = FontAsset("Barlow-Bold");

        // <b> and FontStyles.Bold use the real Bold face instead of a smeared "fake bold".
        var so = new SerializedObject(Regular);
        so.FindProperty("m_FontWeightTable.Array.data[6].regularTypeface").objectReferenceValue = SemiBold;
        so.FindProperty("m_FontWeightTable.Array.data[7].regularTypeface").objectReferenceValue = Bold;
        so.ApplyModifiedPropertiesWithoutUndo();

        var liberation = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        foreach (TMP_FontAsset f in new[] { Regular, SemiBold, Bold })
        {
            if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>();
            if (liberation != null && !f.fallbackFontAssetTable.Contains(liberation)) f.fallbackFontAssetTable.Add(liberation);
            EditorUtility.SetDirty(f);
        }
        SetDefaultFont(Regular);

        PanelSprite = Sprite(TexOut + "/ui_panel.png", 64, 20, (u, v) => RoundedRect(u, v, 0.5f, 0.5f, 0.25f));
        DiscSprite = Sprite(TexOut + "/ui_disc.png", 128, 0, (u, v) => Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) < 0.5f ? 1f : 0f);
        RingSprite = Sprite(TexOut + "/ui_ring.png", 128, 0, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
            return d < 0.5f && d > 0.385f ? 1f : 0f;
        });
        // a left-pointing arrow (head + shaft); the right one is the same sprite mirrored
        IndicatorSprite = Sprite(TexOut + "/ui_indicator.png", 128, 0, (u, v) =>
        {
            float head = u < 0.5f && Mathf.Abs(v - 0.5f) < u * 0.9f ? 1f : 0f;
            float shaft = u >= 0.45f && u < 0.96f && Mathf.Abs(v - 0.5f) < 0.17f ? 1f : 0f;
            return Mathf.Max(head, shaft);
        });
        AssetDatabase.SaveAssets();
    }

    // ------------------------------------------------------------------ fonts

    static TMP_FontAsset FontAsset(string file)
    {
        string path = $"{FontOut}/{file} SDF.asset";
        var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (asset == null)
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>($"{FontSrc}/{file}.ttf");
            if (font == null) throw new System.InvalidOperationException($"[HudStyle] missing {FontSrc}/{file}.ttf");
            asset = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
            asset.name = file + " SDF";
            AssetDatabase.CreateAsset(asset, path);
            asset.atlasTextures[0].name = file + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = file + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
        }
        // the characters the game writes are baked in (French accents too); anything else is added on the fly
        const string chars = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                             "°·×–—‘’“”…€éèêëàâäçîïôöùûüÉÈÀÇ";
        asset.TryAddCharacters(chars, out string _);
        EditorUtility.SetDirty(asset);
        return asset;
    }

    static void SetDefaultFont(TMP_FontAsset font)
    {
        TMP_Settings settings = Resources.Load<TMP_Settings>("TMP Settings");
        if (settings == null) { Debug.LogWarning("[HudStyle] no TMP Settings asset: the default font is unchanged."); return; }
        var so = new SerializedObject(settings);
        so.FindProperty("m_defaultFontAsset").objectReferenceValue = font;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);
    }

    // ------------------------------------------------------------------ UI helpers

    /// <summary>A rounded, 9-sliced panel image filling <paramref name="rt"/>.</summary>
    public static Image Panel(GameObject go, Color color)
    {
        Image img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.sprite = PanelSprite;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = 1.6f;          // corner radius about 10 px at 1080p
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>Applies one of the three Barlow weights to a label.</summary>
    public static void Font(TMP_Text t, TMP_FontAsset face)
    {
        t.font = face;
        t.fontSharedMaterial = face.material;
        t.fontStyle = FontStyles.Normal;
    }

    // ------------------------------------------------------------------ road signs

    /// <summary>Lit, alpha-clipped material for a painted sign face (a little emission, like a reflective sign at night).</summary>
    public static Material SignMaterial(string name)
    {
        string texPath = $"{TexOut}/sign_{name}.png";
        switch (name)
        {
            case "crossing": PaintSign(texPath, CrossingSign); break;
            case "stop": PaintSign(texPath, StopSign); break;
            case "roundabout": PaintSign(texPath, RoundaboutSign); break;
            default: throw new System.ArgumentException(name);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        string matPath = $"{MatOut}/Sign_{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.35f);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetTexture("_EmissionMap", tex);
        mat.SetColor("_EmissionColor", new Color(0.18f, 0.18f, 0.18f));
        mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>The grey metal back of a painted sign (same shape, no paint, no glow).</summary>
    public static Material SignBackMaterial(string name)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexOut}/sign_{name}.png");
        string matPath = $"{MatOut}/Sign_{name}_back.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", new Color(0.55f, 0.56f, 0.58f));
        mat.SetFloat("_Smoothness", 0.3f);
        mat.SetFloat("_Metallic", 0.4f);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static readonly Color SignBlue = new Color(0.0f, 0.33f, 0.66f);
    static readonly Color SignRed = new Color(0.78f, 0.07f, 0.09f);
    static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

    /// <summary>Blue square with a white border, a white triangle, a black person walking on zebra stripes.</summary>
    static Color CrossingSign(float u, float v)
    {
        if (RoundedRect(u, v, 0.5f, 0.5f, 0.08f) < 0.5f) return Clear;
        if (RoundedRect(u, v, 0.44f, 0.44f, 0.05f) < 0.5f) return Color.white;            // border
        Vector2 p = new Vector2(u, v);
        bool inTri = InTriangle(p, new Vector2(0.5f, 0.86f), new Vector2(0.135f, 0.19f), new Vector2(0.865f, 0.19f));
        if (!inTri) return SignBlue;
        // zebra stripes under the feet
        if (v > 0.215f && v < 0.265f)
        {
            float s = Mathf.Repeat((u - 0.27f) / 0.09f, 1f);
            if (u > 0.27f && u < 0.73f && s < 0.55f) return Color.black;
        }
        bool ink = Vector2.Distance(p, new Vector2(0.545f, 0.665f)) < 0.048f                 // head
                || Segment(p, new Vector2(0.53f, 0.60f), new Vector2(0.49f, 0.43f)) < 0.042f  // body
                || Segment(p, new Vector2(0.49f, 0.43f), new Vector2(0.585f, 0.29f)) < 0.033f // front leg
                || Segment(p, new Vector2(0.49f, 0.43f), new Vector2(0.43f, 0.35f)) < 0.033f
                || Segment(p, new Vector2(0.43f, 0.35f), new Vector2(0.37f, 0.29f)) < 0.033f  // back leg
                || Segment(p, new Vector2(0.525f, 0.565f), new Vector2(0.60f, 0.47f)) < 0.026f // arms
                || Segment(p, new Vector2(0.525f, 0.565f), new Vector2(0.445f, 0.50f)) < 0.026f;
        return ink ? Color.black : Color.white;
    }

    /// <summary>Red octagon with a white rim (the word STOP is real text on top of it).</summary>
    static Color StopSign(float u, float v)
    {
        float x = Mathf.Abs(u - 0.5f), y = Mathf.Abs(v - 0.5f);
        float d = Mathf.Max(Mathf.Max(x, y), (x + y) / Mathf.Sqrt(2f));   // regular, flat-topped octagon
        if (d > 0.5f) return Clear;
        if (d > 0.465f) return Color.white;
        return SignRed;
    }

    /// <summary>Blue disc with three white arrows going round anticlockwise (roundabout ahead).</summary>
    static Color RoundaboutSign(float u, float v)
    {
        Vector2 c = new Vector2(0.5f, 0.5f), p = new Vector2(u, v);
        float r = Vector2.Distance(p, c);
        if (r > 0.5f) return Clear;
        if (r > 0.475f) return Color.white;
        float a = Mathf.Atan2(v - 0.5f, u - 0.5f) * Mathf.Rad2Deg;
        const float R = 0.24f, W = 0.045f;
        for (int k = 0; k < 3; k++)
        {
            float start = 90f + k * 120f + 12f, end = start + 78f;           // arc, then the arrow head
            float da = Mathf.Repeat(a - start, 360f);
            if (da < end - start && Mathf.Abs(r - R) < W) return Color.white;
            float e = end * Mathf.Deg2Rad, tip = (end + 30f) * Mathf.Deg2Rad;
            Vector2 baseIn = c + new Vector2(Mathf.Cos(e), Mathf.Sin(e)) * (R - 0.10f);
            Vector2 baseOut = c + new Vector2(Mathf.Cos(e), Mathf.Sin(e)) * (R + 0.10f);
            Vector2 point = c + new Vector2(Mathf.Cos(tip), Mathf.Sin(tip)) * R;
            if (InTriangle(p, baseIn, baseOut, point)) return Color.white;
        }
        return SignBlue;
    }

    // ------------------------------------------------------------------ drawing

    static float RoundedRect(float u, float v, float hx, float hy, float radius)
    {
        float x = Mathf.Abs(u - 0.5f) - (hx - radius), y = Mathf.Abs(v - 0.5f) - (hy - radius);
        float outside = new Vector2(Mathf.Max(x, 0f), Mathf.Max(y, 0f)).magnitude;
        return outside <= radius ? 1f : 0f;
    }

    static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float Cross(Vector2 o, Vector2 x, Vector2 y) => (x.x - o.x) * (y.y - o.y) - (x.y - o.y) * (y.x - o.x);
        float d1 = Cross(a, b, p), d2 = Cross(b, c, p), d3 = Cross(c, a, p);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    static void PaintSign(string path, System.Func<float, float, Color> paint)
    {
        const int size = 256, ss = 3;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            Color sum = Clear;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                Color c = paint((x + (sx + 0.5f) / ss) / size, (y + (sy + 0.5f) / ss) / size);
                sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
            }
            sum /= ss * ss;
            px[y * size + x] = sum.a > 0f ? (Color32)new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a) : new Color32(0, 0, 0, 0);
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.anisoLevel = 4;
        ti.SaveAndReimport();
    }

    static Sprite Sprite(string path, int size, int border, System.Func<float, float, float> alpha)
    {
        const int ss = 4;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float a = 0f;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
                a += alpha((x + (sx + 0.5f) / ss) / size, (y + (sy + 0.5f) / ss) / size);
            px[y * size + x] = new Color32(255, 255, 255, (byte)(255f * a / (ss * ss)));
        }
        tex.SetPixels32(px);
        File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.spriteBorder = new Vector4(border, border, border, border);
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
