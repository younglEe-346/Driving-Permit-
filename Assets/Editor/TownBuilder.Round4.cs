using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Round 4: driver habits and road events.
///   * seatbelt, start check, shoulder check, headlights after dark (DriverChecks);
///   * the driver panel and hint line (DriverHud).
/// </summary>
public static partial class TownBuilder
{
    static void BuildRound4(GameObject gameGo, RectTransform canvasRt, CarRig car, ExamRig exam, WorldRig world)
    {
        // crash dents move the car body's vertices: the mesh must stay readable
        var carImporter = AssetImporter.GetAtPath("Assets/Models/Car/lowpoly_car.fbx") as ModelImporter;
        if (carImporter != null && !carImporter.isReadable) { carImporter.isReadable = true; carImporter.SaveAndReimport(); }

        var hudPanel = gameGo.AddComponent<DriverHud>();
        Set(hudPanel, "canvasRoot", canvasRt);
        Set(hudPanel, "font", HudStyle.SemiBold);
        Set(hudPanel, "panelSprite", HudStyle.PanelSprite);

        var checks = gameGo.AddComponent<DriverChecks>();
        Set(checks, "runner", exam.Runner);
        var faultMap = canvasRt.GetComponentInChildren<FaultMapView>(true);
        if (faultMap != null)
        {
            var replay = faultMap.gameObject.AddComponent<FaultReplay>();
            Set(replay, "runner", exam.Runner);
            Set(replay, "car", car.State);
            Set(replay, "switcher", car.Root.GetComponent<VehicleSwitcher>());
            Set(replay, "map", faultMap);
            Set(replay, "font", HudStyle.SemiBold);
        }
        Set(checks, "input", car.Input);
        Set(checks, "car", car.State);
        Set(checks, "sensor", car.Sensor);
        Set(checks, "headlights", car.Lights);
        Set(checks, "signals", car.Signals);
        Set(checks, "dayNight", world.DayNight);
        Set(checks, "cameraFollow", Camera.main.GetComponent<CameraFollow>());

        // ---- wipers, wheel pedals
        var wipers = gameGo.AddComponent<Wipers>();
        Set(wipers, "input", car.Input);
        Set(wipers, "cameraFollow", Camera.main.GetComponent<CameraFollow>());
        Set(wipers, "switcher", car.Root.GetComponent<VehicleSwitcher>());
        Set(wipers, "weather", gameGo.GetComponent<WeatherSystem>());
        Set(wipers, "canvasRoot", canvasRt);
        Set(wipers, "bladeMaterial", Mats["Black"]);
        gameGo.AddComponent<PedalSetup>();

        // ---- the test ground: hill start and parallel park
        BuildTestGround(car, exam);

        // ---- crash damage
        var damage = gameGo.AddComponent<CarDamage>();
        Set(damage, "collisions", car.Collisions);
        Set(damage, "switcher", car.Root.GetComponent<VehicleSwitcher>());
        Set(damage, "body", car.Body);
        Set(damage, "smokeMaterial", SmokeMaterial());
        Set(damage, "fuel", car.Root.GetComponent<FuelSystem>());
        // ---- flat tyres
        var breakdowns = gameGo.AddComponent<Breakdowns>();
        Set(breakdowns, "runner", exam.Runner);
        Set(breakdowns, "car", car.State);
        Set(breakdowns, "body", car.Body);
        Set(breakdowns, "switcher", car.Root.GetComponent<VehicleSwitcher>());
        Set(breakdowns, "signals", car.Signals);

        // ---- speed cameras and the police (free drive)
        Transform cams = Group("Speed cameras");
        foreach (var (pos, face) in new[]
        {
            (new Vector3(-70f, 0f, 6.6f), 90f),      // Boulevard, north pavement
            (new Vector3(118f, 0f, -6.6f), -90f),    // Boulevard east, south pavement
            (new Vector3(6.6f, 0f, 45f), 0f),        // Avenue north
            (new Vector3(-20f, 0f, -106.6f), 90f),   // South Road
        })
            SpeedCameraAt(cams, pos, face, car, exam);
        var network = Object.FindFirstObjectByType<TrafficNetwork>();
        if (network != null)
        {
            AICar police = TrafficBuilder.MakePolicePrefab(zonesLayer, wheelsLayer, minimapLayer);
            var pgo = new GameObject("Police dispatcher");
            pgo.transform.SetParent(network.transform, false);
            var pd = pgo.AddComponent<PoliceDispatcher>();
            Set(pd, "network", network);
            Set(pd, "prefab", police);
            Set(pd, "player", car.State);
            Set(pd, "runner", exam.Runner);
            Set(pd, "limits", exam.SpeedLimits);

            // ---- a child runs out after a ball now and then
            var dash = gameGo.AddComponent<ChildDash>();
            Set(dash, "network", network);
            Set(dash, "player", car.State);
            Set(dash, "runner", exam.Runner);
            Set(dash, "childPrefab", ChildTemplate(town));
        }
    }

