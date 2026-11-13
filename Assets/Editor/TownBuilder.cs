using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the whole test town into Assets/Scenes/Town.unity and wires every Inspector
/// reference (car, rules, examiner, HUD, report, debug tools). Safe to run again: it deletes
/// what it generated before and rebuilds it. Menu: Driving Permit > Rebuild Town and Wire Scene.
/// Batch: Unity -batchmode -executeMethod TownBuilder.BuildBatch
/// </summary>
public static class TownBuilder
{
    const string ScenePath = "Assets/Scenes/Town.unity";
    const string MatFolder = "Assets/Generated/Materials";
    const string ActionsPath = "Assets/Input/CarControls.inputactions";
    const string HornPath = "Assets/Audio/horn.wav";
    const string TownRootName = "Town (generated)";
    const string ExamRootName = "Exam (generated)";
    const string SessionRootName = "Session (generated)";
    const string HudRootName = "HUD (generated)";
    const string CarExtrasName = "Car Extras (generated)";

    const float RoadWidth = 8f;
    const float LaneOffset = 2f;
    const float LineY = 0.025f;

    static readonly Vector3 CarStart = new Vector3(2f, 0.7f, -130f);

    static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    static int zonesLayer;
    static int wheelsLayer;
    static Transform town;
    static System.Random rng;

    // ------------------------------------------------------------------ entry points

    [MenuItem("Driving Permit/Rebuild Town and Wire Scene")]
    public static void BuildFromMenu()
    {
        if (!EditorUtility.DisplayDialog("Rebuild town",
                "This rebuilds everything named '(generated)' in Town.unity and re-wires the car. Continue?",
                "Rebuild", "Cancel")) return;
        Build();
    }

