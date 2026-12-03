using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Step 5 of the driving simulator: the truck and the motorcycle the player can drive (key V).
/// They are "kits" under the one player object "Car" (see VehicleSwitcher): the Rigidbody, input,
/// CarState, road sensor, collision reporter, indicators, headlight switch and horn are shared, so
/// the exam, HUD, minimap, camera and AI traffic work the same whatever is driven.
///   Truck kit      : Blender model, 4 WheelColliders, CarController (heavy tuning), anti-roll bars,
///                    lamps, diesel sound.            Mass 4500 kg.
///   Motorcycle kit : Blender model + rider, 2 WheelColliders, BikeController (upright stabiliser,
///                    visual lean, steering head with rake), lamps, twin-cylinder sound. Mass 250 kg.
/// Models: Tools/blender_build_vehicles.py -> Assets/Models/Vehicles (one palette texture).
/// </summary>
public static partial class TownBuilder
{
    const string VehicleFolder = "Assets/Models/Vehicles";
    const string TruckFbx = VehicleFolder + "/lowpoly_truck.fbx";
    const string BikeFbx = VehicleFolder + "/lowpoly_bike.fbx";
    const string VehiclePalettePath = VehicleFolder + "/vehicles_palette.png";
    const string VehicleMaterialPath = VehicleFolder + "/VehiclesPalette.mat";
    const string TruckKitName = "Truck kit (generated)";
    const string BikeKitName = "Motorcycle kit (generated)";

    // Model geometry (vehicle space, metres; ground at y = -0.6 under the root). Must match the Blender script.
    static readonly Vector3 BikeHead = new Vector3(0f, 0.42f, 0.56f);
    static readonly Vector3 BikeFrontAxle = new Vector3(0f, -0.28f, 0.72f);

    // Camera eye points and cockpit axes (vehicle space). Must match the cockpits in
    // Tools/blender_build_car.py (EYE, WHEEL_TILT) and Tools/blender_build_vehicles.py (TR_EYE...).
    static readonly Vector3 CarDriverEye = new Vector3(-0.38f, 0.73f, -0.32f);
    static readonly Vector3 CarFrontEye = new Vector3(0f, 0.78f, 0.62f);
    static readonly Vector3 CarWheelAxis = new Vector3(0f, Mathf.Sin(22f * Mathf.Deg2Rad), -Mathf.Cos(22f * Mathf.Deg2Rad));
    static readonly Vector3 TruckDriverEye = new Vector3(-0.55f, 1.95f, 2.25f);
    static readonly Vector3 TruckFrontEye = new Vector3(0f, 1.15f, 3.48f);
    static readonly Vector3 TruckWheelAxis = new Vector3(0f, Mathf.Sin(35f * Mathf.Deg2Rad), -Mathf.Cos(35f * Mathf.Deg2Rad));
    static readonly Vector3 BikeDriverEye = new Vector3(0f, 0.92f, 0.0f);
    static readonly Vector3 BikeFrontEye = new Vector3(0f, 0.70f, 0.84f);

    sealed class KitSpec
    {
        public string Name;
        public GameObject[] Objects = new GameObject[0];
        public Behaviour[] Behaviours = new Behaviour[0];
        public VehicleDrive Drive;
        public VehicleStability Stability;
        public TyreAudio Tyres;
        public float Mass;
        public Light[] Lamps;
        public GameObject[] Lenses;
        public Vector3 CameraOffset;
        public float CameraLook;
        public Transform DriverEye;
        public Transform FrontEye;
        public float DriverRoll = 1f;
        public float DriverFov = 68f;
        public GameObject[] HideInDriverView = new GameObject[0];
        public GameObject[] Cockpit = new GameObject[0];
    }

