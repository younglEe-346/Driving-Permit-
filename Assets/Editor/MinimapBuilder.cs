using System.IO;
using DrivingPermit.Rules;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Builds the minimap (top-right of the HUD), the exam route line and the satnav panel.
/// Called by TownBuilder.Build; everything it makes lives under the HUD and "Navigation (generated)".
/// </summary>
public static class MinimapBuilder
{
    const string Folder = "Assets/Generated/Textures";
    const string ArrowPath = Folder + "/ui_arrow.png";
    const string CirclePath = Folder + "/ui_circle.png";
    const string LineMatPath = "Assets/Generated/Materials/RouteLine.mat";
    public const string RootName = "Navigation (generated)";
    const float MapPx = 300f;
    const float LookAhead = 0.35f;

    /// <summary>
    /// The suggested exam route (README "How to play"), in the right-hand lane: Avenue north,
    /// straight over two junctions, roundabout first exit, Rue East, right into East Street,
    /// STOP, right onto the Boulevard, straight at the lights, left into the car park.
    /// </summary>
    static (float x, float z, Maneuver m, string text)[] Route() => new[]
    {
        (2f, -130f, Maneuver.None, ""),
        (2f, -104f, Maneuver.Straight, "Straight on over South Road"),
        (2f, -64f, Maneuver.Caution, "Zebra crossing: give way to pedestrians"),
        (2f, -6f, Maneuver.Straight, "Straight on at the traffic lights"),
        (2f, 90f, Maneuver.Roundabout, "Roundabout: 1st exit (right indicator)"),
        (3.6f, 96.5f, Maneuver.None, ""),
        (9f, 99.3f, Maneuver.None, ""),
        (12.7f, 104.1f, Maneuver.None, ""),
        (14.5f, 108f, Maneuver.None, ""),
        (22f, 108f, Maneuver.None, ""),
        (151f, 108f, Maneuver.Right, "Turn right into East Street (indicate)"),
        (158f, 101f, Maneuver.None, ""),
        (158f, 7f, Maneuver.Stop, "STOP at the line, then turn right"),
        (153f, 2f, Maneuver.None, ""),
        (6f, 2f, Maneuver.Straight, "Straight on at the traffic lights"),
        (-73f, 2f, Maneuver.Left, "Turn left into the car park (indicate)"),
        (-80f, -5f, Maneuver.None, ""),
        (-80f, -20f, Maneuver.Park, "Drive past the coned bay, then reverse in"),
    };

    public static void Build(RectTransform hud, CarState car, GraphicsQuality graphics, int minimapLayer, int hiddenFromMap)
    {
        MakeSprites();
        Sprite arrow = AssetDatabase.LoadAssetAtPath<Sprite>(ArrowPath);
        Sprite circle = AssetDatabase.LoadAssetAtPath<Sprite>(CirclePath);

        GameObject old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        var root = new GameObject(RootName);

        // Route line: only the minimap camera renders this layer.
        var lineGo = new GameObject("Route line (minimap only)");
        lineGo.transform.SetParent(root.transform, false);
        lineGo.layer = minimapLayer;
        var line = lineGo.AddComponent<LineRenderer>();
        line.sharedMaterial = LineMaterial();
        line.widthMultiplier = 3.5f;
        line.numCornerVertices = 3;
        line.numCapVertices = 3;
        line.alignment = LineAlignment.View;                         // faces the top-down map camera
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = 0;

        var nav = root.AddComponent<RouteNavigator>();
        var so = new SerializedObject(nav);
        so.FindProperty("car").objectReferenceValue = car;
        so.FindProperty("line").objectReferenceValue = line;
        var steps = Route();
        SerializedProperty arr = so.FindProperty("route");
        arr.arraySize = steps.Length;
        for (int i = 0; i < steps.Length; i++)
        {
            SerializedProperty e = arr.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("position").vector3Value = new Vector3(steps[i].x, 0f, steps[i].z);
            e.FindPropertyRelative("maneuver").enumValueIndex = (int)steps[i].m;
            e.FindPropertyRelative("text").stringValue = steps[i].text;
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // Minimap camera: everything except the layers in hiddenFromMap (trigger zones, UI, wheel colliders).
        var camGo = new GameObject("Minimap camera");
        camGo.transform.SetParent(root.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.nearClipPlane = 1f;
        cam.farClipPlane = 200f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.2f, 0.16f);
        cam.cullingMask = ~hiddenFromMap;
        cam.useOcclusionCulling = false;
        cam.depth = -10f;
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderShadows = false;
        camData.renderPostProcessing = false;
        camData.requiresDepthTexture = false;
        camData.requiresColorTexture = false;

        // Driving camera and fault-map camera never see the route line.
        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c != cam) c.cullingMask &= ~(1 << minimapLayer);

        // ---- UI: round map, car marker, satnav panel (top-right).
        RectTransform frame = Panel(hud, "Minimap", new Vector2(-30f, -25f), new Vector2(MapPx + 10f, MapPx + 10f));
        var frameImg = frame.gameObject.AddComponent<Image>();
        frameImg.sprite = circle;
        frameImg.color = HudStyle.PanelColor;
        frameImg.raycastTarget = false;

        var maskGo = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
        var maskRt = (RectTransform)maskGo.transform;
        maskRt.SetParent(frame, false);
        Centre(maskRt, Vector2.zero, new Vector2(MapPx, MapPx));
        maskGo.GetComponent<Image>().sprite = circle;
        maskGo.GetComponent<Image>().raycastTarget = false;
        maskGo.GetComponent<Mask>().showMaskGraphic = false;

        var mapGo = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
        var mapRt = (RectTransform)mapGo.transform;
        mapRt.SetParent(maskRt, false);
        Centre(mapRt, Vector2.zero, new Vector2(MapPx, MapPx));
        var raw = mapGo.GetComponent<RawImage>();
        raw.raycastTarget = false;

        var markerGo = new GameObject("Car marker", typeof(RectTransform), typeof(Image));
        var markerRt = (RectTransform)markerGo.transform;
        markerRt.SetParent(frame, false);
        Centre(markerRt, new Vector2(0f, -MapPx * 0.5f * LookAhead), new Vector2(22f, 26f));
        var marker = markerGo.GetComponent<Image>();
        marker.sprite = arrow;
        marker.color = Color.white;
        marker.raycastTarget = false;

        var map = root.AddComponent<Minimap>();
        var mso = new SerializedObject(map);
        mso.FindProperty("mapCamera").objectReferenceValue = cam;
        mso.FindProperty("car").objectReferenceValue = car;
        mso.FindProperty("image").objectReferenceValue = raw;
        mso.FindProperty("graphics").objectReferenceValue = graphics;
        mso.FindProperty("lookAhead").floatValue = LookAhead;
        mso.ApplyModifiedPropertiesWithoutUndo();

        RectTransform panel = Panel(hud, "Satnav", new Vector2(-30f, -25f - MapPx - 22f), new Vector2(MapPx + 10f, 104f));
        HudStyle.Panel(panel.gameObject, HudStyle.PanelColor);           // same dark rounded card as the rest of the HUD

        var iconGo = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
        var iconRt = (RectTransform)iconGo.transform;
        iconRt.SetParent(panel, false);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 0.5f);
        iconRt.pivot = new Vector2(0.5f, 0.5f);
        iconRt.anchoredPosition = new Vector2(46f, 0f);
        iconRt.sizeDelta = new Vector2(56f, 64f);
        var icon = iconGo.GetComponent<Image>();
        icon.sprite = arrow;
        icon.raycastTarget = false;