    public static void BuildBatch()
    {
        try
        {
            Build();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    static void Build()
    {
        AssetDatabase.Refresh();
        rng = new System.Random(14);

        zonesLayer = EnsureLayer("Zones");
        wheelsLayer = EnsureLayer("CarWheels");
        IgnoreLayerCollision(wheelsLayer, zonesLayer);
        CreateMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        DestroyRoot(TownRootName);
        DestroyRoot(ExamRootName);
        DestroyRoot(SessionRootName);
        DestroyRoot("ground");

        town = new GameObject(TownRootName).transform;

        BuildGround();
        BuildRoads();
        BuildRoundabout();
        BuildSpeedZones();
        TrafficLight[] lights = BuildTrafficLights();
        BuildStopSigns();
        BuildZebraCrossing();
        BuildTurnZones();
        ParkingBay bay = BuildParkingLot();
        BuildBuildings();

        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
        Require(actions, ActionsPath);

        CarRig car = SetupCar(actions);
        SetupCamera(car);
        ExamRig exam = SetupExam(car, bay, actions, out SessionInput session);
        SetupHud(car, exam, session);

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Could not save " + ScenePath);

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log($"[TownBuilder] Town built and wired: {lights.Length} traffic lights, layers Zones={zonesLayer} CarWheels={wheelsLayer}.");
    }

    // ------------------------------------------------------------------ project settings

    static int EnsureLayer(string layerName)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 8; i < 32; i++)
            if (layers.GetArrayElementAtIndex(i).stringValue == layerName) return i;
        for (int i = 8; i < 32; i++)
        {
            SerializedProperty e = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(e.stringValue)) continue;
            e.stringValue = layerName;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            return i;
        }
        throw new Exception("No free user layer for " + layerName);
    }

    /// <summary>Wheel raycasts must never hit the invisible trigger zones.</summary>
    static void IgnoreLayerCollision(int a, int b)
    {
        Physics.IgnoreLayerCollision(a, b, true);
        var dm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset")[0]);
        SerializedProperty matrix = dm.FindProperty("m_LayerCollisionMatrix");
        if (matrix != null && matrix.isArray && matrix.arraySize >= 32)
        {
            SerializedProperty ea = matrix.GetArrayElementAtIndex(a);
            SerializedProperty eb = matrix.GetArrayElementAtIndex(b);
            ea.longValue = ea.longValue & ~(1L << b) & 0xFFFFFFFFL;
            eb.longValue = eb.longValue & ~(1L << a) & 0xFFFFFFFFL;
            dm.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ------------------------------------------------------------------ materials

    static void CreateMaterials()
    {
        EnsureFolder("Assets/Generated");
        EnsureFolder(MatFolder);
        Mat("Grass", new Color(0.33f, 0.55f, 0.26f));
        Mat("Asphalt", new Color(0.17f, 0.17f, 0.19f), 0.1f);
        Mat("Line", new Color(0.95f, 0.95f, 0.92f));
        Mat("Sidewalk", new Color(0.62f, 0.62f, 0.6f));
        Mat("Kerb", new Color(0.8f, 0.8f, 0.78f));
        Mat("Pole", new Color(0.45f, 0.47f, 0.5f), 0.5f);
        Mat("Black", new Color(0.05f, 0.05f, 0.05f));
        Mat("SignRed", new Color(0.8f, 0.05f, 0.05f), 0.4f);
        Mat("SignWhite", new Color(0.97f, 0.97f, 0.97f), 0.4f);
        Mat("LampOff", new Color(0.12f, 0.12f, 0.12f), 0.6f);
        Mat("RedOn", new Color(1f, 0.1f, 0.1f), 0.6f, new Color(4f, 0.2f, 0.2f));
        Mat("AmberOn", new Color(1f, 0.6f, 0.05f), 0.6f, new Color(4f, 2.2f, 0.1f));
        Mat("GreenOn", new Color(0.1f, 1f, 0.3f), 0.6f, new Color(0.2f, 4f, 0.8f));
        Mat("Indicator", new Color(1f, 0.55f, 0f), 0.6f, new Color(5f, 2.5f, 0f));
        Mat("Headlamp", new Color(1f, 1f, 0.9f), 0.6f, new Color(4f, 4f, 3.5f));
        Mat("TailLamp", new Color(0.6f, 0.02f, 0.02f), 0.6f);
        Mat("Glass", new Color(0.15f, 0.2f, 0.28f), 0.8f);
        Mat("Cone", new Color(1f, 0.45f, 0.05f), 0.3f);
        Mat("Pedestrian", new Color(0.2f, 0.35f, 0.85f));
        Mat("Building0", new Color(0.78f, 0.72f, 0.62f));
        Mat("Building1", new Color(0.62f, 0.66f, 0.72f));
        Mat("Building2", new Color(0.72f, 0.55f, 0.48f));
        Mat("Building3", new Color(0.85f, 0.83f, 0.78f));
        Mat("ParkedCar0", new Color(0.2f, 0.3f, 0.6f), 0.7f);
        Mat("ParkedCar1", new Color(0.6f, 0.6f, 0.62f), 0.7f);
        AssetDatabase.SaveAssets();
    }

    static void Mat(string matName, Color color, float smoothness = 0.2f, Color? emission = null)
    {
        string path = $"{MatFolder}/{matName}.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = shader;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
        }
        EditorUtility.SetDirty(m);
        Mats[matName] = m;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    // ------------------------------------------------------------------ town: ground, roads

    static void BuildGround()
    {
        Prim(PrimitiveType.Cube, "Ground", town, new Vector3(0f, -0.5f, 25f), new Vector3(600f, 1f, 500f), "Grass", keepCollider: true);
    }

    static void BuildRoads()
    {
        Transform roads = Group("Roads");

        // Asphalt (overlapping at junctions, same material: no visible seam).
        Asphalt(roads, "Avenue", new Vector2(0f, -160f), new Vector2(0f, 92f));
        Asphalt(roads, "Boulevard", new Vector2(-200f, 0f), new Vector2(200f, 0f));
        Asphalt(roads, "Rue East", new Vector2(18f, 110f), new Vector2(164f, 110f));
        Asphalt(roads, "Rue West", new Vector2(-164f, 110f), new Vector2(-18f, 110f));
        Asphalt(roads, "East Street", new Vector2(160f, -4f), new Vector2(160f, 114f));
        Asphalt(roads, "West Street", new Vector2(-160f, -4f), new Vector2(-160f, 114f));

        // Centre lines and pavements, only between junction boxes.
        var segments = new[]
        {
            (new Vector2(0f, -160f), new Vector2(0f, -4f)), (new Vector2(0f, 4f), new Vector2(0f, 92f)),
            (new Vector2(-200f, 0f), new Vector2(-164f, 0f)), (new Vector2(-156f, 0f), new Vector2(-4f, 0f)),
            (new Vector2(4f, 0f), new Vector2(156f, 0f)), (new Vector2(164f, 0f), new Vector2(200f, 0f)),
            (new Vector2(18f, 110f), new Vector2(156f, 110f)), (new Vector2(-156f, 110f), new Vector2(-18f, 110f)),
            (new Vector2(160f, 4f), new Vector2(160f, 106f)), (new Vector2(-160f, 4f), new Vector2(-160f, 106f)),
        };
        foreach (var (a, b) in segments)
        {
            Strip(roads, "Centre line", a, b, 0f, 0.15f, LineY, "Line");
            Strip(roads, "Pavement", a, b, RoadWidth * 0.5f + 1.2f, 2f, 0.015f, "Sidewalk");
            Strip(roads, "Pavement", a, b, -(RoadWidth * 0.5f + 1.2f), 2f, 0.015f, "Sidewalk");
        }
    }

    static void Asphalt(Transform parent, string roadName, Vector2 a, Vector2 b)
    {
        Strip(parent, roadName, a, b, 0f, RoadWidth, 0.01f, "Asphalt");
    }

    /// <summary>A flat strip along an axis-aligned segment, offset sideways (no collider).</summary>
    static void Strip(Transform parent, string stripName, Vector2 a, Vector2 b, float sideOffset, float width, float y, string mat)
    {
        bool alongX = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.y - a.y);
        float length = alongX ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.y - a.y);
        Vector2 mid = (a + b) * 0.5f;
        Vector3 pos = alongX ? new Vector3(mid.x, y, mid.y + sideOffset) : new Vector3(mid.x + sideOffset, y, mid.y);
        Vector3 scale = alongX ? new Vector3(length, 0.02f, width) : new Vector3(width, 0.02f, length);
        Prim(PrimitiveType.Cube, stripName, parent, pos, scale, mat);
    }

    static void BuildRoundabout()
    {
        Transform r = Group("Roundabout");
        var c = new Vector3(0f, 0f, 110f);
        Prim(PrimitiveType.Cylinder, "Ring", r, c + new Vector3(0f, 0.012f, 0f), new Vector3(36f, 0.01f, 36f), "Asphalt");
        Prim(PrimitiveType.Cylinder, "Ring edge", r, c + new Vector3(0f, 0.016f, 0f), new Vector3(21f, 0.01f, 21f), "Line");
        GameObject island = Prim(PrimitiveType.Cylinder, "Central island", r, c + new Vector3(0f, 0.5f, 0f), new Vector3(20f, 0.5f, 20f), "Grass");
        island.AddComponent<MeshCollider>().sharedMesh = island.GetComponent<MeshFilter>().sharedMesh;
        Prim(PrimitiveType.Cube, "Monument", r, c + new Vector3(0f, 3f, 0f), new Vector3(2f, 5f, 2f), "Building3", keepCollider: true);
        Sign(r, "Roundabout sign", new Vector3(5.5f, 0f, 84f), Vector3.forward, "SignWhite", "ROUNDABOUT", Color.blue);
    }

    // ------------------------------------------------------------------ speed zones and signs

    static void BuildSpeedZones()
    {
        Transform z = Group("Speed zones");
        Zone(z, 50, new Vector2(0f, -82f), new Vector2(10f, 156f));     // Avenue south
        Zone(z, 50, new Vector2(0f, 47f), new Vector2(10f, 86f));       // Avenue north
        Zone(z, 60, new Vector2(-182f, 0f), new Vector2(36f, 10f));     // Boulevard
        Zone(z, 60, new Vector2(-80f, 0f), new Vector2(152f, 10f));
        Zone(z, 60, new Vector2(80f, 0f), new Vector2(152f, 10f));
        Zone(z, 60, new Vector2(182f, 0f), new Vector2(36f, 10f));
        Zone(z, 30, new Vector2(87f, 110f), new Vector2(138f, 10f));    // Rue East
        Zone(z, 30, new Vector2(-87f, 110f), new Vector2(138f, 10f));   // Rue West
        Zone(z, 50, new Vector2(160f, 55f), new Vector2(10f, 102f));    // East Street
        Zone(z, 50, new Vector2(-160f, 55f), new Vector2(10f, 102f));   // West Street
        Zone(z, 30, new Vector2(-80f, -25f), new Vector2(40f, 34f));    // Parking lot

        Transform s = Group("Speed signs");
        var signs = new (int limit, Vector2 pos, Vector3 dir)[]
        {
            (50, new Vector2(5.5f, -155f), Vector3.forward), (50, new Vector2(-5.5f, -8f), Vector3.back),
            (50, new Vector2(5.5f, 8f), Vector3.forward), (50, new Vector2(-5.5f, 86f), Vector3.back),
            (60, new Vector2(-196f, -5.5f), Vector3.right), (60, new Vector2(-168f, 5.5f), Vector3.left),
            (60, new Vector2(-152f, -5.5f), Vector3.right), (60, new Vector2(-8f, 5.5f), Vector3.left),
            (60, new Vector2(8f, -5.5f), Vector3.right), (60, new Vector2(152f, 5.5f), Vector3.left),
            (60, new Vector2(168f, -5.5f), Vector3.right), (60, new Vector2(196f, 5.5f), Vector3.left),
            (30, new Vector2(22f, 104.5f), Vector3.right), (30, new Vector2(152f, 115.5f), Vector3.left),
            (30, new Vector2(-152f, 104.5f), Vector3.right), (30, new Vector2(-22f, 115.5f), Vector3.left),
            (50, new Vector2(154.5f, 102f), Vector3.back), (50, new Vector2(165.5f, 8f), Vector3.forward),
            (50, new Vector2(-165.5f, 102f), Vector3.back), (50, new Vector2(-154.5f, 8f), Vector3.forward),
            (30, new Vector2(-85.5f, -9f), Vector3.back),
        };
        foreach (var (limit, pos, dir) in signs)
            Sign(s, $"Speed limit {limit}", new Vector3(pos.x, 0f, pos.y), dir, "SignWhite", limit.ToString(), Color.black, ring: true);
    }

    static void Zone(Transform parent, int limit, Vector2 center, Vector2 size)
    {
        var zone = Trigger<SpeedZone>($"Zone {limit} km/h", parent, new Vector3(center.x, 1.5f, center.y), new Vector3(size.x, 3f, size.y), Quaternion.identity);
        SetF(zone, "limitKmh", limit);
    }

    /// <summary>A round sign on a pole, readable by traffic moving along <paramref name="travelDir"/>.</summary>
    static void Sign(Transform parent, string signName, Vector3 pos, Vector3 travelDir, string plateMat, string text, Color textColor, bool ring = false)
    {
        var root = new GameObject(signName).transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(pos, Quaternion.LookRotation(travelDir));
        Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 1.2f, 0f), new Vector3(0.08f, 1.2f, 0.08f), "Pole", keepCollider: true);
        Quaternion face = Quaternion.Euler(90f, 0f, 0f);
        Prim(PrimitiveType.Cylinder, "Back", root, new Vector3(0f, 2.6f, -0.01f), new Vector3(0.87f, 0.01f, 0.87f), "Pole", rot: face);
        if (ring)
        {
            Prim(PrimitiveType.Cylinder, "Ring", root, new Vector3(0f, 2.6f, -0.05f), new Vector3(0.85f, 0.02f, 0.85f), "SignRed", rot: face);
            Prim(PrimitiveType.Cylinder, "Plate", root, new Vector3(0f, 2.6f, -0.08f), new Vector3(0.66f, 0.02f, 0.66f), plateMat, rot: face);
        }
        else
        {
            Prim(PrimitiveType.Cylinder, "Plate", root, new Vector3(0f, 2.6f, -0.06f), new Vector3(0.85f, 0.02f, 0.85f), plateMat, rot: face);
        }
        WorldText(root, text, new Vector3(0f, 2.6f, -0.11f), new Vector2(0.55f, 0.4f), textColor);
    }

    static void WorldText(Transform parent, string text, Vector3 localPos, Vector2 size, Color color)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.rectTransform.localPosition = localPos;
        tmp.rectTransform.localRotation = Quaternion.identity;
        tmp.rectTransform.sizeDelta = size;
        tmp.text = text;
        tmp.color = color;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.1f;
        tmp.fontSizeMax = 8f;
    }

    // ------------------------------------------------------------------ traffic lights

    static TrafficLight[] BuildTrafficLights()
    {
        Transform t = Group("Traffic lights (crossroad 0,0)");
        // North-south phase (offset 0) and east-west phase (offset 13): never green together.
        var specs = new (string name, Vector2 pole, Vector2 lineCenter, Vector3 dir, float offset)[]
        {
            ("Northbound", new Vector2(5.5f, -6f), new Vector2(LaneOffset, -5f), Vector3.forward, 0f),
            ("Southbound", new Vector2(-5.5f, 6f), new Vector2(-LaneOffset, 5f), Vector3.back, 0f),
            ("Eastbound", new Vector2(-6f, -5.5f), new Vector2(-5f, -LaneOffset), Vector3.right, 13f),
            ("Westbound", new Vector2(6f, 5.5f), new Vector2(5f, LaneOffset), Vector3.left, 13f),
        };
        var lights = new List<TrafficLight>();
        foreach (var s in specs)
        {
            TrafficLight light = TrafficLightPost(t, s.name, new Vector3(s.pole.x, 0f, s.pole.y), s.dir, s.offset);
            lights.Add(light);

            var linePos = new Vector3(s.lineCenter.x, 0f, s.lineCenter.y);
            StopBar(t, linePos, s.dir);
            var line = Trigger<TrafficLightLine>($"Light line {s.name}", t, linePos + s.dir * 0.25f + Vector3.up * 1.5f,
                                                 new Vector3(4f, 3f, 0.5f), Quaternion.LookRotation(s.dir));
            Set(line, "trafficLight", light);
        }
        return lights.ToArray();
    }

    static TrafficLight TrafficLightPost(Transform parent, string postName, Vector3 pos, Vector3 travelDir, float offset)
    {
        var root = new GameObject($"Traffic light {postName}").transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(pos, Quaternion.LookRotation(travelDir));
        Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 1.6f, 0f), new Vector3(0.14f, 1.6f, 0.14f), "Pole", keepCollider: true);
        Prim(PrimitiveType.Cube, "Housing", root, new Vector3(0f, 3.75f, 0f), new Vector3(0.5f, 1.4f, 0.35f), "Black");
        GameObject red = Prim(PrimitiveType.Sphere, "Red", root, new Vector3(0f, 4.2f, -0.18f), Vector3.one * 0.32f, "LampOff");
        GameObject amber = Prim(PrimitiveType.Sphere, "Amber", root, new Vector3(0f, 3.75f, -0.18f), Vector3.one * 0.32f, "LampOff");
        GameObject green = Prim(PrimitiveType.Sphere, "Green", root, new Vector3(0f, 3.3f, -0.18f), Vector3.one * 0.32f, "LampOff");

        var light = root.gameObject.AddComponent<TrafficLight>();
        SetF(light, "greenSeconds", 10f);
        SetF(light, "amberSeconds", 3f);
        SetF(light, "redSeconds", 13f);
        SetF(light, "startOffsetSeconds", offset);

        var view = root.gameObject.AddComponent<TrafficLightView>();
        Set(view, "trafficLight", light);
        Set(view, "redLamp", red.GetComponent<Renderer>());
        Set(view, "amberLamp", amber.GetComponent<Renderer>());
        Set(view, "greenLamp", green.GetComponent<Renderer>());
        Set(view, "redOn", Mats["RedOn"]);
        Set(view, "amberOn", Mats["AmberOn"]);
        Set(view, "greenOn", Mats["GreenOn"]);
        Set(view, "lampOff", Mats["LampOff"]);
        return light;
    }

    /// <summary>White bar across one lane at <paramref name="linePos"/>.</summary>
    static void StopBar(Transform parent, Vector3 linePos, Vector3 travelDir)
    {
        Prim(PrimitiveType.Cube, "Stop bar", parent, new Vector3(linePos.x, LineY, linePos.z), new Vector3(4f, 0.02f, 0.45f), "Line",
             rot: Quaternion.LookRotation(travelDir));
    }

    // ------------------------------------------------------------------ stop signs

    static void BuildStopSigns()
    {
        Transform s = Group("Stop signs");
        StopSign(s, "East Street", new Vector3(160f - LaneOffset, 0f, 5f), Vector3.back, new Vector3(154.5f, 0f, 6.5f));
        StopSign(s, "West Street", new Vector3(-160f - LaneOffset, 0f, 5f), Vector3.back, new Vector3(-165.5f, 0f, 6.5f));
    }

    static void StopSign(Transform parent, string where, Vector3 linePos, Vector3 travelDir, Vector3 signPos)
    {
        Transform g = new GameObject($"Stop {where}").transform;
        g.SetParent(parent, false);
        StopBar(g, linePos, travelDir);
        Sign(g, "STOP sign", signPos, travelDir, "SignRed", "STOP", Color.white);

        var line = Trigger<StopLine>("Stop line", g, linePos + travelDir * 0.25f + Vector3.up * 1.5f,
                                     new Vector3(4f, 3f, 0.5f), Quaternion.LookRotation(travelDir));
        var approach = Trigger<StopApproach>("Stop approach (stop here)", g, linePos - travelDir * 6f + Vector3.up * 1.5f,
                                             new Vector3(4f, 3f, 12f), Quaternion.LookRotation(travelDir));
        Set(approach, "line", line);
    }

    // ------------------------------------------------------------------ zebra crossing + pedestrian

    static void BuildZebraCrossing()
    {
        Transform z = Group("Zebra crossing");
        const float zc = -60f;
        for (int i = 0; i < 8; i++)
            Prim(PrimitiveType.Cube, "Stripe", z, new Vector3(-3.5f + i, LineY, zc), new Vector3(0.5f, 0.02f, 3f), "Line");

        var crossing = Trigger<ZebraCrossing>("Zebra crossing zone", z, new Vector3(0f, 1.5f, zc), new Vector3(8f, 3f, 3f), Quaternion.identity);

        var sideA = new GameObject("Pavement west").transform;
        sideA.SetParent(z, false);
        sideA.position = new Vector3(-6.5f, 0.9f, zc);
        var sideB = new GameObject("Pavement east").transform;
        sideB.SetParent(z, false);
        sideB.position = new Vector3(6.5f, 0.9f, zc);

        GameObject walker = Prim(PrimitiveType.Capsule, "Pedestrian", z, sideA.position, new Vector3(0.55f, 0.9f, 0.55f), "Pedestrian", keepCollider: true);
        var body = walker.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        var ped = walker.AddComponent<Pedestrian>();
        Set(ped, "crossing", crossing);
        Set(ped, "sideA", sideA);
        Set(ped, "sideB", sideB);

        Sign(z, "Crossing sign", new Vector3(5.5f, 0f, zc - 12f), Vector3.forward, "SignWhite", "ZEBRA", new Color(0.1f, 0.3f, 0.9f));
        Sign(z, "Crossing sign", new Vector3(-5.5f, 0f, zc + 12f), Vector3.back, "SignWhite", "ZEBRA", new Color(0.1f, 0.3f, 0.9f));
    }

    // ------------------------------------------------------------------ indicator zones

    static void BuildTurnZones()
    {
        Transform t = Group("Turn zones (indicator rule)");
        TurnZoneBox(t, "Crossroad", new Vector2(0f, 0f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "T-junction East", new Vector2(160f, 0f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "T-junction West", new Vector2(-160f, 0f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Corner North-East", new Vector2(160f, 110f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Corner North-West", new Vector2(-160f, 110f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Parking entrance", new Vector2(-80f, -2f), 18f, ZoneKind.Junction);
        TurnZoneBox(t, "Roundabout", new Vector2(0f, 110f), 48f, ZoneKind.Roundabout);
    }

    static void TurnZoneBox(Transform parent, string zoneName, Vector2 c, float size, ZoneKind kind)
    {
        var zone = Trigger<TurnZone>($"Turn zone {zoneName}", parent, new Vector3(c.x, 1.5f, c.y), new Vector3(size, 3f, size), Quaternion.identity);
        SetEnum(zone, "kind", (int)kind);
    }

    // ------------------------------------------------------------------ parking lot

    static ParkingBay BuildParkingLot()
    {
        Transform p = Group("Parking lot (reverse parking test)");
        Prim(PrimitiveType.Cube, "Lot", p, new Vector3(-80f, 0.011f, -25f), new Vector3(40f, 0.02f, 34f), "Asphalt");
        Prim(PrimitiveType.Cube, "Driveway", p, new Vector3(-80f, 0.011f, -6f), new Vector3(8f, 0.02f, 6f), "Asphalt");

        const float bayZ = -39.25f;
        for (int k = -6; k <= 5; k++)
            Prim(PrimitiveType.Cube, "Bay line", p, new Vector3(-78.5f + 3f * k, LineY, bayZ), new Vector3(0.12f, 0.02f, 5.5f), "Line");
        Prim(PrimitiveType.Cube, "Bay back line", p, new Vector3(-80f, LineY, -41.95f), new Vector3(36f, 0.02f, 0.12f), "Line");

        // The test bay, framed by cones just outside its corners.
        var bayGo = new GameObject("Test bay");
        bayGo.transform.SetParent(p, false);
        bayGo.transform.SetPositionAndRotation(new Vector3(-80f, 0f, bayZ), Quaternion.identity); // forward = +Z = out to the aisle
        bayGo.layer = zonesLayer;
        var area = bayGo.AddComponent<BoxCollider>();
        area.isTrigger = true;
        area.center = new Vector3(0f, 1.5f, 0f);
        area.size = new Vector3(3.6f, 3f, 6.4f);
        var bay = bayGo.AddComponent<ParkingBay>();
        SetV2(bay, "baySize", new Vector2(3f, 5.5f));
        Prim(PrimitiveType.Cube, "Bay highlight", bayGo.transform, new Vector3(0f, 0.018f, 0f), new Vector3(2.9f, 0.01f, 5.4f), "Sidewalk");

        foreach (float dx in new[] { -1.85f, 1.85f })
        foreach (float dz in new[] { -3.1f, 3.1f })
        {
            GameObject cone = Prim(PrimitiveType.Cylinder, "Cone", p, new Vector3(-80f + dx, 0.38f, bayZ + dz), new Vector3(0.32f, 0.38f, 0.32f), "Cone");
            cone.AddComponent<MeshCollider>().convex = true; // replaces the primitive's capsule
            var rb = cone.AddComponent<Rigidbody>();
            rb.mass = 3f;
            cone.AddComponent<Cone>();
        }

        // Parked cars two bays away on each side.
        foreach (float x in new[] { -86f, -74f, -92f })
            Prim(PrimitiveType.Cube, "Parked car", p, new Vector3(x, 0.75f, bayZ - 0.2f), new Vector3(1.9f, 1.4f, 4.3f),
                 "ParkedCar" + rng.Next(0, 2), keepCollider: true);

        return bay;
    }

    // ------------------------------------------------------------------ buildings

    static void BuildBuildings()
    {
        Transform b = Group("Buildings");
        Block(b, 8f, 8f, 152f, 102f);
        Block(b, -152f, 8f, -8f, 102f);
        Block(b, 8f, -150f, 195f, -8f);
        Block(b, -195f, -150f, -8f, -8f);
        Block(b, -195f, 118f, 195f, 190f);
        Block(b, 168f, 8f, 195f, 102f);
        Block(b, -195f, 8f, -168f, 102f);
    }

    static void Block(Transform parent, float x0, float z0, float x1, float z1)
    {
        for (float x = x0; x + 12f <= x1; x += 26f)
        for (float z = z0; z + 12f <= z1; z += 26f)
        {
            float w = Mathf.Min(12f + (float)rng.NextDouble() * 9f, x1 - x);
            float d = Mathf.Min(12f + (float)rng.NextDouble() * 9f, z1 - z);
            float h = 6f + (float)rng.NextDouble() * 20f;
            var rect = new Rect(x, z, w, d);
            if (Excluded(rect)) continue;
            Prim(PrimitiveType.Cube, "Building", parent, new Vector3(x + w * 0.5f, h * 0.5f, z + d * 0.5f), new Vector3(w, h, d),
                 "Building" + rng.Next(0, 4), keepCollider: true);
        }
    }

    static bool Excluded(Rect r)
    {
        var roundabout = new Vector2(0f, 110f);
        Vector2 nearest = new Vector2(Mathf.Clamp(roundabout.x, r.xMin, r.xMax), Mathf.Clamp(roundabout.y, r.yMin, r.yMax));
        if (Vector2.Distance(nearest, roundabout) < 28f) return true;
        if (r.Overlaps(new Rect(-106f, -48f, 52f, 44f))) return true;   // parking lot
        return false;
    }

    // ------------------------------------------------------------------ the car

    sealed class CarRig
    {
        public GameObject Root;
        public Rigidbody Body;
        public CarInput Input;
        public CarState State;
        public TurnSignals Signals;
        public Headlights Lights;
        public RoadSensor Sensor;
        public CarCollisionReporter Collisions;
    }

    static CarRig SetupCar(InputActionAsset actions)
    {
        GameObject car = GameObject.Find("Car");
        Require(car, "GameObject 'Car'");
        Transform ct = car.transform;
        var rig = new CarRig { Root = car, Body = car.GetComponent<Rigidbody>() };
        Require(rig.Body, "Car Rigidbody");

        rig.Body.mass = 1200f;
        rig.Body.interpolation = RigidbodyInterpolation.Interpolate;   // was off in the scene
        rig.Body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        ct.SetPositionAndRotation(CarStart, Quaternion.identity);

        // The root cube hung 2 cm above the road (scraping risk) and hid inside the body: hide it.
        if (car.TryGetComponent(out MeshRenderer rootRenderer)) rootRenderer.enabled = false;
        if (car.TryGetComponent(out BoxCollider rootBox)) rootBox.enabled = false;

        string[] wcNames = { "WC_FL", "WC_FR", "WC_RL", "WC_RR" };
        string[] meshNames = { "wheelFL", "wheelFR", "wheelRL", "wheelRR" };
        var wheels = new WheelCollider[4];
        var meshes = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            Transform w = ct.Find(wcNames[i]);
            Require(w, "Car/" + wcNames[i]);
            wheels[i] = w.GetComponent<WheelCollider>();
            Require(wheels[i], wcNames[i] + " WheelCollider");
            w.gameObject.layer = wheelsLayer;
            wheels[i].excludeLayers = 1 << zonesLayer;
            meshes[i] = ct.Find(meshNames[i]);
            Require(meshes[i], "Car/" + meshNames[i]);
        }

        rig.Input = GetOrAdd<CarInput>(car);
        Set(rig.Input, "actions", actions);

        var controller = GetOrAdd<CarController>(car);
        Set(controller, "input", rig.Input);
        Set(controller, "wheelFL", wheels[0]);
        Set(controller, "wheelFR", wheels[1]);
        Set(controller, "wheelRL", wheels[2]);
        Set(controller, "wheelRR", wheels[3]);
        SetF(controller, "motorTorque", 800f);
        SetF(controller, "reverseTorque", 500f);
        SetF(controller, "brakeTorque", 1500f);
        SetF(controller, "idleBrakeTorque", 150f);
        SetF(controller, "handbrakeTorque", 3000f);

        var visuals = GetOrAdd<WheelVisuals>(car);
        var so = new SerializedObject(visuals);
        SerializedProperty arr = Prop(so, "wheels");
        arr.arraySize = 4;
        for (int i = 0; i < 4; i++)
        {
            SerializedProperty e = arr.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("collider").objectReferenceValue = wheels[i];
            e.FindPropertyRelative("mesh").objectReferenceValue = meshes[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        rig.Signals = GetOrAdd<TurnSignals>(car);
        Set(rig.Signals, "input", rig.Input);

        rig.State = GetOrAdd<CarState>(car);
        Set(rig.State, "body", rig.Body);
        Set(rig.State, "turnSignals", rig.Signals);

        rig.Sensor = GetOrAdd<RoadSensor>(car);
        rig.Collisions = GetOrAdd<CarCollisionReporter>(car);

        // Visual extras: cabin, lamps, headlights.
        Transform old = ct.Find(CarExtrasName);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform extras = new GameObject(CarExtrasName).transform;
        extras.SetParent(ct, false);
        Prim(PrimitiveType.Cube, "Cabin", extras, new Vector3(0f, 0.93f, -0.25f), new Vector3(1.6f, 0.56f, 2.1f), "Glass");

        GameObject fl = Prim(PrimitiveType.Cube, "Indicator FL", extras, new Vector3(-0.8f, 0.45f, 2.0f), new Vector3(0.22f, 0.14f, 0.06f), "Indicator");
        GameObject rl = Prim(PrimitiveType.Cube, "Indicator RL", extras, new Vector3(-0.8f, 0.45f, -2.0f), new Vector3(0.22f, 0.14f, 0.06f), "Indicator");
        GameObject fr = Prim(PrimitiveType.Cube, "Indicator FR", extras, new Vector3(0.8f, 0.45f, 2.0f), new Vector3(0.22f, 0.14f, 0.06f), "Indicator");
        GameObject rr = Prim(PrimitiveType.Cube, "Indicator RR", extras, new Vector3(0.8f, 0.45f, -2.0f), new Vector3(0.22f, 0.14f, 0.06f), "Indicator");
        Prim(PrimitiveType.Cube, "Tail lamp L", extras, new Vector3(-0.55f, 0.45f, -2.0f), new Vector3(0.3f, 0.12f, 0.05f), "TailLamp");
        Prim(PrimitiveType.Cube, "Tail lamp R", extras, new Vector3(0.55f, 0.45f, -2.0f), new Vector3(0.3f, 0.12f, 0.05f), "TailLamp");

        var blinker = GetOrAdd<IndicatorBlinker>(car);
        Set(blinker, "signals", rig.Signals);
        SetArray(blinker, "leftLamps", new Object[] { fl, rl });
        SetArray(blinker, "rightLamps", new Object[] { fr, rr });

        var lamps = new List<Object>();
        var lenses = new List<Object>();
        foreach (float x in new[] { -0.55f, 0.55f })
        {
            lenses.Add(Prim(PrimitiveType.Cube, "Headlamp lens", extras, new Vector3(x, 0.45f, 2.01f), new Vector3(0.32f, 0.14f, 0.04f), "Headlamp"));
            var lightGo = new GameObject("Headlight");
            lightGo.transform.SetParent(extras, false);
            lightGo.transform.localPosition = new Vector3(x, 0.5f, 2.1f);
            lightGo.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = 45f;
            l.spotAngle = 70f;
            l.intensity = 8f;
            l.color = new Color(1f, 0.97f, 0.88f);
            l.shadows = LightShadows.None;
            lamps.Add(l);
        }
        rig.Lights = GetOrAdd<Headlights>(car);
        Set(rig.Lights, "input", rig.Input);
        SetArray(rig.Lights, "lamps", lamps.ToArray());
        SetArray(rig.Lights, "lensObjects", lenses.ToArray());

        var source = GetOrAdd<AudioSource>(car);
        source.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(HornPath);
        Require(source.clip, HornPath);
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0.6f;
        var horn = GetOrAdd<Horn>(car);
        Set(horn, "input", rig.Input);

        return rig;
    }

    static void SetupCamera(CarRig car)
    {
        GameObject camGo = GameObject.Find("Main Camera");
        Require(camGo, "GameObject 'Main Camera'");
        camGo.transform.SetPositionAndRotation(CarStart + new Vector3(0f, 3.5f, -7f), Quaternion.Euler(15f, 0f, 0f));
        var follow = GetOrAdd<CameraFollow>(camGo);
        Set(follow, "target", car.Root.transform);
        var cam = camGo.GetComponent<Camera>();
        cam.farClipPlane = 600f;
    }

    // ------------------------------------------------------------------ exam + session

    sealed class ExamRig
    {
        public ExamRunner Runner;
        public SpeedLimitChecker SpeedLimits;
        public ParkingChecker Parking;
        public ReportFileWriter Writer;
        public Camera MapCamera;
    }

    static ExamRig SetupExam(CarRig car, ParkingBay bay, InputActionAsset actions, out SessionInput session)
    {
        var examGo = new GameObject(ExamRootName);
        var rig = new ExamRig { Runner = examGo.AddComponent<ExamRunner>() };
        Set(rig.Runner, "car", car.State);
        SetI(rig.Runner, "minorFaultsToFail", 5);

        rig.SpeedLimits = examGo.AddComponent<SpeedLimitChecker>();
        Set(rig.SpeedLimits, "runner", rig.Runner);
        Set(rig.SpeedLimits, "sensor", car.Sensor);

        var stop = examGo.AddComponent<StopSignChecker>();
        Set(stop, "runner", rig.Runner);
        Set(stop, "sensor", car.Sensor);

        var red = examGo.AddComponent<RedLightChecker>();
        Set(red, "runner", rig.Runner);
        Set(red, "sensor", car.Sensor);
        Set(red, "car", car.State);

        var ind = examGo.AddComponent<IndicatorChecker>();
        Set(ind, "runner", rig.Runner);
        Set(ind, "sensor", car.Sensor);

        var col = examGo.AddComponent<CollisionChecker>();
        Set(col, "runner", rig.Runner);
        Set(col, "collisions", car.Collisions);

        var ped = examGo.AddComponent<PedestrianChecker>();
        Set(ped, "runner", rig.Runner);
        Set(ped, "sensor", car.Sensor);

        rig.Parking = examGo.AddComponent<ParkingChecker>();
        Set(rig.Parking, "runner", rig.Runner);
        Set(rig.Parking, "sensor", car.Sensor);
        Set(rig.Parking, "car", car.State);
        Set(rig.Parking, "input", car.Input);
        Set(rig.Parking, "collisions", car.Collisions);

        rig.Writer = examGo.AddComponent<ReportFileWriter>();
        Set(rig.Writer, "runner", rig.Runner);

        // Top-down camera for the fault map (renders only while the report is shown).
        var mapGo = new GameObject("Fault map camera");
        mapGo.transform.SetParent(examGo.transform, false);
        mapGo.transform.SetPositionAndRotation(new Vector3(0f, 300f, 20f), Quaternion.Euler(90f, 0f, 0f));
        rig.MapCamera = mapGo.AddComponent<Camera>();
        rig.MapCamera.orthographic = true;
        rig.MapCamera.orthographicSize = 205f;
        rig.MapCamera.nearClipPlane = 1f;
        rig.MapCamera.farClipPlane = 400f;
        rig.MapCamera.clearFlags = CameraClearFlags.SolidColor;
        rig.MapCamera.backgroundColor = new Color(0.1f, 0.12f, 0.1f);
        rig.MapCamera.cullingMask = ~((1 << zonesLayer) | (1 << 5));
        rig.MapCamera.enabled = false;

        // Session: finish/restart keys and the testing helpers.
        var sessionGo = new GameObject(SessionRootName);
        session = sessionGo.AddComponent<SessionInput>();
        Set(session, "actions", actions);

        var flow = examGo.AddComponent<ExamFlow>();
        Set(flow, "runner", rig.Runner);
        Set(flow, "session", session);
        Set(flow, "parking", rig.Parking);

        var fps = sessionGo.AddComponent<FrameRateSwitcher>();
        Set(fps, "session", session);

        var points = new (string name, Vector3 pos, float yaw)[]
        {
            ("1 Start (Avenue, 50 zone)", CarStart, 0f),
            ("2 Before traffic light (northbound)", new Vector3(LaneOffset, 0.7f, -45f), 0f),
            ("3 Before STOP (East Street southbound)", new Vector3(160f - LaneOffset, 0.7f, 45f), 180f),
            ("4 Rue East (30 zone, eastbound)", new Vector3(40f, 0.7f, 110f - LaneOffset), 90f),
            ("5 Parking lot aisle", new Vector3(-88f, 0.7f, -28f), 90f),
            ("6 Before roundabout", new Vector3(LaneOffset, 0.7f, 50f), 0f),
            ("7 Boulevard westbound (60 zone, before parking entrance)", new Vector3(-30f, 0.7f, LaneOffset), 270f),
        };
        var transforms = new List<Object>();
        foreach (var p in points)
        {
            var t = new GameObject("Teleport " + p.name).transform;
            t.SetParent(sessionGo.transform, false);
            t.SetPositionAndRotation(p.pos, Quaternion.Euler(0f, p.yaw, 0f));
            transforms.Add(t);
        }
        var tele = sessionGo.AddComponent<DebugTeleporter>();
        Set(tele, "session", session);
        Set(tele, "carBody", car.Body);
        SetArray(tele, "points", transforms.ToArray());
        Set(tele, "bay", bay);
        Set(tele, "parking", rig.Parking);

        return rig;
    }

    // ------------------------------------------------------------------ HUD

    static void SetupHud(CarRig car, ExamRig exam, SessionInput session)
    {
        GameObject canvasGo = GameObject.Find("Canvas");
        Require(canvasGo, "GameObject 'Canvas'");
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        if (scaler != null)
        {
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        Transform old = canvasGo.transform.Find(HudRootName);
        if (old != null) Object.DestroyImmediate(old.gameObject);

        // Existing speed text, re-anchored bottom-right.
        GameObject speedGo = GameObject.Find("SpeedText");
        Require(speedGo, "GameObject 'SpeedText'");
        var speedText = speedGo.GetComponent<TextMeshProUGUI>();
        Place((RectTransform)speedGo.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(380f, 80f));
        speedText.fontSize = 60f;
        speedText.fontStyle = FontStyles.Bold;
        speedText.alignment = TextAlignmentOptions.BottomRight;
        speedText.text = "0 km/h";
        var speed = GetOrAdd<SpeedDisplay>(canvasGo);
        Set(speed, "car", car.State);
        Set(speed, "label", speedText);

        var hud = new GameObject(HudRootName, typeof(RectTransform));
        var hudRt = (RectTransform)hud.transform;
        hudRt.SetParent(canvasGo.transform, false);
        Stretch(hudRt);

        TextMeshProUGUI limit = UIText(hudRt, "Limit", new Vector2(1f, 0f), new Vector2(-40f, 125f), new Vector2(380f, 50f), 36f, TextAlignmentOptions.BottomRight, "LIMIT 50");
        TextMeshProUGUI left = UIText(hudRt, "Indicator left", new Vector2(0.5f, 0f), new Vector2(-80f, 40f), new Vector2(120f, 70f), 56f, TextAlignmentOptions.Center, "<<");
        TextMeshProUGUI right = UIText(hudRt, "Indicator right", new Vector2(0.5f, 0f), new Vector2(80f, 40f), new Vector2(120f, 70f), 56f, TextAlignmentOptions.Center, ">>");
        TextMeshProUGUI lightsLabel = UIText(hudRt, "Lights", new Vector2(0.5f, 0f), new Vector2(0f, 115f), new Vector2(320f, 40f), 24f, TextAlignmentOptions.Center, "LIGHTS OFF");
        TextMeshProUGUI status = UIText(hudRt, "Exam status", new Vector2(0f, 1f), new Vector2(30f, -25f), new Vector2(900f, 50f), 30f, TextAlignmentOptions.TopLeft, "EXAM 00:00.0");
        TextMeshProUGUI toast = UIText(hudRt, "Fault toast", new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(1300f, 130f), 42f, TextAlignmentOptions.Top, "");
        TextMeshProUGUI debug = UIText(hudRt, "Debug readouts", new Vector2(0f, 0f), new Vector2(30f, 30f), new Vector2(950f, 80f), 20f, TextAlignmentOptions.BottomLeft, "");
        TextMeshProUGUI help = UIText(hudRt, "Help", new Vector2(1f, 1f), new Vector2(-30f, -25f), new Vector2(560f, 420f), 18f, TextAlignmentOptions.TopRight,
            "<b>DRIVE</b> W/Z gas  S brake/reverse  A-D / Q-D steer\n" +
            "Space handbrake  X / C indicators  H horn  L lights\n" +
            "<b>EXAM</b> Enter finish  R restart\n" +
            "Park: reverse into the coned bay, stop, pull Space\n" +
            "<b>TEST</b> F1 30fps  F2 144fps  F3 free  F4 trip reset\n" +
            "1-7 teleport  F5/F6/F7 parking poses A/B/C");
        help.color = new Color(1f, 1f, 1f, 0.75f);

        // Report panel (hidden until the exam ends).
        var panel = new GameObject("Report panel", typeof(RectTransform), typeof(Image));
        var panelRt = (RectTransform)panel.transform;
        panelRt.SetParent(hudRt, false);
        Stretch(panelRt);
        panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.88f);

        TextMeshProUGUI reportText = UIText(panelRt, "Report text", Vector2.zero, Vector2.zero, Vector2.zero, 24f, TextAlignmentOptions.TopLeft, "");
        var rtr = reportText.rectTransform;
        rtr.anchorMin = new Vector2(0f, 0f);
        rtr.anchorMax = new Vector2(0.56f, 1f);
        rtr.pivot = new Vector2(0f, 1f);
        rtr.offsetMin = new Vector2(60f, 60f);
        rtr.offsetMax = new Vector2(-20f, -60f);
        reportText.textWrappingMode = TextWrappingModes.Normal;

        var mapGo = new GameObject("Fault map", typeof(RectTransform), typeof(RawImage));
        var mapRt = (RectTransform)mapGo.transform;
        mapRt.SetParent(panelRt, false);
        Place(mapRt, new Vector2(0.78f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(780f, 780f));
        var markersGo = new GameObject("Markers", typeof(RectTransform));
        var markersRt = (RectTransform)markersGo.transform;
        markersRt.SetParent(mapRt, false);
        Stretch(markersRt);
        UIText(mapRt, "Map title", new Vector2(0.5f, 1f), new Vector2(0f, 40f), new Vector2(780f, 40f), 24f, TextAlignmentOptions.Bottom,
               "FAULT MAP  <color=#FFC832>minor</color>  <color=#FF5050>serious</color>  (north up)");
        panel.SetActive(false);

        // UI behaviours live on the HUD root.
        var limitDisplay = hud.AddComponent<SpeedLimitDisplay>();
        Set(limitDisplay, "limits", exam.SpeedLimits);
        Set(limitDisplay, "car", car.State);
        Set(limitDisplay, "label", limit);

        var statusDisplay = hud.AddComponent<CarStatusDisplay>();
        Set(statusDisplay, "signals", car.Signals);
        Set(statusDisplay, "headlights", car.Lights);
        Set(statusDisplay, "leftArrow", left);
        Set(statusDisplay, "rightArrow", right);
        Set(statusDisplay, "lightsLabel", lightsLabel);

        var toastC = hud.AddComponent<FaultToast>();
        Set(toastC, "runner", exam.Runner);
        Set(toastC, "label", toast);

        var examStatus = hud.AddComponent<ExamStatusDisplay>();
        Set(examStatus, "runner", exam.Runner);
        Set(examStatus, "label", status);

        var map = hud.AddComponent<FaultMapView>();
        Set(map, "mapCamera", exam.MapCamera);
        Set(map, "image", mapGo.GetComponent<RawImage>());
        Set(map, "markerLayer", markersRt);

        var report = hud.AddComponent<ReportScreen>();
        Set(report, "runner", exam.Runner);
        Set(report, "fileWriter", exam.Writer);
        Set(report, "panel", panel);
        Set(report, "reportText", reportText);
        Set(report, "faultMap", map);

        var debugHud = hud.AddComponent<DebugHud>();
        Set(debugHud, "car", car.State);
        Set(debugHud, "session", session);
        Set(debugHud, "label", debug);
    }

    static TextMeshProUGUI UIText(RectTransform parent, string textName, Vector2 anchor, Vector2 pos, Vector2 size, float fontSize,
                                  TextAlignmentOptions align, string text)
    {
        var go = new GameObject(textName, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, anchor, anchor, pos, size);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        tmp.outlineWidth = 0.15f;
        tmp.outlineColor = new Color32(0, 0, 0, 200);
        return tmp;
    }

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // ------------------------------------------------------------------ small helpers

    static Transform Group(string groupName)
    {
        var t = new GameObject(groupName).transform;
        t.SetParent(town, false);
        return t;
    }

    static GameObject Prim(PrimitiveType type, string objName, Transform parent, Vector3 pos, Vector3 scale, string mat,
                           bool keepCollider = false, Quaternion? rot = null)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = objName;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = Mats[mat];
        return go;
    }

    static T Trigger<T>(string objName, Transform parent, Vector3 center, Vector3 size, Quaternion rot) where T : RoadMarker
    {
        var go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(center, rot);
        go.layer = zonesLayer;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.size = size;
        return go.AddComponent<T>();
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        return go.TryGetComponent(out T c) ? c : go.AddComponent<T>();
    }

    static void DestroyRoot(string rootName)
    {
        foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == rootName) Object.DestroyImmediate(go);
    }

    static void Require(Object o, string what)
    {
        if (o == null) throw new Exception("[TownBuilder] missing: " + what);
    }

    static SerializedProperty Prop(SerializedObject so, string prop)
    {
        SerializedProperty p = so.FindProperty(prop);
        if (p == null) throw new Exception($"[TownBuilder] {so.targetObject.GetType().Name} has no serialized field '{prop}'");
        return p;
    }

    static void Set(Object target, string prop, Object value)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetF(Object target, string prop, float value)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).floatValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetI(Object target, string prop, int value)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetEnum(Object target, string prop, int index)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).enumValueIndex = index;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetV2(Object target, string prop, Vector2 value)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).vector2Value = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetArray(Object target, string prop, Object[] values)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, prop);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
