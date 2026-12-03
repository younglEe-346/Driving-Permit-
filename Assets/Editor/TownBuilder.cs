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
        GraphicsTiers.Ensure();                  // Low / Medium / High quality levels and their URP assets
        CreateMaterials();
        HudStyle.Prepare();                      // Barlow fonts (default TMP font), UI sprites
        foreach (string face in new[] { "crossing", "stop", "roundabout" })
        {
            Mats["Sign_" + face] = HudStyle.SignMaterial(face);
            Mats["Sign_" + face + "_back"] = HudStyle.SignBackMaterial(face);
        }
        TownArt.PrepareCivilians();              // models + walk controller (the zebra pedestrian uses them too)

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
        BuildPark();
        BuildRound5Map();
        GameObject lightPools = BuildStreetLamps();
        NavMeshSurface navMesh = BakeWalkways();

        var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
        Require(actions, ActionsPath);

        CarRig car = SetupCar(actions);
        foreach (BusStop stop in busStops) Set(stop, "car", car.State);
        foreach (Pedestrian p in town.GetComponentsInChildren<Pedestrian>(true)) Set(p, "car", car.State);   // zebra pedestrians wait for it
        SetupCamera(car);
        ExamRig exam = SetupExam(car, bay, actions, out SessionInput session);
        SetupVehicles(car, session);
        WorldRig world = SetupWorld(car, session, lightPools);
        FillParkingLot();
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
        Mat("Water", new Color(0.16f, 0.38f, 0.55f), 0.92f);
        Round5Materials();
        // Parking lot life: trees, hedges, the accessible bay, the P sign
        Mat("Leaves", new Color(0.24f, 0.46f, 0.2f), 0.1f);
        Mat("LeavesDark", new Color(0.16f, 0.36f, 0.17f), 0.1f);
        Mat("Bark", new Color(0.36f, 0.25f, 0.16f), 0.1f);
        Mat("BayBlue", new Color(0.18f, 0.36f, 0.7f), 0.1f);
        Mat("SignBlue", new Color(0.08f, 0.3f, 0.75f), 0.4f);
        for (int i = 0; i < 4; i++) TownArt.MakeFacadeMaterial(Mats["Building" + i]);
        Mats["MissionBeam"] = MissionBeamMaterial();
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
        BuildGroundRound5();
    }

    // Road centre lines between junction boxes: centre line, pavements both sides, street lamps.
    static readonly List<(Vector2 a, Vector2 b)> Segments = new List<(Vector2, Vector2)>
    {
        // original town
        (new Vector2(0f, -160f), new Vector2(0f, -104f)), (new Vector2(0f, -96f), new Vector2(0f, -4f)),
        (new Vector2(0f, 4f), new Vector2(0f, 92f)),
        (new Vector2(-292f, 0f), new Vector2(-164f, 0f)), (new Vector2(-156f, 0f), new Vector2(-129f, 0f)),
        (new Vector2(-121f, 0f), new Vector2(-4f, 0f)),
        (new Vector2(4f, 0f), new Vector2(76f, 0f)), (new Vector2(84f, 0f), new Vector2(156f, 0f)),
        (new Vector2(164f, 0f), new Vector2(292f, 0f)),
        (new Vector2(18f, 110f), new Vector2(76f, 110f)), (new Vector2(84f, 110f), new Vector2(156f, 110f)),
        (new Vector2(-156f, 110f), new Vector2(-129f, 110f)), (new Vector2(-121f, 110f), new Vector2(-18f, 110f)),
        (new Vector2(160f, 4f), new Vector2(160f, 106f)), (new Vector2(-160f, 4f), new Vector2(-160f, 106f)),
        // south district (phase 2)
        (new Vector2(-156f, -100f), new Vector2(-129f, -100f)), (new Vector2(-121f, -100f), new Vector2(-4f, -100f)),
        (new Vector2(4f, -100f), new Vector2(76f, -100f)), (new Vector2(84f, -100f), new Vector2(156f, -100f)),
        (new Vector2(160f, -96f), new Vector2(160f, -4f)), (new Vector2(-160f, -96f), new Vector2(-160f, -4f)),
        (new Vector2(80f, -96f), new Vector2(80f, -4f)), (new Vector2(-125f, -96f), new Vector2(-125f, -4f)),
        // highway ring (round 5): the Boulevard tunnel road joins it, so no road ends at the island's edge
        (new Vector2(296f, -241f), new Vector2(296f, -4f)), (new Vector2(296f, 4f), new Vector2(296f, 106f)), (new Vector2(296f, 114f), new Vector2(296f, 316f)),
        (new Vector2(-296f, -241f), new Vector2(-296f, -4f)), (new Vector2(-296f, 4f), new Vector2(-296f, 186f)), (new Vector2(-296f, 194f), new Vector2(-296f, 316f)),
        (new Vector2(-292f, -245f), new Vector2(292f, -245f)),
        (new Vector2(-292f, 320f), new Vector2(-129f, 320f)), (new Vector2(-121f, 320f), new Vector2(76f, 320f)), (new Vector2(84f, 320f), new Vector2(292f, 320f)),
        // roads added from the player's map sketch: Mill and Market Street on to the north ring, North Road west to the ring (bridge), Rue East to the ring
        (new Vector2(-125f, 194f), new Vector2(-125f, 316f)), (new Vector2(80f, 194f), new Vector2(80f, 316f)),
        (new Vector2(-292f, 190f), new Vector2(-164f, 190f)), (new Vector2(164f, 110f), new Vector2(292f, 110f)),
        // north district (round 5): Market and Mill Street run on through the town to a new North Road
        (new Vector2(80f, 4f), new Vector2(80f, 106f)), (new Vector2(80f, 114f), new Vector2(80f, 186f)),
        (new Vector2(-125f, 4f), new Vector2(-125f, 106f)), (new Vector2(-125f, 114f), new Vector2(-125f, 186f)),
        (new Vector2(160f, 114f), new Vector2(160f, 186f)), (new Vector2(-160f, 114f), new Vector2(-160f, 186f)),
        (new Vector2(-156f, 190f), new Vector2(-129f, 190f)), (new Vector2(-121f, 190f), new Vector2(76f, 190f)),
        (new Vector2(84f, 190f), new Vector2(156f, 190f)),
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
        Asphalt(roads, "Boulevard", new Vector2(-296f, 0f), new Vector2(296f, 0f));
        Asphalt(roads, "Highway East", new Vector2(296f, -245f), new Vector2(296f, 320f));
        Asphalt(roads, "Highway West", new Vector2(-296f, -245f), new Vector2(-296f, 320f));
        Asphalt(roads, "Highway South", new Vector2(-296f, -245f), new Vector2(296f, -245f));
        Asphalt(roads, "Highway North", new Vector2(-296f, 320f), new Vector2(296f, 320f));
        Asphalt(roads, "Rue East", new Vector2(18f, 110f), new Vector2(164f, 110f));
        Asphalt(roads, "Rue West", new Vector2(-164f, 110f), new Vector2(-18f, 110f));
        Asphalt(roads, "East Street", new Vector2(160f, -104f), new Vector2(160f, 114f));
        Asphalt(roads, "West Street", new Vector2(-160f, -104f), new Vector2(-160f, 114f));
        Asphalt(roads, "South Road", new Vector2(-164f, -100f), new Vector2(164f, -100f));
        Asphalt(roads, "Market Street", new Vector2(80f, -100f), new Vector2(80f, 0f));
        Asphalt(roads, "Mill Street", new Vector2(-125f, -100f), new Vector2(-125f, 0f));
        Asphalt(roads, "Market Street North", new Vector2(80f, 0f), new Vector2(80f, 320f));
        Asphalt(roads, "Mill Street North", new Vector2(-125f, 0f), new Vector2(-125f, 320f));
        Asphalt(roads, "East Street North", new Vector2(160f, 110f), new Vector2(160f, 194f));
        Asphalt(roads, "West Street North", new Vector2(-160f, 110f), new Vector2(-160f, 194f));
        Asphalt(roads, "North Road", new Vector2(-296f, 190f), new Vector2(164f, 190f));
        Asphalt(roads, "Rue East extension", new Vector2(164f, 110f), new Vector2(296f, 110f));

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
        PictoSign(r, "Roundabout sign", new Vector3(5.5f, 0f, 84f), Vector3.forward, "roundabout");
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
        // round 5: highway beyond the town (tunnel in the east), Avenue over the river
        Zone(z, 90, new Vector2(246f, 0f), new Vector2(92f, 10f));
        Zone(z, 90, new Vector2(-246f, 0f), new Vector2(92f, 10f));
        Zone(z, 90, new Vector2(296f, 38f), new Vector2(10f, 572f));       // highway ring
        Zone(z, 90, new Vector2(-296f, 38f), new Vector2(10f, 572f));
        Zone(z, 90, new Vector2(0f, -245f), new Vector2(584f, 10f));
        Zone(z, 90, new Vector2(0f, 320f), new Vector2(600f, 10f));
        Zone(z, 40, new Vector2(-125f, 255f), new Vector2(10f, 124f));      // Mill / Market Street on to the ring
        Zone(z, 30, new Vector2(80f, 255f), new Vector2(10f, 124f));
        Zone(z, 50, new Vector2(-230f, 190f), new Vector2(132f, 10f));      // North Road west (bridge)
        Zone(z, 50, new Vector2(230f, 110f), new Vector2(132f, 10f));       // Rue East extension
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
        // North district
        Zone(z, 30, new Vector2(80f, 55f), new Vector2(10f, 102f));     // Market Street north
        Zone(z, 30, new Vector2(80f, 150f), new Vector2(10f, 76f));
        Zone(z, 40, new Vector2(-125f, 55f), new Vector2(10f, 102f));   // Mill Street north
        Zone(z, 40, new Vector2(-125f, 150f), new Vector2(10f, 76f));
        Zone(z, 50, new Vector2(160f, 150f), new Vector2(10f, 76f));    // East / West Street north
        Zone(z, 50, new Vector2(-160f, 150f), new Vector2(10f, 76f));
        Zone(z, 50, new Vector2(0f, 190f), new Vector2(330f, 10f));     // North Road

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
            // North district
            (90, new Vector2(205f, -5.5f), Vector3.right), (90, new Vector2(-205f, 5.5f), Vector3.left),
            (50, new Vector2(-152f, 184.5f), Vector3.right), (50, new Vector2(152f, 195.5f), Vector3.left),
            (30, new Vector2(85.5f, 10f), Vector3.forward), (30, new Vector2(74.5f, 100f), Vector3.back),
            (40, new Vector2(-119.5f, 10f), Vector3.forward), (40, new Vector2(-130.5f, 100f), Vector3.back),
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

    /// <summary>
    /// A sign whose face is painted in code (HudStyle.SignMaterial: "crossing", "stop", "roundabout"):
    /// an alpha-clipped quad facing the traffic moving along <paramref name="travelDir"/>, a grey back
    /// of the same shape, on a pole.
    /// </summary>
    static Transform PictoSign(Transform parent, string signName, Vector3 pos, Vector3 travelDir, string face, float size = 0.85f)
    {
        var root = new GameObject(signName).transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(pos, Quaternion.LookRotation(travelDir));
        Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 1.2f, 0f), new Vector3(0.08f, 1.2f, 0.08f), "Pole", keepCollider: true);
        foreach (bool back in new[] { false, true })
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = back ? "Back" : "Face";
            q.transform.SetParent(root, false);
            q.transform.localPosition = new Vector3(0f, 2.6f, back ? -0.055f : -0.065f);
            q.transform.localRotation = back ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            q.transform.localScale = new Vector3(size, size, 1f);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.GetComponent<MeshRenderer>().sharedMaterial = Mats["Sign_" + face + (back ? "_back" : "")];
        }
        return root;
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
        HudStyle.Font(tmp, HudStyle.Bold);
        tmp.color = color;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.1f;
        tmp.fontSizeMax = 8f;
    }

    // ------------------------------------------------------------------ traffic lights

    static TrafficLight[] BuildTrafficLights()
    {
        var all = new List<TrafficLight>();
        all.AddRange(TrafficLightsAt(new Vector2(0f, 0f), "Traffic lights (crossroad 0,0)"));
        all.AddRange(TrafficLightsAt(new Vector2(80f, 110f), "Traffic lights (Market Street / Rue)"));   // round 5
        return all.ToArray();
    }

    static TrafficLight[] TrafficLightsAt(Vector2 c, string groupName)
    {
        Transform t = Group(groupName);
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
            TrafficLight light = TrafficLightPost(t, s.name, new Vector3(c.x + s.pole.x, 0f, c.y + s.pole.y), s.dir, s.offset);
            lights.Add(light);

            var linePos = new Vector3(c.x + s.lineCenter.x, 0f, c.y + s.lineCenter.y);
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
        // North district: Market and Mill Street give way at the Boulevard, Rue East / West and the North Road.
        foreach (float sx in new[] { 80f, -125f })
        {
            string n = sx > 0f ? "Market Street" : "Mill Street";
            StopSign(s, n + " south end", new Vector3(sx - LaneOffset, 0f, 5f), Vector3.back, new Vector3(sx - 5.5f, 0f, 6.5f));
            if (sx < 0f)       // Market Street / Rue East has traffic lights now
            {
                StopSign(s, n + " northbound at Rue", new Vector3(sx + LaneOffset, 0f, 105f), Vector3.forward, new Vector3(sx + 5.5f, 0f, 103.5f));
                StopSign(s, n + " southbound at Rue", new Vector3(sx - LaneOffset, 0f, 115f), Vector3.back, new Vector3(sx - 5.5f, 0f, 116.5f));
            }
            StopSign(s, n + " northbound at North Road", new Vector3(sx + LaneOffset, 0f, 185f), Vector3.forward, new Vector3(sx + 5.5f, 0f, 183.5f));
        }
    }

    static void StopSign(Transform parent, string where, Vector3 linePos, Vector3 travelDir, Vector3 signPos)
    {
        Transform g = new GameObject($"Stop {where}").transform;
        g.SetParent(parent, false);
        StopBar(g, linePos, travelDir);
        Transform stop = PictoSign(g, "STOP sign", signPos, travelDir, "stop");
        WorldText(stop, "STOP", new Vector3(0f, 2.6f, -0.085f), new Vector2(0.64f, 0.26f), Color.white);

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
        ZebraCrossing school = ZebraAt(more, "South Road school", new Vector3(40f, 0f, -100f), roadAlongZ: false);
        ZebraCrossing market = ZebraAt(more, "Market Street", new Vector3(80f, 0f, -50f), roadAlongZ: true);
        // Round 4: people cross at these too, and at two new crossings on the Boulevard
        ZebraWalker(more, school, new Vector3(40f, 0f, -100f), false, "b");
        ZebraWalker(more, market, new Vector3(80f, 0f, -50f), true, "g");
        Transform blvd = Group("Zebra crossings (Boulevard)");
        ZebraWalker(blvd, ZebraAt(blvd, "Boulevard west", new Vector3(-90f, 0f, 0f), roadAlongZ: false), new Vector3(-90f, 0f, 0f), false, "a");
        ZebraWalker(blvd, ZebraAt(blvd, "Boulevard east", new Vector3(120f, 0f, 0f), roadAlongZ: false), new Vector3(120f, 0f, 0f), false, "h");

        Transform z = Group("Zebra crossing");
        const float zc = -60f;
        ZebraCrossing crossing = ZebraAt(z, "Avenue", new Vector3(0f, 0f, zc), roadAlongZ: true);

        var sideA = new GameObject("Pavement west").transform;
        sideA.SetParent(z, false);
        sideA.position = new Vector3(-6.5f, 0f, zc);            // feet on the pavement
        var sideB = new GameObject("Pavement east").transform;
        sideB.SetParent(z, false);
        sideB.position = new Vector3(6.5f, 0f, zc);

        // Round 2: a real walking person (same model and walk as the town civilians), not a capsule.
        GameObject walker = TownArt.CivilianModel(TownArt.ZebraPedestrianKey, out float scale);
        walker.name = "Pedestrian";
        walker.transform.SetParent(z, false);
        walker.transform.SetPositionAndRotation(sideA.position, Quaternion.LookRotation(Vector3.right));
        var body = walker.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        var capsule = walker.AddComponent<CapsuleCollider>();       // what the car hits (unscaled size)
        capsule.center = new Vector3(0f, 0.9f / scale, 0f);
        capsule.height = 1.8f / scale;
        capsule.radius = 0.3f / scale;
        var ped = walker.AddComponent<Pedestrian>();
        SetF(ped, "walkSpeed", CivilianAnimation.WalkSpeed * scale);
        TownArt.AddCivilianAnimator(walker, scale, null, ped);
        Set(ped, "crossing", crossing);
        Set(ped, "sideA", sideA);
        Set(ped, "sideB", sideB);
    }

    /// <summary>Round 4: a person who waits and crosses at this zebra (off in tests unless asked).</summary>
    static void ZebraWalker(Transform parent, ZebraCrossing crossing, Vector3 center, bool roadAlongZ, string look)
    {
        Quaternion rot = roadAlongZ ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
        Vector3 across = rot * Vector3.right;
        var sideA = new GameObject("Pavement A").transform;
        sideA.SetParent(parent, false);
        sideA.position = center - across * 6.5f;
        var sideB = new GameObject("Pavement B").transform;
        sideB.SetParent(parent, false);
        sideB.position = center + across * 6.5f;
        GameObject walker = TownArt.CivilianModel(look, out float scale);
        walker.name = "Pedestrian";
        walker.transform.SetParent(parent, false);
        walker.transform.SetPositionAndRotation(sideA.position, Quaternion.LookRotation(across));
        var body = walker.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        var capsule = walker.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0f, 0.9f / scale, 0f);
        capsule.height = 1.8f / scale;
        capsule.radius = 0.3f / scale;
        var ped = walker.AddComponent<Pedestrian>();
        SetF(ped, "walkSpeed", CivilianAnimation.WalkSpeed * scale);
        SetB(ped, "extra", true);
        TownArt.AddCivilianAnimator(walker, scale, null, ped);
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
        // the blue pedestrian-crossing sign, on the kerb just before the stripes, for each direction
        PictoSign(parent, "Pedestrian crossing sign", center - along * 2.4f + right * 5.5f, along, "crossing");
        PictoSign(parent, "Pedestrian crossing sign", center + along * 2.4f - right * 5.5f, -along, "crossing");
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
        // North district (round 5): a row of blocks beyond the North Road
        Block(b, -195f, 200f, 195f, 270f);
        OuterBlocks(b);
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
        if (r.Overlaps(ParkArea)) return true;                           // the park
        foreach (Rect road in RoadRects) if (r.Overlaps(road)) return true;
        if (r.Overlaps(HillArea) || r.Overlaps(StationArea) || r.Overlaps(RiverRect)) return true;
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
                PlaceLamp(lamps, pools, basePos, toRoad);
            }
        }
        foreach (var (pos, dir) in ExtraLamps) { PlaceLamp(lamps, pools, pos, dir); n++; }
        pools.gameObject.SetActive(false);   // NightLights shows them after dark
        Debug.Log($"[TownBuilder] {n} street lamps.");
        return pools.gameObject;
    }

    /// <summary>Lamps placed by other builders (the parking lot): base position, direction the arm points.</summary>
    static readonly List<(Vector3 pos, Vector3 dir)> ExtraLamps = new List<(Vector3, Vector3)>();

    static void PlaceLamp(Transform lamps, Transform pools, Vector3 basePos, Vector3 toRoad)
    {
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
            lightGo.transform.localRotation = Quaternion.Euler(3f, 0f, 0f);       // dipped beam: reaches down the road, not just the bumper
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = 60f;
            l.spotAngle = 62f;
            l.innerSpotAngle = 34f;
            l.intensity = 14f;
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
        AddBrakeAudio(audioGo, rig.State, controller2, BrakeAudio.Kind.Car);

        return rig;
    }

    // ------------------------------------------------------------------ world life: day/night, civilians, graphics

    sealed class WorldRig
    {
        public DayNightCycle DayNight;
        public GraphicsQuality Graphics;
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

        // Post-processing: subtle bloom so lamps and windows glow. GraphicsQuality turns it off on Low.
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

        rig.Graphics = root.AddComponent<GraphicsQuality>();
        Set(rig.Graphics, "session", session);
        Set(rig.Graphics, "mainCamera", cam);
        Set(rig.Graphics, "sun", sun);
        Set(rig.Graphics, "volume", volume);

        // Civilians on the pavements (NavMesh baked from the walkways).
        var civRoot = new GameObject("Civilians");
        civRoot.transform.SetParent(root.transform, false);
        var spawner = civRoot.AddComponent<CivilianSpawner>();
        Set(spawner, "car", car.State);
        SetArray(spawner, "prefabs", TownArt.CivilianPrefabs(0));
        SetI(spawner, "count", 48);
        SetRect(spawner, "area", new Rect(-190f, -160f, 380f, 350f));

        // Step 4 (driving simulator): AI traffic on a lane network generated from the road segments.
        TrafficBuilder.Build(root.transform, Segments, car.State, rig.DayNight, zonesLayer, wheelsLayer, minimapLayer, 20);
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
        mapGo.transform.SetPositionAndRotation(new Vector3(0f, 300f, 40f), Quaternion.Euler(90f, 0f, 0f));
        rig.MapCamera = mapGo.AddComponent<Camera>();
        rig.MapCamera.orthographic = true;
        rig.MapCamera.orthographicSize = 235f;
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

    // Round 2 step 3: one layout where every element has its own zone (1920 x 1080 reference):
    //   top-left     exam status, controls card (folds away; F10)
    //   top-centre   fault message (only while there is one)
    //   top-right    minimap + satnav (MinimapBuilder)
    //   bottom-left  test readouts (small, dim)
    //   bottom-centre indicators + lights, vehicle / camera message above them
    //   bottom-right speed + speed-limit roundel
    // Every text sits on a dark rounded card, so it stays readable over the sky, the road or a dashboard.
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
        if (old != null)
        {
            // the scene's SpeedText lives inside the speed card after a build: take it out before the old HUD goes
            foreach (var t in old.GetComponentsInChildren<Transform>(true))
                if (t.name == "SpeedText") { t.SetParent(canvasGo.transform, false); break; }
            Object.DestroyImmediate(old.gameObject);
        }

        var hud = new GameObject(HudRootName, typeof(RectTransform));
        var hudRt = (RectTransform)hud.transform;
        hudRt.SetParent(canvasGo.transform, false);
        Stretch(hudRt);
        var widgetsGo = new GameObject("Widgets", typeof(RectTransform), typeof(CanvasGroup));
        var widgets = (RectTransform)widgetsGo.transform;
        widgets.SetParent(hudRt, false);
        Stretch(widgets);
        widgetsGo.GetComponent<CanvasGroup>().interactable = false;

        Vector2 TL = new Vector2(0f, 1f), TC = new Vector2(0.5f, 1f), BL = Vector2.zero, BC = new Vector2(0.5f, 0f), BR = new Vector2(1f, 0f);

        // ---- top-left: exam status and the controls card
        TextMeshProUGUI status = Card(widgets, "Exam status", TL, new Vector2(24f, -24f), new Vector2(460f, 56f), HudStyle.SemiBold, 26f,
                                      TextAlignmentOptions.MidlineLeft, "EXAM 00:00.0", fit: true, minW: 300f, maxW: 540f);

        var helpGo = new GameObject("Controls", typeof(RectTransform));
        var helpRt = (RectTransform)helpGo.transform;
        helpRt.SetParent(widgets, false);
        Place(helpRt, TL, TL, new Vector2(24f, -92f), new Vector2(540f, 380f));
        HudStyle.Panel(helpGo, HudStyle.PanelColor);
        TextMeshProUGUI helpText = Label(helpRt, "Help", Vector2.zero, Vector2.one, new Vector2(22f, 14f), new Vector2(-22f, -14f),
                                         HudStyle.Regular, 18f, TextAlignmentOptions.TopLeft, HudStyle.TextDim, HelpText());
        helpText.lineSpacing = 6f;
        TextMeshProUGUI helpFolded = Card(widgets, "Controls (folded)", TL, new Vector2(24f, -92f), new Vector2(230f, 44f), HudStyle.Regular, 19f,
                                          TextAlignmentOptions.MidlineLeft, "<color=#FFFFFF><b>F10</b></color>  Show controls", fit: true, minW: 120f, maxW: 400f);
        helpFolded.color = HudStyle.TextDim;
        GameObject foldedGo = helpFolded.transform.parent.gameObject;
        // on the HUD root, not on the card it switches off
        var helpPanel = hud.AddComponent<HelpPanel>();
        Set(helpPanel, "session", session);
        Set(helpPanel, "car", car.State);
        Set(helpPanel, "full", helpGo);
        Set(helpPanel, "collapsed", foldedGo);
        foldedGo.SetActive(false);

        // ---- top-centre: fault message, with a bar in the fault's colour
        TextMeshProUGUI toast = Card(widgets, "Fault toast", TC, new Vector2(0f, -24f), new Vector2(520f, 96f), HudStyle.Bold, 30f,
                                     TextAlignmentOptions.MidlineLeft, "", fit: true, minW: 420f, maxW: 760f, accent: true, sideMargin: 580f);
        AutoSize(toast, 16f);

        // ---- bottom-left: test readouts
        TextMeshProUGUI debug = Card(widgets, "Debug readouts", BL, new Vector2(24f, 24f), new Vector2(700f, 128f), HudStyle.Regular, 17f,
                                     TextAlignmentOptions.BottomLeft, "", fit: true, minW: 300f, maxW: 780f, centreGap: 206f);
        AutoSize(debug, 10f);
        debug.color = HudStyle.TextDim;

        // ---- bottom-centre: indicators and lights; vehicle / camera message above
        var clusterGo = new GameObject("Indicators", typeof(RectTransform));
        var cluster = (RectTransform)clusterGo.transform;
        cluster.SetParent(widgets, false);
        Place(cluster, BC, BC, new Vector2(0f, 24f), new Vector2(380f, 64f));
        HudStyle.Panel(clusterGo, HudStyle.PanelColor);
        Image left = Arrow(cluster, "Indicator left", new Vector2(-142f, 0f), false);
        Image right = Arrow(cluster, "Indicator right", new Vector2(142f, 0f), true);
        TextMeshProUGUI lightsLabel = Label(cluster, "Lights", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-90f, -22f), new Vector2(90f, 22f),
                                            HudStyle.SemiBold, 20f, TextAlignmentOptions.Center, Color.white, "LIGHTS OFF");
        lightsLabel.characterSpacing = 4f;
        TextMeshProUGUI vehicleName = Card(widgets, "Vehicle name", BC, new Vector2(0f, 172f), new Vector2(500f, 50f), HudStyle.SemiBold, 24f,
                                           TextAlignmentOptions.Center, "", fit: true, minW: 200f, maxW: 900f, sideMargin: 120f);
        AutoSize(vehicleName, 14f);

        // ---- bottom-right: speed and the speed-limit roundel
        var speedCardGo = new GameObject("Speed", typeof(RectTransform));
        var speedCard = (RectTransform)speedCardGo.transform;
        speedCard.SetParent(widgets, false);
        Place(speedCard, BR, BR, new Vector2(-24f, 24f), new Vector2(340f, 140f));
        HudStyle.Panel(speedCardGo, HudStyle.PanelColor);
        var roundelGo = new GameObject("Limit roundel", typeof(RectTransform), typeof(Image));
        var roundel = (RectTransform)roundelGo.transform;
        roundel.SetParent(speedCard, false);
        Place(roundel, new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(78f, 0f), new Vector2(108f, 108f));
        var disc = roundelGo.GetComponent<Image>();
        disc.sprite = HudStyle.DiscSprite;
        disc.color = Color.white;
        disc.raycastTarget = false;
        var ringGo = new GameObject("Ring", typeof(RectTransform), typeof(Image));
        var ringRt = (RectTransform)ringGo.transform;
        ringRt.SetParent(roundel, false);
        Stretch(ringRt);
        var ring = ringGo.GetComponent<Image>();
        ring.sprite = HudStyle.RingSprite;
        ring.color = new Color(0.85f, 0.08f, 0.10f);
        ring.raycastTarget = false;
        TextMeshProUGUI limit = Label(roundel, "Limit", Vector2.zero, Vector2.one, new Vector2(14f, 14f), new Vector2(-14f, -14f),
                                      HudStyle.Bold, 44f, TextAlignmentOptions.Center, new Color(0.08f, 0.08f, 0.08f), "50");
        limit.enableAutoSizing = true;
        limit.fontSizeMin = 20f;
        limit.fontSizeMax = 46f;

        // the scene's original speed text becomes the big number of the speed card
        GameObject speedGo = GameObject.Find("SpeedText");
        Require(speedGo, "GameObject 'SpeedText'");
        var speedText = speedGo.GetComponent<TextMeshProUGUI>();
        speedGo.transform.SetParent(speedCard, false);
        Place((RectTransform)speedGo.transform, Vector2.one, Vector2.one, new Vector2(-24f, -2f), new Vector2(190f, 100f));
        HudStyle.Font(speedText, HudStyle.Bold);
        speedText.fontSize = 86f;
        speedText.alignment = TextAlignmentOptions.TopRight;
        speedText.outlineWidth = 0f;
        speedText.color = Color.white;
        speedText.text = "0";
        Label(speedCard, "Unit", BR, BR, new Vector2(-150f, 10f), new Vector2(-24f, 40f), HudStyle.SemiBold, 22f,
              TextAlignmentOptions.BottomRight, HudStyle.TextDim, "km/h");
        var speed = GetOrAdd<SpeedDisplay>(canvasGo);
        Set(speed, "car", car.State);
        Set(speed, "label", speedText);

        // ---- end-of-exam report (on top of everything, hides the widgets)
        GameObject panel = BuildReportPanel(hudRt, out ReportTexts rt, out RawImage mapImage, out RectTransform markersRt);

        // ---- behaviours (on the HUD root)
        var limitDisplay = hud.AddComponent<SpeedLimitDisplay>();
        Set(limitDisplay, "limits", exam.SpeedLimits);
        Set(limitDisplay, "car", car.State);
        Set(limitDisplay, "label", limit);
        Set(limitDisplay, "speedReadout", speedText);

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
        Set(map, "image", mapImage);
        Set(map, "markerLayer", markersRt);

        var report = hud.AddComponent<ReportScreen>();
        Set(report, "runner", exam.Runner);
        Set(report, "fileWriter", exam.Writer);
        Set(report, "panel", panel);
        Set(report, "hudWidgets", widgetsGo.GetComponent<CanvasGroup>());
        Set(report, "verdictText", rt.Verdict);
        Set(report, "reasonText", rt.Reason);
        Set(report, "durationText", rt.Duration);
        Set(report, "minorText", rt.Minor);
        Set(report, "seriousText", rt.Serious);
        Set(report, "faultsText", rt.Faults);
        Set(report, "savedText", rt.Saved);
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
        Set(nameDisplay, "cameraFollow", Camera.main.GetComponent<CameraFollow>());

        BuildRearViews(hud, widgets, car, world, switcher, toast.transform.parent as RectTransform);

        MinimapBuilder.Build(widgets, car.State, world.Graphics, minimapLayer,
                             (1 << zonesLayer) | (1 << 5) | (1 << wheelsLayer));
        BuildGameSystems(hud, (RectTransform)canvasGo.transform, car, exam, session, world, status);
    }

    // ---- the reverse camera (middle of the screen while reversing) and the rear-view mirror
    // (top-centre strip in the driver's seat). RearViews switches them and owns their cameras.
    static void BuildRearViews(GameObject hud, RectTransform widgets, CarRig car, WorldRig world, VehicleSwitcher switcher, RectTransform toastCard)
    {
        Vector2 BC = new Vector2(0.5f, 0f), TC = new Vector2(0.5f, 1f);

        var revGo = new GameObject("Rear camera", typeof(RectTransform));
        var rev = (RectTransform)revGo.transform;
        rev.SetParent(widgets, false);
        Place(rev, BC, BC, new Vector2(0f, 236f), new Vector2(496f, 300f));
        HudStyle.Panel(revGo, HudStyle.PanelColor);
        var revImgGo = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
        var revImgRt = (RectTransform)revImgGo.transform;
        revImgRt.SetParent(rev, false);
        revImgRt.anchorMin = Vector2.zero;
        revImgRt.anchorMax = Vector2.one;
        revImgRt.offsetMin = new Vector2(8f, 8f);
        revImgRt.offsetMax = new Vector2(-8f, -8f);
        var revImg = revImgGo.GetComponent<RawImage>();
        revImg.raycastTarget = false;
        // guide lines: where the back of the vehicle will be (red close, yellow, green further)
        var lines = new System.Collections.Generic.List<Graphic>();
        void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            var go = new GameObject("Guide", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(revImgRt, false);
            Vector2 mid = (a + b) * 0.5f, d = b - a;
            Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), mid, new Vector2(d.magnitude, width));
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            var img = go.GetComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            lines.Add(img);
        }
        Color red = new Color(1f, 0.25f, 0.2f, 0.85f), amber = new Color(1f, 0.82f, 0.2f, 0.8f), green = new Color(0.35f, 1f, 0.45f, 0.75f);
        // the two sides, in three coloured lengths, narrowing into the distance
        Vector2[] L = { new Vector2(-190f, -157f), new Vector2(-160f, -80f), new Vector2(-132f, -10f), new Vector2(-108f, 50f) };
        Color[] band = { red, amber, green };
        for (int i = 0; i < 3; i++)
        {
            Line(L[i], L[i + 1], band[i], 5f);
            Line(new Vector2(-L[i].x, L[i].y), new Vector2(-L[i + 1].x, L[i + 1].y), band[i], 5f);
            Line(new Vector2(L[i + 1].x, L[i + 1].y), new Vector2(L[i + 1].x + 34f, L[i + 1].y), band[i], 4f);
            Line(new Vector2(-L[i + 1].x, L[i + 1].y), new Vector2(-L[i + 1].x - 34f, L[i + 1].y), band[i], 4f);
        }
        TextMeshProUGUI dist = Label(rev, "Rear distance", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(18f, -50f), new Vector2(-18f, -12f),
                                     HudStyle.Bold, 26f, TextAlignmentOptions.MidlineLeft, Color.white, "REAR CAMERA");
        dist.outlineWidth = 0.2f;
        dist.outlineColor = new Color32(0, 0, 0, 200);

        var mirGo = new GameObject("Mirror", typeof(RectTransform));
        var mir = (RectTransform)mirGo.transform;
        mir.SetParent(widgets, false);
        Place(mir, TC, TC, new Vector2(0f, -24f), new Vector2(500f, 140f));
        HudStyle.Panel(mirGo, new Color(0.02f, 0.02f, 0.03f, 0.95f));
        var mirImgGo = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
        var mirImgRt = (RectTransform)mirImgGo.transform;
        mirImgRt.SetParent(mir, false);
        mirImgRt.anchorMin = Vector2.zero;
        mirImgRt.anchorMax = Vector2.one;
        mirImgRt.offsetMin = new Vector2(10f, 10f);
        mirImgRt.offsetMax = new Vector2(-10f, -10f);
        var mirImg = mirImgGo.GetComponent<RawImage>();
        mirImg.raycastTarget = false;

        var beepGo = new GameObject("Parking beeper", typeof(AudioSource));
        beepGo.transform.SetParent(hud.transform, false);
        var beeper = beepGo.GetComponent<AudioSource>();
        beeper.playOnAwake = false;
        beeper.spatialBlend = 0f;
        beeper.volume = 0.55f;

        var views = hud.AddComponent<RearViews>();
        Set(views, "switcher", switcher);
        Set(views, "cameraFollow", Camera.main.GetComponent<CameraFollow>());
        Set(views, "body", car.Root.GetComponent<Rigidbody>());
        Set(views, "graphics", world.Graphics);
        Set(views, "reversePanel", revGo);
        Set(views, "reverseImage", revImg);
        Set(views, "distanceLabel", dist);
        var so = new SerializedObject(views);
        var arr = so.FindProperty("guideLines");
        arr.arraySize = lines.Count;
        for (int i = 0; i < lines.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = lines[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(views, "mirrorPanel", mirGo);
        Set(views, "mirrorImage", mirImg);
        Set(views, "toastCard", toastCard);
        Set(views, "beeper", beeper);
    }

    static string HelpText()
    {
        string K(string key) => $"<color=#FFFFFF><b>{key}</b></color>";
        string H(string title) => $"<color=#4DA8FF><size=82%><b>{title}</b></size></color>";
        const string col = "<pos=50%>";
        return
            H("DRIVE") + "\n" +
            $"{K("W / Z")}  accelerate{col}{K("S")}  brake / reverse\n" +
            $"{K("A-D / Q-D")}  steer{col}{K("Space")}  handbrake\n" +
            $"{K("X / C")}  indicators{col}{K("H")}  horn    {K("L")}  lights\n" +
            $"{K("V")}  vehicle (when stopped){col}{K("Tab")}  camera view\n" +
            $"{K("Right mouse")}  look around{col}{K("Esc")}  menu\n" +
            $"{K("N")}  radio{col}{K("F11")}  rain on / off\n" +
            $"{K("B")}  belt    {K("G")}  hazards{col}{K("K")}  wipers\n" +
            $"{K("E / Q")}  gear up / down{col}{K("L Shift")}  clutch (manual)\n" +
            H("EXAM") + "\n" +
            $"{K("Enter")}  finish{col}{K("R")}  restart\n" +
            $"Parking: reverse into the coned bay, stop, {K("Space")}\n" +
            H("TEST") + "\n" +
            $"{K("F1 / F2 / F3")}  30 / 144 / free fps{col}{K("F4")}  trip reset\n" +
            $"{K("1-9")}  teleport{col}{K("F5-F7")}  parking poses\n" +
            $"{K("F8")}  time +3 h{col}{K("F9")}  graphics auto / L / M / H\n" +
            $"{K("F10")}  hide this card";
    }

    struct ReportTexts
    {
        public TextMeshProUGUI Verdict, Reason, Duration, Minor, Serious, Faults, Saved;
    }

    /// <summary>
    /// The report screen: verdict, reason and three tiles on the left, the fault list under them
    /// (auto-sized so it always fits), a footer (restart key, saved file) at the bottom, the fault map
    /// on the right. Fixed zones: nothing can overlap whatever the number of faults or the path length.
    /// </summary>
    static GameObject BuildReportPanel(RectTransform hudRt, out ReportTexts t, out RawImage mapImage, out RectTransform markersRt)
    {
        var panel = new GameObject("Report panel", typeof(RectTransform), typeof(Image));
        var panelRt = (RectTransform)panel.transform;
        panelRt.SetParent(hudRt, false);
        Stretch(panelRt);
        panel.GetComponent<Image>().color = HudStyle.PanelSolid;

        var colGo = new GameObject("Result", typeof(RectTransform));
        var col = (RectTransform)colGo.transform;
        col.SetParent(panelRt, false);
        col.anchorMin = Vector2.zero;
        col.anchorMax = Vector2.one;
        col.offsetMin = new Vector2(72f, 40f);
        col.offsetMax = new Vector2(-(56f + 800f + 48f), -60f);          // stops 48 px before the map tile

        TextMeshProUGUI Top(string name, float y, float h, TMP_FontAsset face, float size, Color color, string text) =>
            Label(col, name, new Vector2(0f, 1f), Vector2.one, new Vector2(0f, y - h), new Vector2(0f, y), face, size,
                  TextAlignmentOptions.TopLeft, color, text);

        TextMeshProUGUI kicker = Top("Kicker", 0f, 32f, HudStyle.SemiBold, 22f, HudStyle.TextDim, "DRIVING PERMIT EXAM  ·  RESULT");
        kicker.characterSpacing = 6f;
        t.Verdict = Top("Verdict", -34f, 108f, HudStyle.Bold, 100f, HudStyle.Green, "PASSED");
        t.Reason = Top("Reason", -146f, 66f, HudStyle.Regular, 26f, Color.white, "");
        t.Reason.textWrappingMode = TextWrappingModes.Normal;
        t.Reason.enableAutoSizing = true;
        t.Reason.fontSizeMin = 16f;
        t.Reason.fontSizeMax = 26f;

        t.Duration = Tile(col, "Time", 0, "TIME", Color.white);
        t.Minor = Tile(col, "Minor", 1, "MINOR FAULTS", HudStyle.Amber);
        t.Serious = Tile(col, "Serious", 2, "SERIOUS FAULTS", HudStyle.Red);

        Top("Faults title", -346f, 32f, HudStyle.SemiBold, 22f, HudStyle.TextDim,
            "FAULTS  <size=80%><color=#8796A5>the number is the marker on the map</color></size>").characterSpacing = 2f;
        t.Faults = Label(col, "Faults", Vector2.zero, Vector2.one, new Vector2(0f, 78f), new Vector2(0f, -386f), HudStyle.Regular, 22f,
                         TextAlignmentOptions.TopLeft, Color.white, "");
        t.Faults.textWrappingMode = TextWrappingModes.Normal;
        t.Faults.overflowMode = TextOverflowModes.Ellipsis;
        t.Faults.enableAutoSizing = true;
        t.Faults.fontSizeMin = 12f;
        t.Faults.fontSizeMax = 22f;
        t.Faults.lineSpacing = 8f;

        // footer: restart key + saved file, one line each, never on top of the list
        var keyGo = new GameObject("Restart key", typeof(RectTransform));
        var keyRt = (RectTransform)keyGo.transform;
        keyRt.SetParent(col, false);
        Place(keyRt, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(176f, 46f));
        HudStyle.Panel(keyGo, new Color(1f, 1f, 1f, 0.12f));
        Label(keyRt, "Text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, HudStyle.SemiBold, 21f, TextAlignmentOptions.Center, Color.white,
              "<b>R</b>   Restart");
        t.Saved = Label(col, "Saved", Vector2.zero, new Vector2(1f, 0f), new Vector2(196f, 0f), new Vector2(0f, 46f), HudStyle.Regular, 17f,
                        TextAlignmentOptions.MidlineLeft, HudStyle.TextDim, "");
        t.Saved.textWrappingMode = TextWrappingModes.NoWrap;
        t.Saved.overflowMode = TextOverflowModes.Ellipsis;

        // fault map on the right, on its own tile
        var frameGo = new GameObject("Fault map frame", typeof(RectTransform));
        var frame = (RectTransform)frameGo.transform;
        frame.SetParent(panelRt, false);
        Place(frame, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-56f, -14f), new Vector2(800f, 860f));
        HudStyle.Panel(frameGo, HudStyle.TileColor);
        var mapGo = new GameObject("Fault map", typeof(RectTransform), typeof(RawImage));
        var mapRt = (RectTransform)mapGo.transform;
        mapRt.SetParent(frame, false);
        Place(mapRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(760f, 760f));
        mapImage = mapGo.GetComponent<RawImage>();
        mapImage.raycastTarget = false;
        var markersGo = new GameObject("Markers", typeof(RectTransform));
        markersRt = (RectTransform)markersGo.transform;
        markersRt.SetParent(mapRt, false);
        Stretch(markersRt);
        Label(frame, "Map title", new Vector2(0f, 1f), Vector2.one, new Vector2(24f, -64f), new Vector2(-24f, -14f), HudStyle.SemiBold, 22f,
              TextAlignmentOptions.MidlineLeft, HudStyle.TextDim,
              "FAULT MAP   <color=#FFC832>●</color> minor   <color=#FF5454>●</color> serious   <color=#8796A5><size=85%>north up</size></color>");
        panel.SetActive(false);
        return panel;
    }

    /// <summary>One of the three result tiles (value on top, caption under it).</summary>
    static TextMeshProUGUI Tile(RectTransform col, string name, int index, string caption, Color valueColor)
    {
        var go = new GameObject(name + " tile", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(col, false);
        Place(rt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(index * 236f, -226f), new Vector2(220f, 100f));
        HudStyle.Panel(go, HudStyle.TileColor);
        TextMeshProUGUI value = Label(rt, "Value", new Vector2(0f, 1f), Vector2.one, new Vector2(18f, -62f), new Vector2(-12f, -6f),
                                      HudStyle.Bold, 46f, TextAlignmentOptions.MidlineLeft, valueColor, "0");
        Label(rt, "Caption", Vector2.zero, new Vector2(1f, 0f), new Vector2(18f, 8f), new Vector2(-12f, 34f), HudStyle.SemiBold, 16f,
              TextAlignmentOptions.MidlineLeft, HudStyle.TextDim, caption).characterSpacing = 4f;
        return value;
    }

    /// <summary>
    /// A label on a dark rounded card. <paramref name="fit"/>: the card is as wide as its text and
    /// hidden while the text is empty (HudCard). <paramref name="accent"/>: a bar in the text colour.
    /// </summary>
    static TextMeshProUGUI Card(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, TMP_FontAsset face, float fontSize,
                                TextAlignmentOptions align, string text, bool fit, float minW, float maxW, bool accent = false,
                                float sideMargin = 0f, float centreGap = 0f)
    {
        var go = new GameObject(name + " card", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, anchor, anchor, pos, size);
        Image bg = HudStyle.Panel(go, HudStyle.PanelColor);
        const float padX = 22f, padY = 8f, bar = 8f;
        Image accentImg = null;
        if (accent)
        {
            var a = new GameObject("Accent", typeof(RectTransform), typeof(Image));
            var art = (RectTransform)a.transform;
            art.SetParent(rt, false);
            art.anchorMin = Vector2.zero;
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.offsetMin = new Vector2(0f, 0f);
            art.offsetMax = new Vector2(bar, 0f);
            accentImg = HudStyle.Panel(a, Color.white);
        }
        float lead = accent ? bar : 0f;
        TextMeshProUGUI label = Label(rt, name, Vector2.zero, Vector2.one, new Vector2(padX + lead, padY), new Vector2(-padX, -padY),
                                      face, fontSize, align, Color.white, text);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        var card = go.AddComponent<HudCard>();
        Set(card, "label", label);
        Set(card, "background", bg);
        if (accentImg != null) Set(card, "accent", accentImg);
        SetB(card, "fitWidth", fit);
        SetF(card, "minWidth", minW);
        SetF(card, "maxWidth", maxW);
        SetF(card, "sideMargin", sideMargin);
        SetF(card, "centreGap", centreGap);
        var so = new SerializedObject(card);
        so.FindProperty("padding").vector2Value = new Vector2(padX, padY);
        so.ApplyModifiedPropertiesWithoutUndo();
        return label;
    }

    static void AutoSize(TMP_Text t, float min)
    {
        t.enableAutoSizing = true;
        t.fontSizeMax = t.fontSize;
        t.fontSizeMin = min;
    }

    static Image Arrow(RectTransform parent, string name, Vector2 pos, bool mirror)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(56f, 44f));
        if (mirror) rt.localScale = new Vector3(-1f, 1f, 1f);
        var img = go.GetComponent<Image>();
        img.sprite = HudStyle.IndicatorSprite;
        img.preserveAspect = false;
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0.2f);
        return img;
    }

    /// <summary>A Barlow label stretched between two anchors with pixel offsets.</summary>
    static TextMeshProUGUI Label(RectTransform parent, string textName, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
                                 TMP_FontAsset face, float fontSize, TextAlignmentOptions align, Color color, string text)
    {
        var go = new GameObject(textName, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        var tmp = go.AddComponent<TextMeshProUGUI>();
        HudStyle.Font(tmp, face);
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = align;
        tmp.color = color;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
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

    static void SetB(Object target, string prop, bool value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(prop).boolValue = value;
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

    static void SetRect(Object target, string prop, Rect value)
    {
        var so = new SerializedObject(target);
        Prop(so, prop).rectValue = value;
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