    static void SpeedCameraAt(Transform parent, Vector3 pos, float yaw, CarRig car, ExamRig exam)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 fwd = rot * Vector3.forward;
        Prim(PrimitiveType.Cylinder, "Speed camera pole", parent, pos + Vector3.up * 1.6f, new Vector3(0.14f, 1.6f, 0.14f), "Pole");
        GameObject box = Prim(PrimitiveType.Cube, "Speed camera", parent, pos + Vector3.up * 3.35f, new Vector3(0.5f, 0.55f, 0.7f), "Black", rot: rot);
        Prim(PrimitiveType.Cube, "Speed camera stripe", parent, pos + Vector3.up * 3.0f, new Vector3(0.52f, 0.1f, 0.72f), "AmberOn", rot: rot);
        Prim(PrimitiveType.Cylinder, "Speed camera lens", parent, pos + Vector3.up * 3.38f - fwd * 0.36f, new Vector3(0.22f, 0.03f, 0.22f), "Glass",
             rot: rot * Quaternion.Euler(90f, 0f, 0f));
        var lightGo = new GameObject("Flash");
        lightGo.transform.SetParent(box.transform, false);
        lightGo.transform.position = pos + Vector3.up * 3.3f - fwd * 0.6f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 14f;
        l.intensity = 10f;
        l.shadows = LightShadows.None;
        var cam = box.AddComponent<SpeedCamera>();
        Set(cam, "car", car.State);
        Set(cam, "limits", exam.SpeedLimits);
        Set(cam, "runner", exam.Runner);
        Set(cam, "flashLight", l);
    }

    /// <summary>An inactive child (a town civilian model, child sized) that ChildDash copies.</summary>
    static GameObject ChildTemplate(Transform parent)
    {
        GameObject kid = TownArt.CivilianModel("c", out float scale);
        kid.name = "Child (template)";
        kid.transform.SetParent(parent, false);
        kid.transform.localScale *= 0.62f;
        scale *= 0.62f;
        var body = kid.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        var capsule = kid.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0f, 0.6f / scale, 0f);
        capsule.height = 1.2f / scale;
        capsule.radius = 0.28f / scale;
        kid.AddComponent<RunningChild>();
        var anim = TownArt.AddCivilianAnimator(kid, scale, null, null);
        SetB(anim, "external", true);
        kid.SetActive(false);
        return kid;
    }

    static Material SmokeMaterial()
    {
        const string path = "Assets/Generated/Smoke.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        mat = new Material(sh) { name = "Smoke" };
        mat.SetFloat("_Surface", 1f);                 // transparent
        mat.SetFloat("_Blend", 0f);                   // alpha
        mat.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f, 0.6f));
        mat.SetTexture("_BaseMap", SoftDot());
        mat.renderQueue = 3000;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static Texture2D SoftDot()
    {
        const string path = "Assets/Generated/SoftDot.asset";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex != null) return tex;
        tex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
        {
            float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
            float a = Mathf.Clamp01(1f - d);
            tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
        }
        tex.Apply();
        AssetDatabase.CreateAsset(tex, path);
        return tex;
    }

    // ------------------------------------------------------------------ test ground (hill + parallel park)

    const float HillZ = -186f, KerbZ = -207.6f;

    /// <summary>
    /// South of the Avenue's end: an asphalt pad with a hill (10 % up, a flat top, 10 % down,
    /// guard rails, a stop line half way up) and a kerb with two parked cars and a gap for the
    /// parallel park (cones on the kerb side). Off the traffic network: the AI never goes there.
    /// </summary>
    static void BuildTestGround(CarRig car, ExamRig exam)
    {
        Transform g = Group("Test ground (hill start, parallel park)");
        Prim(PrimitiveType.Cube, "Pad", g, new Vector3(0f, 0.011f, -194f), new Vector3(84f, 0.02f, 52f), "Asphalt");
        Prim(PrimitiveType.Cube, "Pad entrance", g, new Vector3(0f, 0.011f, -164f), new Vector3(RoadWidth, 0.02f, 9f), "Asphalt");
        Prim(PrimitiveType.Cube, "Entrance line", g, new Vector3(0f, LineY, -168.2f), new Vector3(RoadWidth, 0.02f, 0.3f), "Line");
        // low kerb round the pad
        Prim(PrimitiveType.Cube, "Pad kerb", g, new Vector3(0f, 0.08f, -220.1f), new Vector3(84f, 0.16f, 0.25f), "Kerb", keepCollider: true);
        Prim(PrimitiveType.Cube, "Pad kerb", g, new Vector3(-42.1f, 0.08f, -194f), new Vector3(0.25f, 0.16f, 52f), "Kerb", keepCollider: true);
        Prim(PrimitiveType.Cube, "Pad kerb", g, new Vector3(42.1f, 0.08f, -194f), new Vector3(0.25f, 0.16f, 52f), "Kerb", keepCollider: true);

        // ---- the hill: up from x -30 to -18, top to -12, down to 0
        const float rise = 1.2f, run = 12f, width = 5f, thick = 0.4f;
        float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
        float slopeLen = Mathf.Sqrt(rise * rise + run * run);
        float cy = rise * 0.5f - thick * 0.5f / Mathf.Cos(angle * Mathf.Deg2Rad);
        Prim(PrimitiveType.Cube, "Hill up", g, new Vector3(-24f, cy, HillZ), new Vector3(slopeLen + 0.1f, thick, width), "Asphalt", keepCollider: true, rot: Quaternion.Euler(0f, 0f, angle));
        Prim(PrimitiveType.Cube, "Hill top", g, new Vector3(-15f, rise - thick * 0.5f, HillZ), new Vector3(6.1f, thick, width), "Asphalt", keepCollider: true);
        Prim(PrimitiveType.Cube, "Hill down", g, new Vector3(-6f, cy, HillZ), new Vector3(slopeLen + 0.1f, thick, width), "Asphalt", keepCollider: true, rot: Quaternion.Euler(0f, 0f, -angle));
        // side walls under the hill and rails on top
        foreach (float side in new[] { -1f, 1f })
        {
            float z = HillZ + side * (width * 0.5f + 0.1f);
            Prim(PrimitiveType.Cube, "Hill rail", g, new Vector3(-15f, rise + 0.45f, z), new Vector3(30f, 0.12f, 0.1f), "Pole", keepCollider: true);
            for (float x = -29f; x <= -1f; x += 4f)
            {
                float h = x < -18f ? (x + 30f) / run * rise : x > -12f ? (0f - x) / run * rise : rise;
                Prim(PrimitiveType.Cube, "Hill rail post", g, new Vector3(x, h * 0.5f + 0.25f, z), new Vector3(0.1f, h + 0.5f, 0.1f), "Pole");
            }
        }
        // stop line half way up (7 m along the slope) and a STOP-style sign
        float lineX = -30f + 7f, lineY = (7f / run) * rise + 0.02f;
        Prim(PrimitiveType.Cube, "Hill stop line", g, new Vector3(lineX, lineY, HillZ), new Vector3(0.35f, 0.02f, width - 0.2f), "Line", rot: Quaternion.Euler(0f, 0f, angle));
        PictoSign(g, "Hill start sign", new Vector3(lineX + 0.5f, 0f, HillZ - width * 0.5f - 1f), Vector3.left, "stop");

        // ---- parallel park: kerb along the south side, two parked cars, a 6.6 m gap
        Prim(PrimitiveType.Cube, "Parallel kerb", g, new Vector3(20f, 0.08f, KerbZ), new Vector3(36f, 0.16f, 0.25f), "Kerb", keepCollider: true);
        Prim(PrimitiveType.Cube, "Parallel pavement", g, new Vector3(20f, 0.09f, KerbZ - 1.4f), new Vector3(36f, 0.16f, 2.5f), "Sidewalk", keepCollider: true);
        const float bayX = 17.2f, bayLen = 6.6f, bayZ = -206.3f;
        // the two parked cars: the town's low-poly car (as in the car park), facing the traffic's way
        var carModel = AssetDatabase.LoadAssetAtPath<GameObject>(CarModelPath);
        Require(carModel, CarModelPath);
        string[] paintNames = { "Silver", "Red" };
        for (int i = 0; i < 2; i++)
        {
            float cx = bayX + (i == 0 ? -1f : 1f) * (bayLen * 0.5f + 2.3f);
            var paint = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Generated/Traffic/CarPaint_{paintNames[i]}.mat");
            ParkedCar(g, carModel, paint, new Vector3(cx, 0f, bayZ), Vector3.right, new System.Random(3));
            Transform parked = g.GetChild(g.childCount - 1);
            parked.SetPositionAndRotation(new Vector3(cx, 0.6f, bayZ), Quaternion.Euler(0f, 90f, 0f));
        }
        foreach (float sx in new[] { -1f, 1f })
        {
            var cone = Prim(PrimitiveType.Cylinder, "Cone", g, new Vector3(bayX + sx * (bayLen * 0.5f - 0.2f), 0.35f, KerbZ + 0.5f), new Vector3(0.35f, 0.35f, 0.35f), "Cone", keepCollider: true);
            cone.AddComponent<Cone>();
        }
        // bay end marks on the road
        foreach (float sx in new[] { -1f, 1f })
            Prim(PrimitiveType.Cube, "Bay mark", g, new Vector3(bayX + sx * bayLen * 0.5f, LineY, bayZ), new Vector3(0.12f, 0.02f, 2.4f), "Line");

        var tg = g.gameObject.AddComponent<TestGround>();
        Set(tg, "runner", exam.Runner);
        Set(tg, "car", car.State);
        Set(tg, "input", car.Input);
        Set(tg, "collisions", car.Collisions);
    }
}