    static VehicleSwitcher SetupVehicles(CarRig car, SessionInput session)
    {
        Transform ct = car.Root.transform;
        foreach (string n in new[] { TruckKitName, BikeKitName })
        {
            Transform old = ct.Find(n);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        ConfigureVehicleImports();
        Material palette = VehiclePaletteMaterial();

        KitSpec carKit = CarKit(car);
        KitSpec truckKit = BuildTruckKit(car, palette);
        KitSpec bikeKit = BuildBikeKit(car, palette);

        var switcher = GetOrAdd<VehicleSwitcher>(car.Root);
        var so = new SerializedObject(switcher);
        SerializedProperty kits = Prop(so, "kits");
        KitSpec[] specs = { carKit, truckKit, bikeKit };
        kits.arraySize = specs.Length;
        for (int i = 0; i < specs.Length; i++) WriteKit(kits.GetArrayElementAtIndex(i), specs[i]);
        Prop(so, "startKit").intValue = 0;
        Prop(so, "session").objectReferenceValue = session;
        Prop(so, "car").objectReferenceValue = car.State;
        Prop(so, "headlights").objectReferenceValue = car.Lights;
        GameObject camGo = GameObject.Find("Main Camera");
        Require(camGo, "GameObject 'Main Camera'");
        Prop(so, "cameraFollow").objectReferenceValue = camGo.GetComponent<CameraFollow>();
        so.ApplyModifiedPropertiesWithoutUndo();
        Set(camGo.GetComponent<CameraFollow>(), "session", session);

        // The scene starts in the car: the other kits are saved switched off.
        truckKit.Objects[0].SetActive(false);
        bikeKit.Objects[0].SetActive(false);
        return switcher;
    }

    static void WriteKit(SerializedProperty p, KitSpec k)
    {
        p.FindPropertyRelative("name").stringValue = k.Name;
        WriteArray(p.FindPropertyRelative("objects"), k.Objects);
        WriteArray(p.FindPropertyRelative("behaviours"), k.Behaviours);
        p.FindPropertyRelative("drive").objectReferenceValue = k.Drive;
        p.FindPropertyRelative("stability").objectReferenceValue = k.Stability;
        p.FindPropertyRelative("tyres").objectReferenceValue = k.Tyres;
        p.FindPropertyRelative("mass").floatValue = k.Mass;
        WriteArray(p.FindPropertyRelative("headlamps"), k.Lamps);
        WriteArray(p.FindPropertyRelative("headlampLenses"), k.Lenses);
        p.FindPropertyRelative("cameraOffset").vector3Value = k.CameraOffset;
        p.FindPropertyRelative("cameraLookHeight").floatValue = k.CameraLook;
        p.FindPropertyRelative("driverEye").objectReferenceValue = k.DriverEye;
        p.FindPropertyRelative("frontEye").objectReferenceValue = k.FrontEye;
        p.FindPropertyRelative("driverRoll").floatValue = k.DriverRoll;
        p.FindPropertyRelative("driverFov").floatValue = k.DriverFov;
        WriteArray(p.FindPropertyRelative("hideInDriverView"), k.HideInDriverView);
        WriteArray(p.FindPropertyRelative("cockpit"), k.Cockpit);
    }

    /// <summary>AI and parked copies of the car / truck model: nobody looks inside, so the
    /// cockpit parts are removed (about 1,000 triangles and 3 draw calls each).</summary>
    public static void StripCockpit(GameObject model)
    {
        foreach (string n in new[] { "Cockpit", "SteeringWheel", "SpeedNeedle" })
        {
            Transform t = model.transform.Find(n);
            if (t != null) Object.DestroyImmediate(t.gameObject);
        }
    }

    /// <summary>An empty marking a camera position; pitch tips it down (degrees).</summary>
    static Transform Eye(Transform parent, Transform space, string name, Vector3 spaceLocal, float pitch)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.SetPositionAndRotation(space.TransformPoint(spaceLocal), space.rotation * Quaternion.Euler(pitch, 0f, 0f));
        return t;
    }

    /// <summary>The cockpit parts of a Blender model (Cockpit, SteeringWheel, SpeedNeedle): no shadows,
    /// hidden until the driver's view, wheel and needle driven by CockpitInstruments.</summary>
    static GameObject[] SetupCockpit(Transform model, VehicleDrive drive, CarState state, Vector3 wheelAxis, float ratio)
    {
        Transform cockpit = Part(model, "Cockpit"), wheel = Part(model, "SteeringWheel"), needle = Part(model, "SpeedNeedle");
        var parts = new[] { cockpit.gameObject, wheel.gameObject, needle.gameObject };
        foreach (GameObject g in parts)
        {
            var r = g.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;   // the body above already shades the cabin
            r.receiveShadows = true;
        }
        var inst = GetOrAdd<CockpitInstruments>(cockpit.gameObject);
        Set(inst, "drive", drive);
        Set(inst, "state", state);
        Set(inst, "steeringWheel", wheel);
        Set(inst, "speedNeedle", needle);
        var so = new SerializedObject(inst);
        Prop(so, "wheelAxis").vector3Value = model.InverseTransformDirection(model.parent.TransformDirection(wheelAxis));
        Prop(so, "steeringRatio").floatValue = ratio;
        Prop(so, "needleAxis").vector3Value = model.InverseTransformDirection(model.parent.forward);
        so.ApplyModifiedPropertiesWithoutUndo();
        foreach (GameObject g in parts) g.SetActive(false);   // the game starts in the chase view
        return parts;
    }

