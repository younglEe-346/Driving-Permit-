using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using TMPro;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the whole test town into Assets/Scenes/Town.unity and wires every Inspector
/// reference (car, rules, examiner, HUD, report, debug tools). Safe to run again: it deletes
/// what it generated before and rebuilds it. Menu: Driving Permit > Rebuild Town and Wire Scene.
/// Batch: Unity -batchmode -executeMethod TownBuilder.BuildBatch
/// </summary>
public static partial class TownBuilder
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
    const string WorldRootName = "World (generated)";
    const string CarModelPath = "Assets/Models/Car/LowPolyCar.prefab";
    const string AudioFolder = "Assets/Audio/";

    const float RoadWidth = 8f;
    const float LaneOffset = 2f;
    const float LineY = 0.025f;

    static readonly Vector3 CarStart = new Vector3(2f, 0.7f, -130f);

    static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    static int zonesLayer;
    static int wheelsLayer;
    static int minimapLayer;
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
        minimapLayer = EnsureLayer("Minimap");
        IgnoreLayerCollision(wheelsLayer, zonesLayer);
        TownArt.MakeTextures();
        CreateMaterials();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        DestroyRoot(TownRootName);
        DestroyRoot(ExamRootName);
        DestroyRoot(SessionRootName);
        DestroyRoot(WorldRootName);
        DestroyRoot("ground");
        ZebraWalkways.Clear();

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
        GameObject lightPools = BuildStreetLamps();
        NavMeshSurface navMesh = BakeWalkways();

        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
        Require(actions, ActionsPath);

        CarRig car = SetupCar(actions);
        SetupCamera(car);
        ExamRig exam = SetupExam(car, bay, actions, out SessionInput session);
        SetupVehicles(car, session);
        WorldRig world = SetupWorld(car, session, lightPools);
        SetupHud(car, exam, session, world);
        Debug.Log($"[TownBuilder] NavMesh baked: {navMesh.navMeshData.name}.");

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
        // Phase 2: car lamps, street lamps, windows
        Mat("TailGlow", new Color(0.35f, 0.02f, 0.02f), 0.6f, new Color(1.5f, 0.05f, 0.05f));
        Mat("BrakeOn", new Color(1f, 0.1f, 0.1f), 0.6f, new Color(6f, 0.2f, 0.2f));
        Mat("ReverseOn", Color.white, 0.6f, new Color(4f, 4f, 4f));
        Mat("StreetLamp", new Color(0.9f, 0.88f, 0.8f), 0.5f, Color.black);   // NightLights lights it
        Mat("Stone", new Color(0.72f, 0.7f, 0.66f), 0.3f);
        for (int i = 0; i < 4; i++) TownArt.MakeFacadeMaterial(Mats["Building" + i]);
        Mats["LightPool"] = TownArt.LightPoolMaterial($"{MatFolder}/LightPool.mat");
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

    // Road centre lines between junction boxes: centre line, pavements both sides, street lamps.
    static readonly List<(Vector2 a, Vector2 b)> Segments = new List<(Vector2, Vector2)>
    {
        // original town
        (new Vector2(0f, -160f), new Vector2(0f, -104f)), (new Vector2(0f, -96f), new Vector2(0f, -4f)),
        (new Vector2(0f, 4f), new Vector2(0f, 92f)),
        (new Vector2(-200f, 0f), new Vector2(-164f, 0f)), (new Vector2(-156f, 0f), new Vector2(-129f, 0f)),
        (new Vector2(-121f, 0f), new Vector2(-4f, 0f)),
        (new Vector2(4f, 0f), new Vector2(76f, 0f)), (new Vector2(84f, 0f), new Vector2(156f, 0f)),
        (new Vector2(164f, 0f), new Vector2(200f, 0f)),
        (new Vector2(18f, 110f), new Vector2(156f, 110f)), (new Vector2(-156f, 110f), new Vector2(-18f, 110f)),
        (new Vector2(160f, 4f), new Vector2(160f, 106f)), (new Vector2(-160f, 4f), new Vector2(-160f, 106f)),
        // south district (phase 2)
        (new Vector2(-156f, -100f), new Vector2(-129f, -100f)), (new Vector2(-121f, -100f), new Vector2(-4f, -100f)),
        (new Vector2(4f, -100f), new Vector2(76f, -100f)), (new Vector2(84f, -100f), new Vector2(156f, -100f)),
        (new Vector2(160f, -96f), new Vector2(160f, -4f)), (new Vector2(-160f, -96f), new Vector2(-160f, -4f)),
        (new Vector2(80f, -96f), new Vector2(80f, -4f)), (new Vector2(-125f, -96f), new Vector2(-125f, -4f)),
    };

    static readonly List<Rect> RoadRects = new List<Rect>();
    static Transform walkways;

    static void BuildRoads()
    {
        Transform roads = Group("Roads");
        walkways = Group("Walkways (navmesh)");
        RoadRects.Clear();

        // Asphalt (overlapping at junctions, same material: no visible seam).
        Asphalt(roads, "Avenue", new Vector2(0f, -160f), new Vector2(0f, 92f));
        Asphalt(roads, "Boulevard", new Vector2(-200f, 0f), new Vector2(200f, 0f));
        Asphalt(roads, "Rue East", new Vector2(18f, 110f), new Vector2(164f, 110f));
        Asphalt(roads, "Rue West", new Vector2(-164f, 110f), new Vector2(-18f, 110f));
        Asphalt(roads, "East Street", new Vector2(160f, -104f), new Vector2(160f, 114f));
        Asphalt(roads, "West Street", new Vector2(-160f, -104f), new Vector2(-160f, 114f));
        Asphalt(roads, "South Road", new Vector2(-164f, -100f), new Vector2(164f, -100f));
        Asphalt(roads, "Market Street", new Vector2(80f, -100f), new Vector2(80f, 0f));
        Asphalt(roads, "Mill Street", new Vector2(-125f, -100f), new Vector2(-125f, 0f));

        foreach (var (a, b) in Segments)
        {
            Strip(roads, "Centre line", a, b, 0f, 0.15f, LineY, "Line");
            // Pavements live under the walkways group: they are what the civilians' NavMesh is baked from.
            Strip(walkways, "Pavement", a, b, RoadWidth * 0.5f + 1.2f, 2f, 0.015f, "Sidewalk");
            Strip(walkways, "Pavement", a, b, -(RoadWidth * 0.5f + 1.2f), 2f, 0.015f, "Sidewalk");
            Strip(roads, "Kerb", a, b, RoadWidth * 0.5f + 0.12f, 0.2f, 0.03f, "Kerb");
            Strip(roads, "Kerb", a, b, -(RoadWidth * 0.5f + 0.12f), 0.2f, 0.03f, "Kerb");
        }
    }

    static void Asphalt(Transform parent, string roadName, Vector2 a, Vector2 b)
    {
        Strip(parent, roadName, a, b, 0f, RoadWidth, 0.01f, "Asphalt");
        Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
        const float margin = RoadWidth * 0.5f + 3f;     // road + pavement
        RoadRects.Add(Rect.MinMaxRect(min.x - margin, min.y - margin, max.x + margin, max.y + margin));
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
        Prim(PrimitiveType.Cube, "Monument", r, c + new Vector3(0f, 3f, 0f), new Vector3(2f, 5f, 2f), "Stone", keepCollider: true);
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
        // South district
        Zone(z, 50, new Vector2(-80f, -100f), new Vector2(152f, 10f));  // South Road west
        Zone(z, 30, new Vector2(40f, -100f), new Vector2(72f, 10f));    // South Road school zone (zebra)
        Zone(z, 50, new Vector2(120f, -100f), new Vector2(72f, 10f));   // South Road east
        Zone(z, 50, new Vector2(160f, -50f), new Vector2(10f, 92f));    // East Street south
        Zone(z, 50, new Vector2(-160f, -50f), new Vector2(10f, 92f));   // West Street south
        Zone(z, 30, new Vector2(80f, -50f), new Vector2(10f, 92f));     // Market Street
        Zone(z, 40, new Vector2(-125f, -50f), new Vector2(10f, 92f));   // Mill Street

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
            // South district
            (50, new Vector2(-152f, -105.5f), Vector3.right), (50, new Vector2(-8f, -94.5f), Vector3.left),
            (30, new Vector2(8f, -105.5f), Vector3.right), (30, new Vector2(72f, -94.5f), Vector3.left),
            (50, new Vector2(88f, -105.5f), Vector3.right), (50, new Vector2(152f, -94.5f), Vector3.left),
            (50, new Vector2(165.5f, -92f), Vector3.forward), (50, new Vector2(154.5f, -8f), Vector3.back),
            (50, new Vector2(-154.5f, -92f), Vector3.forward), (50, new Vector2(-165.5f, -8f), Vector3.back),
            (30, new Vector2(85.5f, -92f), Vector3.forward), (30, new Vector2(74.5f, -8f), Vector3.back),
            (40, new Vector2(-119.5f, -92f), Vector3.forward), (40, new Vector2(-130.5f, -8f), Vector3.back),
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
        // South district: the side roads give way to the Avenue and the Boulevard.
        StopSign(s, "South Road eastbound", new Vector3(-5f, 0f, -100f - LaneOffset), Vector3.right, new Vector3(-6.5f, 0f, -105.5f));
        StopSign(s, "South Road westbound", new Vector3(5f, 0f, -100f + LaneOffset), Vector3.left, new Vector3(6.5f, 0f, -94.5f));
        StopSign(s, "Market Street northbound", new Vector3(80f + LaneOffset, 0f, -5f), Vector3.forward, new Vector3(85.5f, 0f, -6.5f));
        StopSign(s, "Market Street southbound", new Vector3(80f - LaneOffset, 0f, -95f), Vector3.back, new Vector3(74.5f, 0f, -93.5f));
        StopSign(s, "Mill Street northbound", new Vector3(-125f + LaneOffset, 0f, -5f), Vector3.forward, new Vector3(-119.5f, 0f, -6.5f));
        StopSign(s, "Mill Street southbound", new Vector3(-125f - LaneOffset, 0f, -95f), Vector3.back, new Vector3(-130.5f, 0f, -93.5f));
        StopSign(s, "East Street northbound", new Vector3(160f + LaneOffset, 0f, -5f), Vector3.forward, new Vector3(165.5f, 0f, -6.5f));
        StopSign(s, "West Street northbound", new Vector3(-160f + LaneOffset, 0f, -5f), Vector3.forward, new Vector3(-154.5f, 0f, -6.5f));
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
        // Phase 2: two more crossings in the south district (used by the civilians).
        Transform more = Group("Zebra crossings (south district)");
        ZebraAt(more, "South Road school", new Vector3(40f, 0f, -100f), roadAlongZ: false);
        ZebraAt(more, "Market Street", new Vector3(80f, 0f, -50f), roadAlongZ: true);

        Transform z = Group("Zebra crossing");
        const float zc = -60f;
        ZebraCrossing crossing = ZebraAt(z, "Avenue", new Vector3(0f, 0f, zc), roadAlongZ: true);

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
    }

    /// <summary>
    /// A zebra crossing across a road: stripes, the trigger the examiner and civilians use (its local
    /// X axis points across the road), a walkway strip for the NavMesh, and a sign each way.
    /// </summary>
    static ZebraCrossing ZebraAt(Transform parent, string where, Vector3 center, bool roadAlongZ)
    {
        Quaternion rot = roadAlongZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
        Vector3 along = rot * Vector3.forward;          // along the road
        for (int i = 0; i < 8; i++)
            Prim(PrimitiveType.Cube, "Stripe", parent, center + rot * new Vector3(-3.5f + i, LineY, 0f), new Vector3(0.5f, 0.02f, 3f), "Line", rot: rot);
        var crossing = Trigger<ZebraCrossing>($"Zebra crossing zone {where}", parent, center + Vector3.up * 1.5f, new Vector3(8f, 3f, 3f), rot);

        // Walkway joining both pavements (only for the NavMesh bake; hidden after baking).
        GameObject walk = Prim(PrimitiveType.Cube, "Zebra walkway (navmesh)", walkways, center + Vector3.up * 0.012f,
                               new Vector3(RoadWidth + 2.6f, 0.02f, 2.6f), "Asphalt", rot: rot);
        walk.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ZebraWalkways.Add(walk.GetComponent<MeshRenderer>());

        Vector3 right = rot * Vector3.right;
        Sign(parent, "Crossing sign", center - along * 12f + right * 5.5f, along, "SignWhite", "ZEBRA", new Color(0.1f, 0.3f, 0.9f));
        Sign(parent, "Crossing sign", center + along * 12f - right * 5.5f, -along, "SignWhite", "ZEBRA", new Color(0.1f, 0.3f, 0.9f));
        return crossing;
    }

    static readonly List<MeshRenderer> ZebraWalkways = new List<MeshRenderer>();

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
        // South district
        TurnZoneBox(t, "South crossroad", new Vector2(0f, -100f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Corner South-East", new Vector2(160f, -100f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Corner South-West", new Vector2(-160f, -100f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Market T north", new Vector2(80f, 0f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Market T south", new Vector2(80f, -100f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Mill T north", new Vector2(-125f, 0f), 20f, ZoneKind.Junction);
        TurnZoneBox(t, "Mill T south", new Vector2(-125f, -100f), 20f, ZoneKind.Junction);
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
        TownArt.BeginBuildings();
        Block(b, 8f, 8f, 152f, 102f);
        Block(b, -152f, 8f, -8f, 102f);
        Block(b, -195f, 118f, 195f, 190f);
        Block(b, 168f, 8f, 195f, 102f);
        Block(b, -195f, 8f, -168f, 102f);
        // South district blocks, between the new streets
        Block(b, 8f, -92f, 74f, -8f);
        Block(b, 86f, -92f, 152f, -8f);
        Block(b, 168f, -92f, 195f, -8f);
        Block(b, -119f, -92f, -8f, -8f);
        Block(b, -152f, -92f, -131f, -8f);
        Block(b, -195f, -92f, -168f, -8f);
        Block(b, 8f, -150f, 195f, -108f);
        Block(b, -195f, -150f, -8f, -108f);
        TownArt.EndBuildings();
    }

    /// <summary>
    /// Buildings with window grids (TownArt facade atlas): 2 to 8 floors, shops or windows on the
    /// ground floor, a door per wall, a parapet, and sometimes a rooftop unit. One box collider each.
    /// </summary>
    static void Block(Transform parent, float x0, float z0, float x1, float z1)
    {
        for (float x = x0; x + 10f <= x1; x += 24f)
        for (float z = z0; z + 10f <= z1; z += 24f)
        {
            float w = Mathf.Min(12f + (float)rng.NextDouble() * 9f, x1 - x);
            float d = Mathf.Min(12f + (float)rng.NextDouble() * 9f, z1 - z);
            int floors = 2 + rng.Next(0, 7);
            var rect = new Rect(x, z, w, d);
            if (Excluded(rect)) continue;

            var go = new GameObject("Building");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(x + w * 0.5f, 0f, z + d * 0.5f);
            go.AddComponent<MeshFilter>().sharedMesh = TownArt.BuildingMesh(w, d, floors, rng);
            go.AddComponent<MeshRenderer>().sharedMaterial = Mats["Building" + rng.Next(0, 4)];
            float height = 3.6f + (floors - 1) * 3f;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, height * 0.5f, 0f);
            box.size = new Vector3(w, height, d);
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

            if (rng.NextDouble() < 0.55)        // rooftop unit (air conditioning / stair housing)
            {
                float uw = 2f + (float)rng.NextDouble() * 3f, ud = 2f + (float)rng.NextDouble() * 3f;
                GameObject unit = Prim(PrimitiveType.Cube, "Rooftop unit", go.transform,
                                       new Vector3(((float)rng.NextDouble() - 0.5f) * (w - uw - 2f), height + 0.9f, ((float)rng.NextDouble() - 0.5f) * (d - ud - 2f)),
                                       new Vector3(uw, 1.8f, ud), "Pole");
                GameObjectUtility.SetStaticEditorFlags(unit, StaticEditorFlags.BatchingStatic);
            }
        }
    }

    static bool Excluded(Rect r)
    {
        var roundabout = new Vector2(0f, 110f);
        Vector2 nearest = new Vector2(Mathf.Clamp(roundabout.x, r.xMin, r.xMax), Mathf.Clamp(roundabout.y, r.yMin, r.yMax));
        if (Vector2.Distance(nearest, roundabout) < 28f) return true;
        if (r.Overlaps(new Rect(-106f, -48f, 52f, 44f))) return true;   // parking lot
        foreach (Rect road in RoadRects) if (r.Overlaps(road)) return true;
        return false;
    }

    // ------------------------------------------------------------------ street lamps (night)

    /// <summary>
    /// A lamp every 30 m along each road, alternating sides. The heads use one emissive material
    /// that NightLights switches; under each lamp a fake light pool (additive quad) shows at night.
    /// No real-time lights: works on a weak PC.
    /// </summary>
    static GameObject BuildStreetLamps()
    {
        Transform lamps = Group("Street lamps");
        Transform pools = new GameObject("Light pools (night only)").transform;
        pools.SetParent(lamps, false);
        int n = 0;
        foreach (var (a, b) in Segments)
        {
            Vector2 dir = (b - a).normalized;
            float length = Vector2.Distance(a, b);
            var side2 = new Vector2(dir.y, -dir.x);         // to the right of travel a -> b
            for (float s = 8f; s < length - 4f; s += 30f, n++)
            {
                float sign = n % 2 == 0 ? 1f : -1f;
                Vector2 p = a + dir * s + side2 * sign * (RoadWidth * 0.5f + 2.0f);
                var basePos = new Vector3(p.x, 0f, p.y);
                Vector3 toRoad = -new Vector3(side2.x, 0f, side2.y) * sign;
                var root = new GameObject("Street lamp").transform;
                root.SetParent(lamps, false);
                root.SetPositionAndRotation(basePos, Quaternion.LookRotation(toRoad));
                Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 3.2f, 0f), new Vector3(0.14f, 3.2f, 0.14f), "Pole", keepCollider: true);
                Prim(PrimitiveType.Cube, "Arm", root, new Vector3(0f, 6.3f, 0.75f), new Vector3(0.1f, 0.1f, 1.5f), "Pole");
                Prim(PrimitiveType.Cube, "Lamp head", root, new Vector3(0f, 6.22f, 1.45f), new Vector3(0.35f, 0.12f, 0.7f), "StreetLamp");
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);

                GameObject pool = Prim(PrimitiveType.Quad, "Light pool", pools, basePos + toRoad * 2.2f + Vector3.up * 0.045f,
                                       new Vector3(9f, 9f, 1f), "LightPool", rot: Quaternion.Euler(90f, 0f, 0f));
                pool.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pool.GetComponent<MeshRenderer>().receiveShadows = false;
            }
        }
        pools.gameObject.SetActive(false);   // NightLights shows them after dark
        Debug.Log($"[TownBuilder] {n} street lamps.");
        return pools.gameObject;
    }

    // ------------------------------------------------------------------ NavMesh for civilians

    /// <summary>Bakes the civilians' NavMesh from the pavements and zebra walkways only.</summary>
    static NavMeshSurface BakeWalkways()
    {
        var surface = walkways.gameObject.AddComponent<NavMeshSurface>();
        surface.agentTypeID = 0;                                   // Humanoid
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.RenderMeshes;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.12f;
        surface.BuildNavMesh();
        Require(surface.navMeshData, "baked NavMesh");

        const string path = "Assets/Generated/TownNavMesh.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(surface.navMeshData, path);
        surface.navMeshData = AssetDatabase.LoadAssetAtPath<UnityEngine.AI.NavMeshData>(path);

        foreach (MeshRenderer r in ZebraWalkways) r.enabled = false;   // only needed for the bake
        return surface;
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
        // Step 1 (driving simulator): stronger brakes are safe now that ABS stops the wheels locking.
        SetF(controller, "brakeTorque", 2400f);
        SetF(controller, "rearBrakeBias", 0.6f);
        SetF(controller, "maxSteerAngle", 32f);
        SetF(controller, "minSteerAngle", 6f);
        SetF(controller, "lowSpeedKmh", 10f);
        SetF(controller, "highSpeedKmh", 80f);

        // Anti-flip: tyre forces act 0.3 m above the contact patch (closer to the centre of mass,
        // less roll lever), slightly softer side grip at the limit so the car slides before it tips.
        foreach (WheelCollider w in wheels)
        {
            w.forceAppPointDistance = 0.3f;
            WheelFrictionCurve side = w.sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.extremumValue = 1f;
            side.asymptoteSlip = 0.6f;
            side.asymptoteValue = 0.7f;
            side.stiffness = 1.6f;
            w.sidewaysFriction = side;
        }
        var stability = GetOrAdd<VehicleStability>(car);
        var sso = new SerializedObject(stability);
        Prop(sso, "centerOfMass").vector3Value = new Vector3(0f, -0.4f, 0.05f);
        SerializedProperty bars = Prop(sso, "antiRollBars");
        bars.arraySize = 2;
        float[] barStiffness = { 6500f, 4500f };
        for (int i = 0; i < 2; i++)
        {
            SerializedProperty b = bars.GetArrayElementAtIndex(i);
            b.FindPropertyRelative("left").objectReferenceValue = wheels[i * 2];
            b.FindPropertyRelative("right").objectReferenceValue = wheels[i * 2 + 1];
            b.FindPropertyRelative("stiffness").floatValue = barStiffness[i];
        }
        sso.ApplyModifiedPropertiesWithoutUndo();

        // Phase 2: the low-poly Blender car replaces the box body, the cabin and the cylinder wheels.
        Transform old = ct.Find(CarExtrasName);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform extras = new GameObject(CarExtrasName).transform;
        extras.SetParent(ct, false);
        var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarModelPath);
        Require(modelPrefab, CarModelPath + " (menu Driving Permit > Build Low-Poly Car Prefab)");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, extras);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        Transform M(string n) { Transform t = model.transform.Find(n); Require(t, "LowPolyCar/" + n); return t; }

        // Old visuals stay (hidden) so nothing else breaks; the Body keeps its BoxCollider for collisions.
        Transform oldBody = ct.Find("Body");
        if (oldBody != null && oldBody.TryGetComponent(out MeshRenderer bodyRenderer)) bodyRenderer.enabled = false;
        foreach (Transform m in meshes) if (m.TryGetComponent(out MeshRenderer mr)) mr.enabled = false;

        string[] modelWheels = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
        var visuals = GetOrAdd<WheelVisuals>(car);
        var so = new SerializedObject(visuals);
        SerializedProperty arr = Prop(so, "wheels");
        arr.arraySize = 4;
        for (int i = 0; i < 4; i++)
        {
            SerializedProperty e = arr.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("collider").objectReferenceValue = wheels[i];
            e.FindPropertyRelative("mesh").objectReferenceValue = M(modelWheels[i]);
        }
        Prop(so, "meshRotationOffset").vector3Value = Vector3.zero;   // Blender wheels already turn about X
        so.ApplyModifiedPropertiesWithoutUndo();

        rig.Signals = GetOrAdd<TurnSignals>(car);
        Set(rig.Signals, "input", rig.Input);

        rig.State = GetOrAdd<CarState>(car);
        Set(rig.State, "body", rig.Body);
        Set(rig.State, "turnSignals", rig.Signals);

        rig.Sensor = GetOrAdd<RoadSensor>(car);
        rig.Collisions = GetOrAdd<CarCollisionReporter>(car);

        // Lamps on the Blender model: indicators blink, headlamp glass glows, rear lamps switch material.
        var blinker = GetOrAdd<IndicatorBlinker>(car);
        Set(blinker, "signals", rig.Signals);
        SetArray(blinker, "leftLamps", new Object[] { M("Indicator_FL").gameObject, M("Indicator_RL").gameObject });
        SetArray(blinker, "rightLamps", new Object[] { M("Indicator_FR").gameObject, M("Indicator_RR").gameObject });

        var lamps = new List<Object>();
        var lenses = new List<Object> { M("HeadlampGlow_L").gameObject, M("HeadlampGlow_R").gameObject };
        foreach (float x in new[] { -0.645f, 0.645f })
        {
            var lightGo = new GameObject("Headlight");
            lightGo.transform.SetParent(extras, false);
            lightGo.transform.localPosition = new Vector3(x, 0.26f, 2.12f);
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

        // Rear lamps: dim with the headlights, bright when braking, white reverse lamps.
        var controller2 = car.GetComponent<CarController>();
        var tail = GetOrAdd<TailLights>(car);
        Set(tail, "controller", controller2);
        Set(tail, "headlights", rig.Lights);
        SetArray(tail, "rearLamps", new Object[] { M("TailLamp_L").GetComponent<Renderer>(), M("TailLamp_R").GetComponent<Renderer>() });
        Set(tail, "lampOff", Mats["TailLamp"]);
        Set(tail, "tailOn", Mats["TailGlow"]);
        Set(tail, "brakeOn", Mats["BrakeOn"]);
        SetArray(tail, "reverseLamps", new Object[] { M("ReverseLamp_L").GetComponent<Renderer>(), M("ReverseLamp_R").GetComponent<Renderer>() });
        Set(tail, "reverseOff", Mats["LampOff"]);
        Set(tail, "reverseOn", Mats["ReverseOn"]);

        // Engine (2 loops) and tyre (2 loops, slip-driven) sounds on a child object.
        var audioGo = new GameObject("Car Audio");
        audioGo.transform.SetParent(extras, false);
        AudioSource Loop(string clip, float priorityVolume)
        {
            var s = audioGo.AddComponent<AudioSource>();
            s.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + clip);
            Require(s.clip, AudioFolder + clip);
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.priority = 64;
            s.volume = priorityVolume;
            return s;
        }
        var carAudio = audioGo.AddComponent<CarAudio>();
        Set(carAudio, "car", rig.State);
        Set(carAudio, "controller", controller2);
        Set(carAudio, "engineIdle", Loop("engine_idle.wav", 0f));
        Set(carAudio, "engineLoad", Loop("engine_load.wav", 0f));

        var tyreAudio = audioGo.AddComponent<TyreAudio>();
        Set(tyreAudio, "car", rig.State);
        SetArray(tyreAudio, "wheels", wheels);
        Set(tyreAudio, "skidSource", Loop("tyre_skid.wav", 0f));
        Set(tyreAudio, "scrubSource", Loop("tyre_scrub.wav", 0f));

        return rig;
    }

    // ------------------------------------------------------------------ world life: day/night, civilians, graphics

    sealed class WorldRig
    {
        public DayNightCycle DayNight;
        public GraphicsToggle Graphics;
    }

    static WorldRig SetupWorld(CarRig car, SessionInput session, GameObject lightPools)
    {
        var root = new GameObject(WorldRootName);
        var rig = new WorldRig();

        GameObject sunGo = GameObject.Find("Directional Light");
        Require(sunGo, "GameObject 'Directional Light'");
        var sun = sunGo.GetComponent<Light>();
        sun.shadows = LightShadows.Soft;

        // Fog and trilight ambient: the day/night script drives their colours.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 120f;
        RenderSettings.fogEndDistance = 480f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.sun = sun;

        rig.DayNight = root.AddComponent<DayNightCycle>();
        Set(rig.DayNight, "sun", sun);
        Set(rig.DayNight, "session", session);
        SetF(rig.DayNight, "startHour", 11f);
        SetF(rig.DayNight, "realMinutesPerDay", 24f);
        SetF(rig.DayNight, "sunIntensity", 2f);

        var night = root.AddComponent<NightLights>();
        Set(night, "cycle", rig.DayNight);
        var nso = new SerializedObject(night);
        SerializedProperty glows = Prop(nso, "glows");
        var glowList = new List<(Material, Color)> { (Mats["StreetLamp"], TownArt.LampNightGlow) };
        for (int i = 0; i < 4; i++) glowList.Add((Mats["Building" + i], TownArt.WindowNightGlow));
        glows.arraySize = glowList.Count;
        for (int i = 0; i < glowList.Count; i++)
        {
            glows.GetArrayElementAtIndex(i).FindPropertyRelative("material").objectReferenceValue = glowList[i].Item1;
            glows.GetArrayElementAtIndex(i).FindPropertyRelative("nightEmission").colorValue = glowList[i].Item2;
        }
        SerializedProperty nightOnly = Prop(nso, "nightOnly");
        nightOnly.arraySize = 1;
        nightOnly.GetArrayElementAtIndex(0).objectReferenceValue = lightPools;
        nso.ApplyModifiedPropertiesWithoutUndo();

        // Post-processing: subtle bloom so lamps and windows glow (F9 switches it off for weak PCs).
        var cam = Camera.main;
        Require(cam, "Main Camera");
        var camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        GameObject volumeGo = GameObject.Find("Global Volume");
        if (volumeGo == null) volumeGo = new GameObject("Global Volume");
        volumeGo.layer = 0;
        var volume = GetOrAdd<UnityEngine.Rendering.Volume>(volumeGo);
        volume.isGlobal = true;
        volume.sharedProfile = TownArt.PostFxProfile();

        rig.Graphics = root.AddComponent<GraphicsToggle>();
        Set(rig.Graphics, "session", session);
        Set(rig.Graphics, "mainCamera", cam);
        Set(rig.Graphics, "sun", sun);

        // Civilians on the pavements (NavMesh baked from the walkways).
        var civRoot = new GameObject("Civilians");
        civRoot.transform.SetParent(root.transform, false);
        var spawner = civRoot.AddComponent<CivilianSpawner>();
        Set(spawner, "car", car.State);
        SetArray(spawner, "prefabs", TownArt.CivilianPrefabs(0));
        SetI(spawner, "count", 28);

        // Step 4 (driving simulator): AI traffic on a lane network generated from the road segments.
        TrafficBuilder.Build(root.transform, Segments, car.State, rig.DayNight, zonesLayer, wheelsLayer, minimapLayer, 12);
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
            ("8 South Road eastbound (before STOP at the Avenue)", new Vector3(-45f, 0.7f, -100f - LaneOffset), 90f),
            ("9 Market Street northbound (30 zone, zebra)", new Vector3(80f + LaneOffset, 0.7f, -88f), 0f),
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

    static void SetupHud(CarRig car, ExamRig exam, SessionInput session, WorldRig world)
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
        TextMeshProUGUI debug = UIText(hudRt, "Debug readouts", new Vector2(0f, 0f), new Vector2(30f, 30f), new Vector2(950f, 160f), 20f, TextAlignmentOptions.BottomLeft, "");
        TextMeshProUGUI vehicleName = UIText(hudRt, "Vehicle name", new Vector2(0.5f, 0f), new Vector2(0f, 165f), new Vector2(900f, 50f), 32f, TextAlignmentOptions.Center, "");
        // Help sits under the minimap and its satnav panel (top-right, built by MinimapBuilder).
        TextMeshProUGUI help = UIText(hudRt, "Help", new Vector2(1f, 1f), new Vector2(-30f, -470f), new Vector2(560f, 420f), 18f, TextAlignmentOptions.TopRight,
            "<b>DRIVE</b> W/Z gas  S brake/reverse  A-D / Q-D steer\n" +
            "Space handbrake  X / C indicators  H horn  L lights\n" +
            "V vehicle: car / truck / motorcycle (when stopped)\n" +
            "<b>EXAM</b> Enter finish  R restart\n" +
            "Park: reverse into the coned bay, stop, pull Space\n" +
            "<b>TEST</b> F1 30fps  F2 144fps  F3 free  F4 trip reset\n" +
            "1-9 teleport  F5/F6/F7 parking poses A/B/C\n" +
            "F8 time +3 h (night)  F9 graphics high/low");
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
        Set(debugHud, "dayNight", world.DayNight);
        Set(debugHud, "graphics", world.Graphics);
        Set(debugHud, "controller", car.Root.GetComponent<CarController>());
        Set(debugHud, "stability", car.Root.GetComponent<VehicleStability>());
        Set(debugHud, "tyres", car.Root.GetComponentInChildren<TyreAudio>());
        var switcher = car.Root.GetComponent<VehicleSwitcher>();
        Require(switcher, "VehicleSwitcher on Car (SetupVehicles)");
        Set(debugHud, "switcher", switcher);
        var nameDisplay = hud.AddComponent<VehicleNameDisplay>();
        Set(nameDisplay, "switcher", switcher);
        Set(nameDisplay, "label", vehicleName);

        MinimapBuilder.Build(hudRt, car.State, world.Graphics, minimapLayer,
                             (1 << zonesLayer) | (1 << 5) | (1 << wheelsLayer));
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