        TextMeshProUGUI symbol = Text(panel, "Symbol", new Vector2(0f, 0.5f), new Vector2(46f, 0f), new Vector2(84f, 64f), 30f, TextAlignmentOptions.Center, FontStyles.Bold);
        symbol.textWrappingMode = TextWrappingModes.NoWrap;
        symbol.enableAutoSizing = true;                   // "STOP" shrinks to fit, "P" stays big
        symbol.fontSizeMin = 14f;
        symbol.fontSizeMax = 34f;
        TextMeshProUGUI distance = Text(panel, "Distance", new Vector2(0f, 1f), new Vector2(98f, -8f), new Vector2(200f, 40f), 32f, TextAlignmentOptions.TopLeft, FontStyles.Bold);
        ((RectTransform)distance.transform).pivot = new Vector2(0f, 1f);
        TextMeshProUGUI instruction = Text(panel, "Instruction", new Vector2(0f, 1f), new Vector2(98f, -46f), new Vector2(MapPx - 98f, 54f), 19f, TextAlignmentOptions.TopLeft, FontStyles.Normal);
        ((RectTransform)instruction.transform).pivot = new Vector2(0f, 1f);
        instruction.textWrappingMode = TextWrappingModes.Normal;

        // Behind everything else in the HUD, so the end-of-exam report covers the map.
        panel.SetAsFirstSibling();
        frame.SetAsFirstSibling();

        var display = panel.gameObject.AddComponent<RouteInstructionDisplay>();
        var dso = new SerializedObject(display);
        dso.FindProperty("navigator").objectReferenceValue = nav;
        dso.FindProperty("distanceLabel").objectReferenceValue = distance;
        dso.FindProperty("instructionLabel").objectReferenceValue = instruction;
        dso.FindProperty("arrow").objectReferenceValue = icon;
        dso.FindProperty("symbol").objectReferenceValue = symbol;
        dso.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ helpers

    static RectTransform Panel(RectTransform parent, string name, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    static void Centre(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static TextMeshProUGUI Text(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize,
                                TextAlignmentOptions align, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var t = go.AddComponent<TextMeshProUGUI>();
        HudStyle.Font(t, style == FontStyles.Bold ? HudStyle.Bold : HudStyle.Regular);
        t.fontSize = fontSize;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.text = "";
        return t;
    }

    static Material LineMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(LineMatPath);
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (m == null) { m = new Material(unlit); AssetDatabase.CreateAsset(m, LineMatPath); }
        m.shader = unlit;
        m.SetColor("_BaseColor", new Color(0.15f, 0.7f, 1f, 1f));
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Two tiny anti-aliased sprites drawn in code: an up arrow and a filled circle.</summary>
    static void MakeSprites()
    {
        WriteSprite(ArrowPath, 64, (u, v) =>
        {
            // Arrow head (triangle, top half) + shaft (bottom half).
            float head = v > 0.45f ? (Mathf.Abs(u - 0.5f) < (1f - v) * 0.9f ? 1f : 0f) : 0f;
            float shaft = v <= 0.47f && v > 0.04f && Mathf.Abs(u - 0.5f) < 0.17f ? 1f : 0f;
            return Mathf.Max(head, shaft);
        });
        WriteSprite(CirclePath, 128, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
            return d < 0.5f ? 1f : 0f;
        });
    }

    static void WriteSprite(string path, int size, System.Func<float, float, float> alpha)
    {
        const int ss = 4;   // supersampling for smooth edges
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
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();
    }
}
