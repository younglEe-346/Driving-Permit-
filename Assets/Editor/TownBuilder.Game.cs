using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Round 3: the game around the exam.
///   * menu (start and Esc), game modes (exam, free drive, missions), stars and records;
///   * a fuel station in the car park (free drive), rain, the radio and the examiner's voice;
///   * a beam that marks a mission's destination.
/// The audio was made offline on this machine: music by a small Python synth, the voice by the
/// Windows speech voice (Assets/Audio/Radio, Assets/Audio/Voice).
/// </summary>
public static partial class TownBuilder
{
    const string VoiceFolder = "Assets/Audio/Voice";
    const string RadioFolder = "Assets/Audio/Radio";

    static void BuildGameSystems(GameObject hud, RectTransform canvasRt, CarRig car, ExamRig exam, SessionInput session,
                                 WorldRig world, TextMeshProUGUI statusLabel)
    {
        var flow = Object.FindFirstObjectByType<ExamFlow>();
        var navigator = Object.FindFirstObjectByType<RouteNavigator>();
        var switcher = car.Root.GetComponent<VehicleSwitcher>();
        var examStatus = hud.GetComponent<ExamStatusDisplay>();
        Transform satnav = hud.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Satnav");
        var gameGo = new GameObject("Game");
        gameGo.transform.SetParent(hud.transform, false);

        // ---- fuel station + fuel
        Collider pumpArea = BuildFuelStation();
        foreach (FuelSystem old in car.Root.GetComponents<FuelSystem>()) Object.DestroyImmediate(old);   // the car is kept between rebuilds
        var fuel = car.Root.AddComponent<FuelSystem>();
        Set(fuel, "switcher", switcher);
        Set(fuel, "car", car.State);
        Set(fuel, "pumpArea", pumpArea);
        SetArray(fuel, "extraPumpAreas", new Object[] { pumpArea2 });
        fuel.enabled = false;

        // ---- mission marker: a tall soft beam, seen from far away
        var marker = Prim(PrimitiveType.Cylinder, "Mission marker", town, Vector3.zero, new Vector3(5f, 30f, 5f), "MissionBeam");
        marker.transform.position = new Vector3(0f, 30f, 0f);
        marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        marker.SetActive(false);

        // ---- modes
        var director = gameGo.AddComponent<ModeDirector>();
        Set(director, "runner", exam.Runner);
        Set(director, "flow", flow);
        Set(director, "car", car.State);
        Set(director, "body", car.Body);
        Set(director, "switcher", switcher);
        Set(director, "navigator", navigator);
        if (satnav != null) Set(director, "satnav", satnav.gameObject);
        Set(director, "examStatus", examStatus);
        Set(director, "statusLabel", statusLabel);
        Set(director, "marker", marker);
        Set(director, "fuel", fuel);
        Set(director, "parking", exam.Parking);

        // ---- radio
        var radioGo = new GameObject("Radio", typeof(AudioSource));
        radioGo.transform.SetParent(gameGo.transform, false);
        var radio = radioGo.AddComponent<RadioPlayer>();
        Set(radio, "session", session);
        SetArray(radio, "stations", new Object[]
        {
            Require(AssetDatabase.LoadAssetAtPath<AudioClip>($"{RadioFolder}/radio_city_fm.wav"), "radio_city_fm.wav"),
            Require(AssetDatabase.LoadAssetAtPath<AudioClip>($"{RadioFolder}/radio_chill_wave.wav"), "radio_chill_wave.wav"),
        });
        Set(radio, "nameDisplay", hud.GetComponent<VehicleNameDisplay>());

        // ---- examiner voice
        var voiceGo = new GameObject("Examiner voice", typeof(AudioSource));
        voiceGo.transform.SetParent(gameGo.transform, false);
        var voice = voiceGo.AddComponent<ExaminerVoice>();
        Set(voice, "runner", exam.Runner);
        Set(voice, "navigator", navigator);
        Set(voice, "fuel", fuel);
        Set(voice, "radio", radio);
        string[] guids = AssetDatabase.FindAssets("voice_ t:AudioClip", new[] { VoiceFolder });
        var clips = guids.Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g)))
                         .Where(c => c != null).OrderBy(c => c.name).ToArray();
        if (clips.Length == 0) throw new System.Exception("No voice clips in " + VoiceFolder);
        var so = new SerializedObject(voice);
        var keys = so.FindProperty("keys");
        var cl = so.FindProperty("clips");
        keys.arraySize = clips.Length;
        cl.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++)
        {
            keys.GetArrayElementAtIndex(i).stringValue = clips[i].name.Substring("voice_".Length);
            cl.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---- ambulance now and then (exam and free drive)
        var network = Object.FindFirstObjectByType<TrafficNetwork>();
        if (network != null)
        {
            AICar ambulance = TrafficBuilder.MakeAmbulancePrefab(zonesLayer, wheelsLayer, minimapLayer);
            var dispatchGo = new GameObject("Ambulance dispatcher");
            dispatchGo.transform.SetParent(network.transform, false);
            var dispatch = dispatchGo.AddComponent<AmbulanceDispatcher>();
            Set(dispatch, "network", network);
            Set(dispatch, "prefab", ambulance);
            Set(dispatch, "player", car.State);
            Set(dispatch, "runner", exam.Runner);
            Set(dispatch, "voice", voice);
        }

        // ---- weather
        var weather = gameGo.AddComponent<WeatherSystem>();
        Set(weather, "session", session);
        Set(weather, "dayNight", world.DayNight);
        Set(weather, "follow", Camera.main.transform);
        Set(weather, "dropMaterial", RainMaterial());
        SetArray(weather, "wetMaterials", new Object[] { Mats["Asphalt"] });
        Set(weather, "vehicleRoot", car.Root.transform);
        Set(weather, "graphics", world.Graphics);

        // ---- menu (on top of everything)
        var menu = gameGo.AddComponent<GameMenu>();
        Set(menu, "session", session);
        Set(menu, "graphics", world.Graphics);
        Set(menu, "canvasRoot", canvasRt);
        Set(menu, "regular", HudStyle.SemiBold);
        Set(menu, "bold", HudStyle.Bold);
        Set(menu, "panelSprite", HudStyle.PanelSprite);
        Set(menu, "radio", radio);
        Set(menu, "weather", weather);

        BuildRound4(gameGo, canvasRt, car, exam, world);
    }

    static T Require<T>(T asset, string what) where T : Object
    {
        if (asset == null) throw new System.Exception("Missing asset: " + what);
        return asset;
    }

    static Material MissionBeamMaterial()
    {
        string path = $"{MatFolder}/MissionBeam.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetColor("_BaseColor", new Color(0.3f, 0.75f, 1f, 0.28f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material RainMaterial()
    {
        string path = $"{MatFolder}/RainDrop.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetColor("_BaseColor", new Color(0.78f, 0.84f, 0.95f, 0.5f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>
    /// A small fuel station at the east end of the car park aisle: a kerbed island with two pumps
    /// under a canopy. Stop next to a pump to fill up (the trigger box around the island).
    /// </summary>
    static Collider BuildFuelStation()
    {
        Transform p = new GameObject("Fuel station").transform;
        p.SetParent(parkingLot != null ? parkingLot : town, false);
        Vector3 c = new Vector3(-66f, 0f, -21f);
        Prim(PrimitiveType.Cube, "Island", p, c + new Vector3(0f, 0.075f, 0f), new Vector3(6.5f, 0.15f, 1.3f), "Kerb", keepCollider: true);
        foreach (float dx in new[] { -1.8f, 1.8f })
        {
            GameObject pump = Prim(PrimitiveType.Cube, "Pump", p, c + new Vector3(dx, 0.95f, 0f), new Vector3(0.75f, 1.6f, 0.5f), "Line", keepCollider: true);
            Prim(PrimitiveType.Cube, "Pump band", pump.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.02f, 0.18f, 1.04f), "SignBlue");
            Prim(PrimitiveType.Cube, "Pump screen", pump.transform, new Vector3(0f, 0.1f, 0.52f), new Vector3(0.6f, 0.12f, 0.04f), "Glass");
            Prim(PrimitiveType.Cube, "Pump screen", pump.transform, new Vector3(0f, 0.1f, -0.52f), new Vector3(0.6f, 0.12f, 0.04f), "Glass");
            Prim(PrimitiveType.Cube, "Hose", p, c + new Vector3(dx + 0.42f, 0.9f, 0f), new Vector3(0.06f, 0.9f, 0.06f), "Pole");
        }
        foreach (float dx in new[] { -3f, 3f })
            Prim(PrimitiveType.Cube, "Canopy post", p, c + new Vector3(dx, 2.3f, 0f), new Vector3(0.3f, 4.3f, 0.3f), "Pole", keepCollider: true);
        Prim(PrimitiveType.Cube, "Canopy", p, c + new Vector3(0f, 4.55f, 0f), new Vector3(10f, 0.3f, 8f), "Line");
        Prim(PrimitiveType.Cube, "Canopy band", p, c + new Vector3(0f, 4.55f, 0f), new Vector3(10.06f, 0.18f, 8.06f), "SignBlue");
        // the pump area: both sides of the island
        var area = new GameObject("Pump area").AddComponent<BoxCollider>();
        area.transform.SetParent(p, false);
        area.transform.position = c + new Vector3(0f, 1f, 0f);
        area.size = new Vector3(9f, 3f, 9f);
        area.isTrigger = true;
        area.gameObject.layer = zonesLayer;
        return area;
    }
}