    static void WriteArray(SerializedProperty arr, Object[] values)
    {
        arr.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    static void SetFloats(Object target, string prop, float[] values)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = Prop(so, prop);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).floatValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ car (the existing parts)

    static KitSpec CarKit(CarRig car)
    {
        Transform ct = car.Root.transform;
        var objects = new List<GameObject>();
        foreach (string n in new[] { "WC_FL", "WC_FR", "WC_RL", "WC_RR", "Body", CarExtrasName })
        {
            Transform t = ct.Find(n);
            Require(t, "Car/" + n);
            objects.Add(t.gameObject);
        }
        var lights = new SerializedObject(car.Lights);
        Transform extras = ct.Find(CarExtrasName);
        Transform model = extras.Find("LowPolyCar");
        Require(model, "Car/" + CarExtrasName + "/LowPolyCar");
        foreach (string n in new[] { "Driver eye", "Front camera" })
        {
            Transform old = extras.Find(n);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
        return new KitSpec
        {
            Name = "Car",
            Objects = objects.ToArray(),
            Behaviours = new Behaviour[]
            {
                car.Root.GetComponent<CarController>(), car.Root.GetComponent<WheelVisuals>(),
                car.Root.GetComponent<VehicleStability>(), car.Root.GetComponent<TailLights>(),
                car.Root.GetComponent<IndicatorBlinker>(),
            },
            Drive = car.Root.GetComponent<CarController>(),
            Stability = car.Root.GetComponent<VehicleStability>(),
            Tyres = ct.Find(CarExtrasName).GetComponentInChildren<TyreAudio>(true),
            Mass = 1200f,
            Lamps = ReadArray<Light>(lights, "lamps"),
            Lenses = ReadArray<GameObject>(lights, "lensObjects"),
            CameraOffset = new Vector3(0f, 3.5f, -7f),
            CameraLook = 1f,
            DriverEye = Eye(extras, ct, "Driver eye", CarDriverEye, 0f),
            FrontEye = Eye(extras, ct, "Front camera", CarFrontEye, 4f),
            Cockpit = SetupCockpit(model, car.Root.GetComponent<CarController>(), car.State, CarWheelAxis, 14f),
        };
    }

    static T[] ReadArray<T>(SerializedObject so, string prop) where T : Object
    {
        SerializedProperty p = Prop(so, prop);
        var list = new T[p.arraySize];
        for (int i = 0; i < list.Length; i++) list[i] = p.GetArrayElementAtIndex(i).objectReferenceValue as T;
        return list;
    }

    // ------------------------------------------------------------------ import settings

    static void ConfigureVehicleImports()
    {
        AssetDatabase.ImportAsset(VehiclePalettePath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(VehiclePalettePath);
        Require(ti, VehiclePalettePath + " (run Tools/blender_build_vehicles.py)");
        ti.textureType = TextureImporterType.Default;
        ti.mipmapEnabled = false;                 // mips would blend neighbouring colour cells
        ti.filterMode = FilterMode.Point;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.maxTextureSize = 256;
        ti.sRGBTexture = true;
        ti.SaveAndReimport();

        foreach (string fbx in new[] { TruckFbx, BikeFbx })
        {
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceSynchronousImport);
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            Require(mi, fbx + " (run Tools/blender_build_vehicles.py)");
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.isReadable = true;                 // round 4: crash dents
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.importNormals = ModelImporterNormals.Import;       // flat shading from Blender
            mi.importTangents = ModelImporterTangents.None;
            mi.generateSecondaryUV = false;
            mi.addCollider = false;
            mi.SaveAndReimport();
        }
    }

    static Material VehiclePaletteMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(VehicleMaterialPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Require(lit, "shader Universal Render Pipeline/Lit");
            mat = new Material(lit) { name = "VehiclesPalette" };
            AssetDatabase.CreateAsset(mat, VehicleMaterialPath);
        }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(VehiclePalettePath));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.4f);
        mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material GeneratedMat(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/{name}.mat");
        Require(m, $"{MatFolder}/{name}.mat");
        return m;
    }

    /// <summary>Instantiates a vehicle model under `parent`, unpacked, with the palette and lamp materials.</summary>
    static Transform PlaceModel(string fbx, Transform parent, Material palette)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
        Require(asset, fbx);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        Material headlamp = GeneratedMat("Headlamp"), indicator = GeneratedMat("Indicator");
        Material tail = GeneratedMat("TailLamp"), off = GeneratedMat("LampOff");
        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.gameObject.name;
            bool isLamp = true;
            if (n.StartsWith("HeadlampGlow")) r.sharedMaterial = headlamp;
            else if (n.StartsWith("Indicator")) r.sharedMaterial = indicator;
            else if (n.StartsWith("TailLamp")) r.sharedMaterial = tail;
            else if (n.StartsWith("ReverseLamp")) r.sharedMaterial = off;
            else { r.sharedMaterial = palette; isLamp = false; }
            r.shadowCastingMode = isLamp ? ShadowCastingMode.Off : ShadowCastingMode.On;
            r.receiveShadows = !isLamp;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        return go.transform;
    }

    static Transform Part(Transform model, string n)
    {
        Transform t = model.Find(n);
        Require(t, model.name + "/" + n);
        return t;
    }

    /// <summary>A part's mesh centre in `space` coordinates (robust to the FBX axis conversion).</summary>
    static Vector3 CentreIn(Transform space, Transform part) =>
        space.InverseTransformPoint(part.GetComponent<Renderer>().bounds.center);

    static WheelCollider MakeWheel(Transform kit, string name, Vector3 local, float radius, float travel,
                                   float spring, float damper, float wheelMass)
    {
        var go = new GameObject(name) { layer = wheelsLayer };
        go.transform.SetParent(kit, false);
        // Wheel centre at rest (suspension half compressed) = transform + center - travel * 0.5.
        go.transform.localPosition = new Vector3(local.x, 0f, local.z);
        var w = go.AddComponent<WheelCollider>();
        w.radius = radius;
        w.mass = wheelMass;
        w.suspensionDistance = travel;
        w.center = new Vector3(0f, local.y + travel * 0.5f, 0f);
        w.forceAppPointDistance = 0.3f;
        w.wheelDampingRate = 0.5f;
        w.excludeLayers = 1 << zonesLayer;
        JointSpring s = w.suspensionSpring;
        s.spring = spring;
        s.damper = damper;
        s.targetPosition = 0.5f;
        w.suspensionSpring = s;
        return w;
    }

    static BoxCollider MakeBox(Transform kit, string name, Vector3 min, Vector3 max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(kit, false);
        var box = go.AddComponent<BoxCollider>();
        box.center = (min + max) * 0.5f;
        box.size = max - min;
        return box;
    }

    static Light MakeHeadlight(Transform parent, Transform kit, Vector3 kitLocal, float range, float angle, float intensity)
    {
        var go = new GameObject("Headlight");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(kit.TransformPoint(kitLocal), kit.rotation * Quaternion.Euler(3f, 0f, 0f));
        var l = go.AddComponent<Light>();
        l.type = LightType.Spot;
        l.range = range;
        l.spotAngle = angle;
        l.innerSpotAngle = angle * 0.55f;
        l.intensity = intensity;
        l.color = new Color(1f, 0.97f, 0.88f);
        l.shadows = LightShadows.None;
        return l;
    }

    /// <summary>A looping 2D source on <paramref name="go"/> playing Assets/Audio/<paramref name="clip"/>, silent until a script sets its volume.</summary>
    static AudioSource AudioLoop(GameObject go, string clip)
    {
        var s = go.AddComponent<AudioSource>();
        s.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + clip);
        Require(s.clip, AudioFolder + clip);
        s.loop = true;
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.priority = 64;
        s.volume = 0f;
        return s;
    }

    static AudioClip Clip(string clip)
    {
        var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + clip);
        Require(c, AudioFolder + clip);
        return c;
    }

    /// <summary>
    /// Brake sounds (<see cref="BrakeAudio"/>) for one vehicle: squeal, ABS and the parking brake.
    /// Car: disc squeal, hydraulic ABS, handbrake ratchet. Truck: lower drum squeal, air ABS, air
    /// valve on brake release, air parking brake. Motorcycle: small high squeal, quieter ABS.
    /// </summary>
    static BrakeAudio AddBrakeAudio(GameObject go, CarState state, VehicleDrive drive, BrakeAudio.Kind kind)
    {
        var b = go.AddComponent<BrakeAudio>();
        Set(b, "car", state);
        Set(b, "drive", drive);
        Set(b, "squealSource", AudioLoop(go, "brake_squeal.wav"));
        Set(b, "absSource", AudioLoop(go, kind == BrakeAudio.Kind.Truck ? "abs_air.wav" : "abs_buzz.wav"));
        var shots = go.AddComponent<AudioSource>();
        shots.playOnAwake = false;
        shots.loop = false;
        shots.spatialBlend = 0f;
        shots.priority = 80;
        Set(b, "oneShots", shots);
        SetEnum(b, "kind", (int)kind);
        switch (kind)
        {
            case BrakeAudio.Kind.Car:
                SetI(b, "seed", 1);
                SetF(b, "squealVolume", 0.14f);
                SetF(b, "absVolume", 0.3f);
                Set(b, "parkSet", Clip("handbrake_ratchet.wav"));
                Set(b, "parkRelease", Clip("handbrake_release.wav"));
                break;
            case BrakeAudio.Kind.Truck:
                SetI(b, "seed", 2);
                SetF(b, "squealVolume", 0.22f);
                SetF(b, "squealPitch", 0.72f);          // drum brakes sing lower (about 2.1 kHz)
                SetF(b, "absVolume", 0.35f);
                Set(b, "airRelease", Clip("air_release.wav"));
                SetF(b, "airReleaseVolume", 0.45f);
                Set(b, "parkSet", Clip("air_park.wav"));
                SetF(b, "parkVolume", 0.7f);
                Set(b, "parkRelease", Clip("air_unpark.wav"));
                SetF(b, "parkReleaseVolume", 0.4f);
                break;
            default:
                SetI(b, "seed", 3);
                SetF(b, "squealVolume", 0.1f);
                SetF(b, "squealPitch", 1.18f);
                SetF(b, "absVolume", 0.22f);
                SetF(b, "absPitch", 1.25f);
                break;
        }
        return b;
    }

    /// <summary>Engine (2 loops, or 4 with a high-rpm pair, + turbo) + tyre (2 loops) + brake sounds, like the car's.</summary>
    static TyreAudio MakeAudio(Transform kit, CarRig car, VehicleDrive drive, string idleClip, string loadClip,
                               WheelCollider[] wheels, float clipRpm, float idleRpm, float shiftUp, float afterShift,
                               float launch, float[] gears, float idleVolume, float loadVolume, BrakeAudio.Kind brakes,
                               string idleHighClip = null, string loadHighClip = null, float highClipRpm = 0f,
                               string turboClip = null)
    {
        var go = new GameObject("Audio");
        go.transform.SetParent(kit, false);
        AudioSource Loop(string clip) => AudioLoop(go, clip);
        var engine = go.AddComponent<CarAudio>();
        Set(engine, "car", car.State);
        Set(engine, "controller", drive);
        Set(engine, "engineIdle", Loop(idleClip));
        Set(engine, "engineLoad", Loop(loadClip));
        SetF(engine, "clipRpm", clipRpm);
        SetF(engine, "idleRpm", idleRpm);
        SetF(engine, "shiftUpRpm", shiftUp);
        SetF(engine, "afterShiftRpm", afterShift);
        SetF(engine, "launchRpm", launch);
        SetFloats(engine, "gearTopKmh", gears);
        SetF(engine, "idleVolume", idleVolume);
        SetF(engine, "loadVolume", loadVolume);
        if (idleHighClip != null)
        {
            Set(engine, "engineIdleHigh", Loop(idleHighClip));
            Set(engine, "engineLoadHigh", Loop(loadHighClip));
            SetF(engine, "highClipRpm", highClipRpm);
        }
        if (turboClip != null) Set(engine, "turbo", Loop(turboClip));

        var tyres = go.AddComponent<TyreAudio>();
        Set(tyres, "car", car.State);
        SetArray(tyres, "wheels", wheels);
        Set(tyres, "skidSource", Loop("tyre_skid.wav"));
        Set(tyres, "scrubSource", Loop("tyre_scrub.wav"));
        if (brakes == BrakeAudio.Kind.Truck)
        {
            // big tyres: lower screech and a deeper scrub
            SetV2(tyres, "skidPitch", new Vector2(0.72f, 0.88f));
            SetV2(tyres, "scrubPitch", new Vector2(0.55f, 0.95f));
        }
        else if (brakes == BrakeAudio.Kind.Motorcycle)
        {
            // one narrow tyre at each end: higher, thinner, quieter
            SetV2(tyres, "skidPitch", new Vector2(1.02f, 1.2f));
            SetV2(tyres, "scrubPitch", new Vector2(0.85f, 1.35f));
            SetF(tyres, "skidVolume", 0.4f);
            SetF(tyres, "scrubVolume", 0.38f);
        }

        AddBrakeAudio(go, car.State, drive, brakes);
        return tyres;
    }

    static void RearLamps(GameObject kit, VehicleDrive drive, CarRig car, Renderer[] rear, Renderer[] reverse)
    {
        var tail = kit.AddComponent<TailLights>();
        Set(tail, "controller", drive);
        Set(tail, "headlights", car.Lights);
        SetArray(tail, "rearLamps", rear);
        Set(tail, "lampOff", Mats["TailLamp"]);
        Set(tail, "tailOn", Mats["TailGlow"]);
        Set(tail, "brakeOn", Mats["BrakeOn"]);
        SetArray(tail, "reverseLamps", reverse);
        Set(tail, "reverseOff", Mats["LampOff"]);
        Set(tail, "reverseOn", Mats["ReverseOn"]);
    }

    static void Blinkers(GameObject kit, CarRig car, Transform[] left, Transform[] right)
    {
        var blinker = kit.AddComponent<IndicatorBlinker>();
        Set(blinker, "signals", car.Signals);
        SetArray(blinker, "leftLamps", System.Array.ConvertAll(left, t => (Object)t.gameObject));
        SetArray(blinker, "rightLamps", System.Array.ConvertAll(right, t => (Object)t.gameObject));
    }

    // ------------------------------------------------------------------ truck

    static KitSpec BuildTruckKit(CarRig car, Material palette)
    {
        var kitGo = new GameObject(TruckKitName);
        Transform kit = kitGo.transform;
        kit.SetParent(car.Root.transform, false);
        Transform model = PlaceModel(TruckFbx, kit, palette);

        // Wheels: radius 0.5 m, 25 cm travel, ~1.6 Hz ride for ~1100 kg per corner.
        string[] names = { "FL", "FR", "RL", "RR" };
        var wheels = new WheelCollider[4];
        var meshes = new Transform[4];
        for (int i = 0; i < 4; i++)
        {
            meshes[i] = Part(model, "Wheel_" + names[i]);
            wheels[i] = MakeWheel(kit, "WC_" + names[i], CentreIn(kit, meshes[i]), 0.5f, 0.25f, 120000f, 12000f, 60f);
            WheelFrictionCurve side = wheels[i].sidewaysFriction;
            side.extremumSlip = 0.25f;
            side.asymptoteSlip = 0.6f;
            side.asymptoteValue = 0.7f;
            side.stiffness = 1.5f;
            wheels[i].sidewaysFriction = side;
        }

        // Body colliders: cab, cargo box, chassis (bottom 32 cm above the road).
        MakeBox(kit, "Cab collider", new Vector3(-1.2f, -0.02f, 1.6f), new Vector3(1.2f, 2.6f, 3.62f));
        MakeBox(kit, "Box collider", new Vector3(-1.25f, 0.5f, -3.65f), new Vector3(1.25f, 2.86f, 1.45f));
        MakeBox(kit, "Chassis collider", new Vector3(-0.6f, -0.28f, -3.78f), new Vector3(0.6f, 0.5f, 3.3f));

        var drive = kitGo.AddComponent<CarController>();
        Set(drive, "input", car.Input);
        Set(drive, "wheelFL", wheels[0]);
        Set(drive, "wheelFR", wheels[1]);
        Set(drive, "wheelRL", wheels[2]);
        Set(drive, "wheelRR", wheels[3]);
        SetF(drive, "motorTorque", 1800f);        // per rear wheel: ~1.4 m/s² empty, a slow truck
        SetF(drive, "reverseTorque", 1200f);
        SetF(drive, "brakeTorque", 5500f);
        SetF(drive, "rearBrakeBias", 0.55f);
        SetF(drive, "idleBrakeTorque", 400f);
        SetF(drive, "handbrakeTorque", 9000f);
        SetF(drive, "maxSteerAngle", 30f);
        SetF(drive, "minSteerAngle", 5f);
        SetF(drive, "lowSpeedKmh", 10f);
        SetF(drive, "highSpeedKmh", 70f);
        SetF(drive, "steerSpeed", 80f);           // heavy steering

        var visuals = kitGo.AddComponent<WheelVisuals>();
        var vso = new SerializedObject(visuals);
        SerializedProperty arr = Prop(vso, "wheels");
        arr.arraySize = 4;
        for (int i = 0; i < 4; i++)
        {
            arr.GetArrayElementAtIndex(i).FindPropertyRelative("collider").objectReferenceValue = wheels[i];
            arr.GetArrayElementAtIndex(i).FindPropertyRelative("mesh").objectReferenceValue = meshes[i];
        }
        Prop(vso, "meshRotationOffset").vector3Value = Vector3.zero;
        vso.ApplyModifiedPropertiesWithoutUndo();

        // Anti-flip: low centre of mass (heavy chassis and engine) and stiff anti-roll bars.
        var stability = kitGo.AddComponent<VehicleStability>();
        var sso = new SerializedObject(stability);
        Prop(sso, "centerOfMass").vector3Value = new Vector3(0f, -0.15f, 0.4f);
        SerializedProperty bars = Prop(sso, "antiRollBars");
        bars.arraySize = 2;
        float[] barStiffness = { 60000f, 45000f };
        for (int i = 0; i < 2; i++)
        {
            SerializedProperty b = bars.GetArrayElementAtIndex(i);
            b.FindPropertyRelative("left").objectReferenceValue = wheels[i * 2];
            b.FindPropertyRelative("right").objectReferenceValue = wheels[i * 2 + 1];
            b.FindPropertyRelative("stiffness").floatValue = barStiffness[i];
        }
        sso.ApplyModifiedPropertiesWithoutUndo();

        RearLamps(kitGo, drive, car,
            new[] { Part(model, "TailLamp_L").GetComponent<Renderer>(), Part(model, "TailLamp_R").GetComponent<Renderer>() },
            new[] { Part(model, "ReverseLamp_L").GetComponent<Renderer>(), Part(model, "ReverseLamp_R").GetComponent<Renderer>() });
        Blinkers(kitGo, car, new[] { Part(model, "Indicator_FL"), Part(model, "Indicator_RL") },
                             new[] { Part(model, "Indicator_FR"), Part(model, "Indicator_RR") });

        var lamps = new[]
        {
            MakeHeadlight(kit, kit, new Vector3(-0.91f, 0.23f, 3.5f), 65f, 62f, 16f),
            MakeHeadlight(kit, kit, new Vector3(0.91f, 0.23f, 3.5f), 65f, 62f, 16f),
        };
        // Diesel: 6 cylinders, idles at 650 rpm, shifts at 1900 rpm through 7 short gears. Two clip pairs
        // (800 and 1600 rpm) cross-faded by rpm, and a turbo that whistles when pulling.
        TyreAudio tyres = MakeAudio(kit, car, drive, "truck_idle.wav", "truck_load.wav", wheels,
            800f, 650f, 1900f, 1250f, 750f, new[] { 10f, 20f, 32f, 45f, 60f, 75f, 90f }, 0.55f, 0.95f,
            BrakeAudio.Kind.Truck, "truck_idle_high.wav", "truck_load_high.wav", 1600f, "truck_turbo.wav");

        return new KitSpec
        {
            Name = "Truck",
            Objects = new[] { kitGo },
            Drive = drive,
            Stability = stability,
            Tyres = tyres,
            Mass = 4500f,
            Lamps = lamps,
            Lenses = new[] { Part(model, "HeadlampGlow_L").gameObject, Part(model, "HeadlampGlow_R").gameObject },
            CameraOffset = new Vector3(0f, 5.2f, -13f),
            CameraLook = 1.8f,
            DriverEye = Eye(kit, kit, "Driver eye", TruckDriverEye, 0f),
            FrontEye = Eye(kit, kit, "Front camera", TruckFrontEye, 3f),
            Cockpit = SetupCockpit(model, drive, car.State, TruckWheelAxis, 18f),
        };
    }

    // ------------------------------------------------------------------ motorcycle

    static KitSpec BuildBikeKit(CarRig car, Material palette)
    {
        var kitGo = new GameObject(BikeKitName);
        Transform kit = kitGo.transform;
        kit.SetParent(car.Root.transform, false);
        Transform model = PlaceModel(BikeFbx, kit, palette);

        // Lean pivot on the ground contact line; steering head pivot tilted along the fork (rake).
        Transform lean = new GameObject("LeanPivot").transform;
        lean.SetParent(kit, false);
        lean.localPosition = new Vector3(0f, -0.6f, 0f);
        Transform steer = new GameObject("SteerPivot").transform;
        steer.SetParent(lean, false);
        steer.position = kit.TransformPoint(BikeHead);
        steer.rotation = kit.rotation * Quaternion.FromToRotation(Vector3.up, BikeHead - BikeFrontAxle);

        Transform frontMesh = Part(model, "Wheel_F"), rearMesh = Part(model, "Wheel_R");
        Vector3 frontCentre = CentreIn(kit, frontMesh), rearCentre = CentreIn(kit, rearMesh);
        Transform thighL = Part(model, "Rider_ThighL"), thighR = Part(model, "Rider_ThighR");
        Part(model, "Rider_ShinL").SetParent(thighL, true);
        Part(model, "Rider_ShinR").SetParent(thighR, true);
        // the rider's upper body pivots at the pelvis (between the hips): tuck and hang-in
        Transform riderPivot = new GameObject("RiderPivot").transform;
        riderPivot.SetParent(lean, false);
        riderPivot.position = (thighL.position + thighR.position) * 0.5f;
        riderPivot.rotation = kit.rotation;

        foreach (string n in new[] { "Bike_Fork", "Wheel_F", "HeadlampGlow", "Indicator_FL", "Indicator_FR" })
            Part(model, n).SetParent(steer, true);
        foreach (string n in new[] { "Bike_Body", "Wheel_R", "TailLamp", "Indicator_RL", "Indicator_RR",
                                     "Rider_Body", "Rider_ThighL", "Rider_ThighR" })
            Part(model, n).SetParent(lean, true);
        Part(lean, "Rider_Body").SetParent(riderPivot, true);
        Require(model.childCount == 0 ? model : null, "every motorcycle part moved under the pivots");
        Object.DestroyImmediate(model.gameObject);

        // Two wheels in line, 12 cm travel; the stabiliser in BikeController keeps the body upright.
        WheelCollider front = MakeWheel(kit, "WC_F", frontCentre, 0.32f, 0.12f, 25000f, 2500f, 12f);
        WheelCollider rear = MakeWheel(kit, "WC_R", rearCentre, 0.32f, 0.12f, 25000f, 2500f, 15f);
        foreach (WheelCollider w in new[] { front, rear })
        {
            WheelFrictionCurve side = w.sidewaysFriction;
            side.stiffness = 1.4f;
            w.sidewaysFriction = side;
        }
        MakeBox(kit, "Body collider", new Vector3(-0.25f, -0.3f, -1.05f), new Vector3(0.25f, 1.1f, 0.95f));

        var drive = kitGo.AddComponent<BikeController>();
        Set(drive, "input", car.Input);
        Set(drive, "frontWheel", front);
        Set(drive, "rearWheel", rear);
        Set(drive, "leanPivot", lean);
        Set(drive, "steerPivot", steer);
        Set(drive, "frontWheelMesh", frontMesh);
        Set(drive, "rearWheelMesh", rearMesh);
        Set(drive, "footDownLeg", thighL);
        Set(drive, "riderPivot", riderPivot);

        RearLamps(kitGo, drive, car, new[] { Part(lean, "TailLamp").GetComponent<Renderer>() }, new Renderer[0]);
        Blinkers(kitGo, car, new[] { Part(steer, "Indicator_FL"), Part(lean, "Indicator_RL") },
                             new[] { Part(steer, "Indicator_FR"), Part(lean, "Indicator_RR") });

        Light lamp = MakeHeadlight(steer, kit, new Vector3(0f, 0.34f, 0.86f), 55f, 56f, 10f);
        // Twin cylinder: idles at 1300 rpm, revs to 8500 through 6 gears.
        TyreAudio tyres = MakeAudio(kit, car, drive, "bike_idle.wav", "bike_load.wav", new[] { front, rear },
            3000f, 1300f, 8500f, 5500f, 2500f, new[] { 20f, 40f, 60f, 85f, 110f, 140f }, 0.35f, 0.6f,
            BrakeAudio.Kind.Motorcycle);

        return new KitSpec
        {
            Name = "Motorcycle",
            Objects = new[] { kitGo },
            Drive = drive,
            Tyres = tyres,
            Mass = 250f,
            Lamps = new[] { lamp },
            Lenses = new[] { Part(steer, "HeadlampGlow").gameObject },
            CameraOffset = new Vector3(0f, 2.4f, -5.2f),
            CameraLook = 0.9f,
            // Under the lean pivot: the rider's view leans with the bike (partly, see DriverRoll).
            DriverEye = Eye(lean, kit, "Driver eye", BikeDriverEye, 12f),
            FrontEye = Eye(lean, kit, "Front camera", BikeFrontEye, 5f),
            DriverRoll = 0.35f,
            DriverFov = 75f,                                  // wide enough to see the bars and mirrors
            HideInDriverView = new[] { Part(riderPivot, "Rider_Body").gameObject, thighL.gameObject, thighR.gameObject },
        };
    }
}
