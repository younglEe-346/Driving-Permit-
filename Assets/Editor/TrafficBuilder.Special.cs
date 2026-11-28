using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Round 3: a city bus (joins the AI traffic, stops now and then at the kerb like at a bus stop)
/// and an ambulance (blue lights, siren; sent by AmbulanceDispatcher). Both are low-poly models
/// built from boxes and cylinders in the town's style, with the AI car's driving brain.
/// </summary>
public static partial class TrafficBuilder
{
    const string BusPath = Folder + "/AIBus.prefab";
    public const string AmbulancePath = Folder + "/Ambulance.prefab";

    sealed class Body
    {
        public GameObject Root;
        public Transform Model;
        public readonly List<Transform> Wheels = new List<Transform>();
        public readonly List<Renderer> TailLamps = new List<Renderer>();
        public readonly List<GameObject> Heads = new List<GameObject>();
        public readonly List<GameObject> IndL = new List<GameObject>();
        public readonly List<GameObject> IndR = new List<GameObject>();
    }

    static Material SimpleMat(string name, Color color, float smooth = 0.4f, Color? emission = null)
    {
        string path = $"{Folder}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    /// <summary>A box-bodied vehicle: body, glass, wheels, lamps. Ground at y = -0.6 (the AI's road height).</summary>
    static Body BoxVehicle(string name, float length, float width, float height, float wheelBase, float wheelR, Material paint, Material glass,
                           float glassFrom, float glassTo)
    {
        var b = new Body { Root = new GameObject(name) };
        b.Model = new GameObject("Model").transform;
        b.Model.SetParent(b.Root.transform, false);
        b.Model.localPosition = new Vector3(0f, -0.6f, 0f);       // AICar poses the root at road height + 0.6
        Material dark = SimpleMat("TrimDark", new Color(0.08f, 0.08f, 0.09f), 0.3f);
        Material tyre = SimpleMat("Tyre", new Color(0.05f, 0.05f, 0.05f), 0.15f);
        Material rim = SimpleMat("Rim", new Color(0.7f, 0.72f, 0.75f), 0.6f);
        float clearance = wheelR * 0.9f;
        GameObject shell = Part(PrimitiveType.Cube, "Body", b.Model, new Vector3(0f, clearance + height * 0.5f, 0f), new Vector3(width, height, length), paint);
        shell.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        // glass band along the sides and the front
        float gh = (glassTo - glassFrom) * height, gy = clearance + (glassFrom + glassTo) * 0.5f * height;
        Part(PrimitiveType.Cube, "Glass", b.Model, new Vector3(0f, gy, 0.05f), new Vector3(width + 0.04f, gh, length - 0.6f), glass);
        Part(PrimitiveType.Cube, "Windscreen", b.Model, new Vector3(0f, gy + 0.05f, length * 0.5f + 0.01f), new Vector3(width - 0.25f, gh + 0.15f, 0.05f), glass);
        Part(PrimitiveType.Cube, "Bumper F", b.Model, new Vector3(0f, clearance + 0.12f, length * 0.5f + 0.06f), new Vector3(width, 0.28f, 0.14f), dark);
        Part(PrimitiveType.Cube, "Bumper R", b.Model, new Vector3(0f, clearance + 0.12f, -length * 0.5f - 0.06f), new Vector3(width, 0.28f, 0.14f), dark);
        // wheels: a pivot (spins about X) holding a cylinder turned on its side
        float[] zs = { wheelBase * 0.5f, wheelBase * 0.5f, -wheelBase * 0.5f, -wheelBase * 0.5f };
        float[] xs = { -width * 0.5f + 0.05f, width * 0.5f - 0.05f, -width * 0.5f + 0.05f, width * 0.5f - 0.05f };
        string[] names = { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" };
        for (int i = 0; i < 4; i++)
        {
            var pivot = new GameObject(names[i]).transform;
            pivot.SetParent(b.Model, false);
            pivot.localPosition = new Vector3(xs[i], wheelR, zs[i]);
            Part(PrimitiveType.Cylinder, "Tyre", pivot, Vector3.zero, new Vector3(wheelR * 2f, 0.16f, wheelR * 2f), tyre, Quaternion.Euler(0f, 0f, 90f));
            Part(PrimitiveType.Cylinder, "Rim", pivot, new Vector3(Mathf.Sign(xs[i]) * 0.02f, 0f, 0f), new Vector3(wheelR * 1.2f, 0.165f, wheelR * 1.2f), rim, Quaternion.Euler(0f, 0f, 90f));
            b.Wheels.Add(pivot);
        }
        // lamps (same materials as the AI cars)
        Material head = SimpleMat("HeadLens", new Color(1f, 0.97f, 0.85f), 0.8f, new Color(2.5f, 2.4f, 2f));
        Material amber = SimpleMat("IndicatorLens", new Color(1f, 0.6f, 0.1f), 0.8f, new Color(4f, 2f, 0.2f));
        Material tail = Lamp("TailLamp");
        foreach (float sx in new[] { -1f, 1f })
        {
            float x = sx * (width * 0.5f - 0.25f);
            b.Heads.Add(Part(PrimitiveType.Cube, "Headlamp", b.Model, new Vector3(x, clearance + 0.45f, length * 0.5f + 0.02f), new Vector3(0.32f, 0.16f, 0.04f), head));
            b.TailLamps.Add(Part(PrimitiveType.Cube, "TailLamp", b.Model, new Vector3(x, clearance + 0.5f, -length * 0.5f - 0.02f), new Vector3(0.3f, 0.22f, 0.04f), tail).GetComponent<Renderer>());
            var f = Part(PrimitiveType.Cube, "Indicator F", b.Model, new Vector3(sx * (width * 0.5f - 0.08f), clearance + 0.45f, length * 0.5f + 0.02f), new Vector3(0.12f, 0.12f, 0.05f), amber);
            var r = Part(PrimitiveType.Cube, "Indicator R", b.Model, new Vector3(sx * (width * 0.5f - 0.08f), clearance + 0.8f, -length * 0.5f - 0.02f), new Vector3(0.12f, 0.12f, 0.05f), amber);
            (sx < 0 ? b.IndL : b.IndR).Add(f);
            (sx < 0 ? b.IndL : b.IndR).Add(r);
        }
        foreach (GameObject g in b.Heads) g.SetActive(false);
        foreach (GameObject g in b.IndL) g.SetActive(false);
        foreach (GameObject g in b.IndR) g.SetActive(false);
        return b;
    }

    static AICar Finish(Body b, float length, float width, float height, float wheelBase, float wheelR, int zonesLayer, int obstacleMask,
                        Action<SerializedObject> extra, string path)
    {
        var rb = b.Root.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var box = b.Root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, -0.6f + wheelR * 0.9f + height * 0.5f, 0f);
        box.size = new Vector3(width - 0.05f, height, length - 0.05f);
        box.excludeLayers = 1 << zonesLayer;
        var ai = b.Root.AddComponent<AICar>();
        var so = new SerializedObject(ai);
        so.FindProperty("halfLength").floatValue = length * 0.5f;
        so.FindProperty("halfWidth").floatValue = width * 0.5f;
        so.FindProperty("wheelBase").floatValue = wheelBase;
        so.FindProperty("wheelRadius").floatValue = wheelR;
        so.FindProperty("obstacleMask").intValue = obstacleMask;
        SetObjects(so, "wheels", b.Wheels.ToArray());
        SetObjects(so, "brakeLamps", b.TailLamps.ToArray());
        so.FindProperty("lampOff").objectReferenceValue = Lamp("TailLamp");
        so.FindProperty("tailOn").objectReferenceValue = Lamp("TailGlow");
        so.FindProperty("brakeOn").objectReferenceValue = Lamp("BrakeOn");
        SetObjects(so, "headlampLenses", b.Heads.ToArray());
        SetObjects(so, "leftIndicators", b.IndL.ToArray());
        SetObjects(so, "rightIndicators", b.IndR.ToArray());
        extra?.Invoke(so);
        so.ApplyModifiedPropertiesWithoutUndo();
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(b.Root, path);
        Object.DestroyImmediate(b.Root);
        return saved.GetComponent<AICar>();
    }

    /// <summary>A 10.5 m city bus in blue and white; slower than the cars; pulls up every ~180 m.</summary>
    static AICar MakeBusPrefab(int zonesLayer, int obstacleMask)
    {
        const float L = 10.5f, W = 2.5f, H = 2.75f, WB = 5.8f, R = 0.5f;
        Material paint = SimpleMat("BusPaint", new Color(0.12f, 0.36f, 0.75f), 0.5f);
        Material white = SimpleMat("BusWhite", new Color(0.92f, 0.93f, 0.95f), 0.5f);
        Material glass = SimpleMat("BusGlass", new Color(0.08f, 0.12f, 0.16f), 0.9f);
        Material sign = SimpleMat("BusSign", new Color(1f, 0.6f, 0.1f), 0.5f, new Color(2.2f, 1.2f, 0.2f));
        Body b = BoxVehicle("AIBus", L, W, H, WB, R, paint, glass, 0.45f, 0.9f);
        float cl = R * 0.9f;
        Part(PrimitiveType.Cube, "Roof", b.Model, new Vector3(0f, cl + H + 0.06f, 0f), new Vector3(W - 0.1f, 0.12f, L - 0.3f), white);
        Part(PrimitiveType.Cube, "Skirt stripe", b.Model, new Vector3(0f, cl + H * 0.3f, 0f), new Vector3(W + 0.02f, 0.18f, L - 0.1f), white);
        Part(PrimitiveType.Cube, "Route sign", b.Model, new Vector3(0f, cl + H * 0.93f, L * 0.5f + 0.03f), new Vector3(W - 0.5f, 0.24f, 0.04f), sign);
        Part(PrimitiveType.Cube, "Door", b.Model, new Vector3(W * 0.5f + 0.015f, cl + H * 0.45f, L * 0.5f - 1.4f), new Vector3(0.03f, H * 0.85f, 1.1f), glass);
        Part(PrimitiveType.Cube, "Door", b.Model, new Vector3(W * 0.5f + 0.015f, cl + H * 0.45f, -0.6f), new Vector3(0.03f, H * 0.85f, 1.1f), glass);
        return Finish(b, L, W, H, WB, R, zonesLayer, obstacleMask, so =>
        {
            so.FindProperty("speedFactor").vector2Value = new Vector2(0.72f, 0.8f);
            so.FindProperty("maxAccel").floatValue = 1.2f;
            so.FindProperty("busStopEvery").floatValue = 180f;
            so.FindProperty("busStopSeconds").floatValue = 7f;
        }, BusPath);
    }

    /// <summary>A white ambulance van with red stripes and a blue light bar, quicker than the traffic.</summary>
    public static AICar MakeAmbulancePrefab(int zonesLayer, int wheelsLayer, int minimapLayer)
    {
        EnsureFolder(Folder);
        int obstacleMask = ~((1 << zonesLayer) | (1 << wheelsLayer) | (1 << 5) | (1 << minimapLayer));
        const float L = 5.6f, W = 2.1f, H = 2.35f, WB = 3.4f, R = 0.4f;
        Material paint = SimpleMat("AmbulanceWhite", new Color(0.95f, 0.95f, 0.93f), 0.55f);
        Material red = SimpleMat("AmbulanceRed", new Color(0.85f, 0.08f, 0.1f), 0.5f);
        Material glass = SimpleMat("AmbulanceGlass", new Color(0.08f, 0.1f, 0.13f), 0.9f);
        Material blueOn = SimpleMat("BlueLampOn", new Color(0.3f, 0.5f, 1f), 0.8f, new Color(0.4f, 1.2f, 6f));
        Material blueOff = SimpleMat("BlueLampOff", new Color(0.12f, 0.18f, 0.35f), 0.8f);
        Body b = BoxVehicle("Ambulance", L, W, H, WB, R, paint, glass, 0.52f, 0.88f);
        float cl = R * 0.9f;
        // the cab is lower than the box behind it
        Part(PrimitiveType.Cube, "Stripe", b.Model, new Vector3(0f, cl + H * 0.36f, 0f), new Vector3(W + 0.02f, 0.22f, L - 0.05f), red);
        Part(PrimitiveType.Cube, "Cross", b.Model, new Vector3(W * 0.5f + 0.015f, cl + H * 0.7f, -1.2f), new Vector3(0.02f, 0.6f, 0.2f), red);
        Part(PrimitiveType.Cube, "Cross", b.Model, new Vector3(W * 0.5f + 0.015f, cl + H * 0.7f, -1.2f), new Vector3(0.02f, 0.2f, 0.6f), red);
        Part(PrimitiveType.Cube, "Cross", b.Model, new Vector3(-W * 0.5f - 0.015f, cl + H * 0.7f, -1.2f), new Vector3(0.02f, 0.6f, 0.2f), red);
        Part(PrimitiveType.Cube, "Cross", b.Model, new Vector3(-W * 0.5f - 0.015f, cl + H * 0.7f, -1.2f), new Vector3(0.02f, 0.2f, 0.6f), red);
        Material dark = SimpleMat("TrimDark", new Color(0.08f, 0.08f, 0.09f), 0.3f);
        Part(PrimitiveType.Cube, "Light bar", b.Model, new Vector3(0f, cl + H + 0.06f, L * 0.5f - 0.6f), new Vector3(1.5f, 0.12f, 0.3f), dark);
        var left = Part(PrimitiveType.Cube, "Blue L", b.Model, new Vector3(-0.45f, cl + H + 0.16f, L * 0.5f - 0.6f), new Vector3(0.55f, 0.14f, 0.26f), blueOff).GetComponent<Renderer>();
        var right = Part(PrimitiveType.Cube, "Blue R", b.Model, new Vector3(0.45f, cl + H + 0.16f, L * 0.5f - 0.6f), new Vector3(0.55f, 0.14f, 0.26f), blueOff).GetComponent<Renderer>();
        var leftF = Part(PrimitiveType.Cube, "Blue grille L", b.Model, new Vector3(-0.35f, cl + 0.62f, L * 0.5f + 0.03f), new Vector3(0.18f, 0.08f, 0.03f), blueOff).GetComponent<Renderer>();
        var rightF = Part(PrimitiveType.Cube, "Blue grille R", b.Model, new Vector3(0.35f, cl + 0.62f, L * 0.5f + 0.03f), new Vector3(0.18f, 0.08f, 0.03f), blueOff).GetComponent<Renderer>();
        var lightGo = new GameObject("Flash");
        lightGo.transform.SetParent(b.Model, false);
        lightGo.transform.localPosition = new Vector3(0f, cl + H + 0.5f, L * 0.5f - 0.6f);
        var flash = lightGo.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(0.3f, 0.45f, 1f);
        flash.range = 12f;
        flash.intensity = 4f;
        flash.shadows = LightShadows.None;
        var ev = b.Root.AddComponent<EmergencyVehicle>();
        var eso = new SerializedObject(ev);
        SetObjects(eso, "leftLamps", left, leftF);
        SetObjects(eso, "rightLamps", right, rightF);
        eso.FindProperty("lampOn").objectReferenceValue = blueOn;
        eso.FindProperty("lampOff").objectReferenceValue = blueOff;
        eso.FindProperty("flash").objectReferenceValue = flash;
        eso.ApplyModifiedPropertiesWithoutUndo();
        return Finish(b, L, W, H, WB, R, zonesLayer, obstacleMask, so =>
        {
            so.FindProperty("speedFactor").vector2Value = new Vector2(1.25f, 1.3f);
            so.FindProperty("maxAccel").floatValue = 2.6f;
            so.FindProperty("emergency").boolValue = true;
        }, AmbulancePath);
    }

    public const string PolicePath = Folder + "/PoliceCar.prefab";

    /// <summary>Round 4: a police car (white with a blue stripe, blue and red light bar), sent by PoliceDispatcher.</summary>
    public static AICar MakePolicePrefab(int zonesLayer, int wheelsLayer, int minimapLayer)
    {
        EnsureFolder(Folder);
        int obstacleMask = ~((1 << zonesLayer) | (1 << wheelsLayer) | (1 << 5) | (1 << minimapLayer));
        const float L = 4.6f, W = 1.85f, H = 1.35f, WB = 2.7f, R = 0.34f;
        Material paint = SimpleMat("PoliceWhite", new Color(0.93f, 0.94f, 0.95f), 0.6f);
        Material stripe = SimpleMat("PoliceBlue", new Color(0.05f, 0.2f, 0.6f), 0.55f);
        Material glass = SimpleMat("AmbulanceGlass", new Color(0.08f, 0.1f, 0.13f), 0.9f);
        Material blueOn = SimpleMat("BlueLampOn", new Color(0.3f, 0.5f, 1f), 0.8f, new Color(0.4f, 1.2f, 6f));
        Material blueOff = SimpleMat("BlueLampOff", new Color(0.12f, 0.18f, 0.35f), 0.8f);
        Material redOn = SimpleMat("RedLampOn", new Color(1f, 0.25f, 0.2f), 0.8f, new Color(6f, 0.6f, 0.4f));
        Material redOff = SimpleMat("RedLampOff", new Color(0.35f, 0.1f, 0.1f), 0.8f);
        Body b = BoxVehicle("Police car", L, W, H, WB, R, paint, glass, 0.45f, 0.95f);
        float cl = R * 0.9f;
        Part(PrimitiveType.Cube, "Stripe", b.Model, new Vector3(0f, cl + H * 0.42f, 0f), new Vector3(W + 0.02f, 0.2f, L - 0.1f), stripe);
        Part(PrimitiveType.Cube, "Bonnet", b.Model, new Vector3(0f, cl + H + 0.005f, L * 0.5f - 0.55f), new Vector3(W - 0.1f, 0.02f, 1f), stripe);
        Material dark = SimpleMat("TrimDark", new Color(0.08f, 0.08f, 0.09f), 0.3f);
        float barZ = -0.2f;
        Part(PrimitiveType.Cube, "Light bar", b.Model, new Vector3(0f, cl + H + 0.05f, barZ), new Vector3(1.3f, 0.1f, 0.28f), dark);
        var left = Part(PrimitiveType.Cube, "Blue", b.Model, new Vector3(-0.38f, cl + H + 0.14f, barZ), new Vector3(0.5f, 0.12f, 0.24f), blueOff).GetComponent<Renderer>();
        var right = Part(PrimitiveType.Cube, "Red", b.Model, new Vector3(0.38f, cl + H + 0.14f, barZ), new Vector3(0.5f, 0.12f, 0.24f), redOff).GetComponent<Renderer>();
        var lightGo = new GameObject("Flash");
        lightGo.transform.SetParent(b.Model, false);
        lightGo.transform.localPosition = new Vector3(0f, cl + H + 0.5f, barZ);
        var flash = lightGo.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = new Color(0.4f, 0.45f, 1f);
        flash.range = 11f;
        flash.intensity = 4f;
        flash.shadows = LightShadows.None;
        var ev = b.Root.AddComponent<EmergencyVehicle>();
        var eso = new SerializedObject(ev);
        SetObjects(eso, "leftLamps", left);
        SetObjects(eso, "rightLamps", right);
        eso.FindProperty("lampOn").objectReferenceValue = blueOn;
        eso.FindProperty("lampOff").objectReferenceValue = blueOff;
        eso.FindProperty("rightOn").objectReferenceValue = redOn;
        eso.FindProperty("rightOff").objectReferenceValue = redOff;
        eso.FindProperty("flash").objectReferenceValue = flash;
        eso.ApplyModifiedPropertiesWithoutUndo();
        return Finish(b, L, W, H, WB, R, zonesLayer, obstacleMask, so =>
        {
            so.FindProperty("speedFactor").vector2Value = new Vector2(1.3f, 1.35f);
            so.FindProperty("maxAccel").floatValue = 3.2f;
            so.FindProperty("emergency").boolValue = true;
        }, PolicePath);
    }
}
