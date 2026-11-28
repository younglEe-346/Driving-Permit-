using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the AI traffic for TownBuilder:
///   * the lane network, generated from the same road segments that lay the asphalt, so it always
///     matches the town: two one-way lanes per road (right-hand traffic, 2 m from the centre line),
///     curved connectors through every junction and corner, U-turns at dead ends and an anticlockwise
///     ring round the roundabout. Approach lanes learn their traffic light or STOP sign from the
///     stop lines already in the scene, and their speed limit from the speed zones;
///   * the traffic cars: the low-poly car in six colours, without the driving-school sign;
///   * the "Traffic" object with the network and the spawner.
/// </summary>
public static partial class TrafficBuilder
{
    const string Folder = "Assets/Generated/Traffic";
    const string PalettePath = "Assets/Models/Car/car_palette.png";
    const string CarModelPath = "Assets/Models/Car/LowPolyCar.prefab";
    const string LampFolder = "Assets/Generated/Materials/";
    const float LaneOffset = 2f;
    const float JunctionHalf = 4f;           // segment ends stop 4 m short of the junction centre
    const float TurnLateralAccel = 3.5f;     // m/s² allowed in bends (sets the speed of curved lanes)
    static readonly Vector2 RoundaboutCentre = new Vector2(0f, 110f);
    const float RingRadius = 14f;

    static readonly (string name, Color body)[] Colours =
    {
        ("Red", new Color(0.72f, 0.10f, 0.10f)),
        ("White", new Color(0.90f, 0.90f, 0.88f)),
        ("Graphite", new Color(0.16f, 0.17f, 0.19f)),
        ("Silver", new Color(0.62f, 0.64f, 0.67f)),
        ("Green", new Color(0.14f, 0.38f, 0.22f)),
        ("Yellow", new Color(0.92f, 0.70f, 0.12f)),
    };

    sealed class LaneB
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        public readonly List<int> Next = new List<int>();
        public float SpeedKmh = 50f;
        public int Junction = -1;
        public int Turn;
        public bool StopSign;
        public TrafficLight Light;
        public float StopAt;
        public float Length
        {
            get { float l = 0f; for (int i = 1; i < Points.Count; i++) l += Vector2.Distance(Points[i - 1], Points[i]); return l; }
        }
        public Vector2 Start => Points[0];
        public Vector2 End => Points[Points.Count - 1];
        public Vector2 EndDir => (End - Points[Points.Count - 2]).normalized;
        public Vector2 StartDir => (Points[1] - Start).normalized;
    }

    /// <summary>One end of a road segment, where it meets a junction.</summary>
    struct RoadEnd
    {
        public Vector2 Centre;       // junction centre (4 m beyond the segment end)
        public Vector2 Outward;      // from the road into the junction
        public int Incoming;         // lane arriving here
        public int Outgoing;         // lane leaving from here
    }

    public static GameObject Build(Transform parent, IReadOnlyList<(Vector2 a, Vector2 b)> segments, CarState player,
                                   DayNightCycle dayNight, int zonesLayer, int wheelsLayer, int minimapLayer, int count)
    {
        var lanes = new List<LaneB>();
        var junctions = new List<TrafficNetwork.Junction>();
        BuildLanes(segments, lanes, junctions);
        AttachStopControls(lanes);
        ApplySpeedZones(lanes);

        var go = new GameObject("Traffic");
        go.transform.SetParent(parent, false);
        var network = go.AddComponent<TrafficNetwork>();
        var so = new SerializedObject(network);
        SerializedProperty arr = so.FindProperty("lanes");
        arr.arraySize = lanes.Count;
        for (int i = 0; i < lanes.Count; i++)
        {
            LaneB l = lanes[i];
            SerializedProperty e = arr.GetArrayElementAtIndex(i);
            SerializedProperty pts = e.FindPropertyRelative("points");
            pts.arraySize = l.Points.Count;
            for (int k = 0; k < l.Points.Count; k++) pts.GetArrayElementAtIndex(k).vector2Value = l.Points[k];
            SerializedProperty nx = e.FindPropertyRelative("next");
            nx.arraySize = l.Next.Count;
            for (int k = 0; k < l.Next.Count; k++) nx.GetArrayElementAtIndex(k).intValue = l.Next[k];
            e.FindPropertyRelative("speedKmh").floatValue = l.SpeedKmh;
            e.FindPropertyRelative("junction").intValue = l.Junction;
            e.FindPropertyRelative("turn").intValue = l.Turn;
            e.FindPropertyRelative("stopSign").boolValue = l.StopSign;
            e.FindPropertyRelative("trafficLight").objectReferenceValue = l.Light;
            e.FindPropertyRelative("stopAt").floatValue = l.StopAt;
        }
        SerializedProperty js = so.FindProperty("junctions");
        js.arraySize = junctions.Count;
        for (int i = 0; i < junctions.Count; i++)
        {
            js.GetArrayElementAtIndex(i).FindPropertyRelative("centre").vector2Value = junctions[i].centre;
            js.GetArrayElementAtIndex(i).FindPropertyRelative("radius").floatValue = junctions[i].radius;
        }
        so.FindProperty("player").objectReferenceValue = player;
        so.FindProperty("dayNight").objectReferenceValue = dayNight;
        so.FindProperty("roadHeight").floatValue = 0.6f;     // car root height at rest (see CarModelSetup)
        so.ApplyModifiedPropertiesWithoutUndo();

        int obstacleMask = ~((1 << zonesLayer) | (1 << wheelsLayer) | (1 << 5) | (1 << minimapLayer));
        AICar[] cars = MakeCarPrefabs(zonesLayer, obstacleMask);
        // Round 3: one city bus joins the traffic (prefabs are used in turn, so a bus is car #N)
        var prefabs = new AICar[cars.Length + 1];
        cars.CopyTo(prefabs, 0);
        prefabs[cars.Length] = MakeBusPrefab(zonesLayer, obstacleMask);

        var spawner = go.AddComponent<TrafficSpawner>();
        var sso = new SerializedObject(spawner);
        sso.FindProperty("network").objectReferenceValue = network;
        SerializedProperty pf = sso.FindProperty("prefabs");
        pf.arraySize = prefabs.Length;
        for (int i = 0; i < prefabs.Length; i++) pf.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];
        sso.FindProperty("count").intValue = count;
        sso.ApplyModifiedPropertiesWithoutUndo();

        int connectors = 0, stops = 0, lights = 0;
        foreach (LaneB l in lanes) { if (l.Junction >= 0 || l.Turn != 0) connectors++; if (l.StopSign) stops++; if (l.Light != null) lights++; }
        Debug.Log($"[TrafficBuilder] {lanes.Count} lanes ({connectors} junction/turn lanes), {junctions.Count} junctions, " +
                  $"{lights} lanes with lights, {stops} with STOP signs, {prefabs.Length} car colours, {count} cars.");
        return go;
    }

    // ------------------------------------------------------------------ lane graph

    static Vector2 Right(Vector2 d) => new Vector2(d.y, -d.x);

    static int Add(List<LaneB> lanes, LaneB l) { lanes.Add(l); return lanes.Count - 1; }

    static void BuildLanes(IReadOnlyList<(Vector2 a, Vector2 b)> segments, List<LaneB> lanes, List<TrafficNetwork.Junction> junctions)
    {
        var ends = new List<RoadEnd>();
        foreach (var (a, b) in segments)
        {
            Vector2 d = (b - a).normalized;
            Vector2 r = Right(d) * LaneOffset;
            var f = new LaneB(); f.Points.Add(a + r); f.Points.Add(b + r);
            var bk = new LaneB(); bk.Points.Add(b - r); bk.Points.Add(a - r);
            int fi = Add(lanes, f), bi = Add(lanes, bk);
            ends.Add(new RoadEnd { Centre = b + d * JunctionHalf, Outward = d, Incoming = fi, Outgoing = bi });
            ends.Add(new RoadEnd { Centre = a - d * JunctionHalf, Outward = -d, Incoming = bi, Outgoing = fi });
        }

        // Roundabout arms are handled apart; group the other ends by junction centre.
        var arms = new List<RoadEnd>();
        var groups = new List<List<RoadEnd>>();
        foreach (RoadEnd e in ends)
        {
            if (Vector2.Distance(e.Centre, RoundaboutCentre) < 20f) { arms.Add(e); continue; }
            List<RoadEnd> g = groups.Find(x => Vector2.Distance(x[0].Centre, e.Centre) < 0.5f);
            if (g == null) groups.Add(g = new List<RoadEnd>());
            g.Add(e);
        }

        foreach (List<RoadEnd> g in groups)
        {
            if (g.Count == 1) { UTurn(lanes, g[0]); continue; }
            int junction = -1;
            if (g.Count >= 3)
            {
                junction = junctions.Count;
                junctions.Add(new TrafficNetwork.Junction { centre = g[0].Centre, radius = 6.5f });
            }
            foreach (RoadEnd from in g)
                foreach (RoadEnd to in g)
                {
                    if (to.Outgoing == from.Outgoing) continue;              // no U-turn in a junction
                    int c = Add(lanes, Connector(lanes[from.Incoming], lanes[to.Outgoing], junction));
                    lanes[from.Incoming].Next.Add(c);
                    lanes[c].Next.Add(to.Outgoing);
                }
        }

        if (arms.Count > 0) Roundabout(lanes, arms, junctions);
    }

    /// <summary>A curve from the end of one lane to the start of another (quadratic Bezier through their crossing point).</summary>
    static LaneB Connector(LaneB from, LaneB to, int junction)
    {
        var l = new LaneB { Junction = junction };
        Vector2 p = from.End, din = from.EndDir, q = to.Start, dout = to.StartDir;
        float cross = din.x * dout.y - din.y * dout.x;
        if (Mathf.Abs(cross) < 0.05f)
        {
            l.Points.Add(p); l.Points.Add(q);
            l.SpeedKmh = Mathf.Min(40f, from.SpeedKmh);
            return l;
        }
        Vector2 corner = LineCross(p, din, q, dout);
        Bezier(l.Points, p, corner, q);
        float radius = Mathf.Min(Vector2.Distance(p, corner), Vector2.Distance(q, corner));
        l.SpeedKmh = Mathf.Clamp(Mathf.Sqrt(TurnLateralAccel * radius) * 3.6f, 8f, 30f);
        l.Turn = cross > 0f ? -1 : 1;     // x-z seen from above: positive cross = turning left
        return l;
    }

    static Vector2 LineCross(Vector2 p, Vector2 dp, Vector2 q, Vector2 dq)
    {
        // p + t·dp = q + u·dq
        float den = dp.x * dq.y - dp.y * dq.x;
        float t = ((q.x - p.x) * dq.y - (q.y - p.y) * dq.x) / den;
        return p + dp * t;
    }

    static void Bezier(List<Vector2> pts, Vector2 a, Vector2 c, Vector2 b)
    {
        float approx = Vector2.Distance(a, c) + Vector2.Distance(c, b);
        int n = Mathf.Max(4, Mathf.CeilToInt(approx / 1f));
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            pts.Add((1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b);
        }
    }

    /// <summary>Dead end: the lanes stop 2.5 m short of the end of the road and join with a half circle.</summary>
    static void UTurn(List<LaneB> lanes, RoadEnd e)
    {
        LaneB inl = lanes[e.Incoming], outl = lanes[e.Outgoing];
        Vector2 roadEnd = e.Centre - e.Outward * JunctionHalf;
        Vector2 centre = roadEnd - e.Outward * 2.5f;
        Vector2 r = Right(e.Outward);
        inl.Points[inl.Points.Count - 1] = centre + r * LaneOffset;
        outl.Points[0] = centre - r * LaneOffset;
        var u = new LaneB { SpeedKmh = 9f, Turn = -1 };
        const int n = 10;
        for (int i = 0; i <= n; i++)
        {
            float t = Mathf.PI * i / n;
            u.Points.Add(centre + r * (LaneOffset * Mathf.Cos(t)) + e.Outward * (LaneOffset * Mathf.Sin(t)));
        }
        int ui = Add(lanes, u);
        inl.Next.Add(ui);
        u.Next.Add(e.Outgoing);
    }

    static Vector2 Ring(float deg) => RoundaboutCentre + new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)) * RingRadius;
    static Vector2 RingTangent(float deg) => new Vector2(-Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));   // anticlockwise

    /// <summary>Anticlockwise ring (right-hand traffic): enter 30° after the arm, leave 30° before it.</summary>
    static void Roundabout(List<LaneB> lanes, List<RoadEnd> arms, List<TrafficNetwork.Junction> junctions)
    {
        int junction = junctions.Count;
        junctions.Add(new TrafficNetwork.Junction { centre = RoundaboutCentre, radius = 19f });

        // Ring nodes: (angle, arm, isEntry).
        var nodes = new List<(float angle, int arm, bool entry)>();
        var armAngles = new float[arms.Count];
        for (int k = 0; k < arms.Count; k++)
        {
            Vector2 toArm = arms[k].Centre - RoundaboutCentre;
            armAngles[k] = Mathf.Atan2(toArm.y, toArm.x) * Mathf.Rad2Deg;
            nodes.Add((Norm(armAngles[k] + 30f), k, true));
            nodes.Add((Norm(armAngles[k] - 30f), k, false));
        }
        nodes.Sort((x, y) => x.angle.CompareTo(y.angle));

        // Arc i runs from node i to node i+1.
        var arcs = new int[nodes.Count];
        float ringKmh = Mathf.Sqrt(TurnLateralAccel * RingRadius) * 3.6f;
        for (int i = 0; i < nodes.Count; i++)
        {
            float a0 = nodes[i].angle, a1 = nodes[(i + 1) % nodes.Count].angle;
            if (a1 <= a0) a1 += 360f;
            var arc = new LaneB { Junction = junction, SpeedKmh = ringKmh };
            int n = Mathf.Max(3, Mathf.CeilToInt((a1 - a0) * Mathf.Deg2Rad * RingRadius / 1.5f));
            for (int s = 0; s <= n; s++) arc.Points.Add(Ring(Mathf.Lerp(a0, a1, s / (float)n)));
            arcs[i] = Add(lanes, arc);
        }
        for (int i = 0; i < nodes.Count; i++)
        {
            int next = (i + 1) % nodes.Count;
            lanes[arcs[i]].Next.Add(arcs[next]);            // keep going round
        }

        for (int i = 0; i < nodes.Count; i++)
        {
            var (angle, k, entry) = nodes[i];
            Vector2 ringPoint = Ring(angle), tangent = RingTangent(angle);
            if (entry)
            {
                LaneB approach = lanes[arms[k].Incoming];
                var c = new LaneB { Junction = junction, SpeedKmh = 20f, Turn = 1 };
                Bezier(c.Points, approach.End, LineCross(approach.End, approach.EndDir, ringPoint, tangent), ringPoint);
                int ci = Add(lanes, c);
                approach.Next.Add(ci);
                c.Next.Add(arcs[i]);
            }
            else
            {
                LaneB leave = lanes[arms[k].Outgoing];
                var c = new LaneB { Junction = junction, SpeedKmh = 20f, Turn = 1 };
                Bezier(c.Points, ringPoint, LineCross(ringPoint, tangent, leave.Start, leave.StartDir), leave.Start);
                int ci = Add(lanes, c);
                int before = (i - 1 + nodes.Count) % nodes.Count;       // the arc arriving at this node
                lanes[arcs[before]].Next.Add(ci);
                c.Next.Add(arms[k].Outgoing);
            }
        }
    }

    static float Norm(float deg) { deg %= 360f; return deg < 0f ? deg + 360f : deg; }

    // ------------------------------------------------------------------ stop lines, lights, speed limits

    static void AttachStopControls(List<LaneB> lanes)
    {
        var lightLines = Object.FindObjectsByType<TrafficLightLine>(FindObjectsSortMode.None);
        var stopLines = Object.FindObjectsByType<StopLine>(FindObjectsSortMode.None);
        foreach (LaneB l in lanes)
        {
            if (l.Junction >= 0 || l.Turn != 0 || l.Points.Count != 2) continue;     // straight road lanes only
            Vector2 end = l.End, dir = l.EndDir;
            foreach (TrafficLightLine t in lightLines)
                if (Matches(t.transform, end, dir, out float back)) { l.Light = t.Light; l.StopAt = l.Length - back; }
            foreach (StopLine s in stopLines)
                if (Matches(s.transform, end, dir, out float back)) { l.StopSign = true; l.StopAt = l.Length - back; }
        }
    }

    /// <summary>Is this line trigger across the end of a lane going <paramref name="dir"/>? <paramref name="back"/> = metres before the end.</summary>
    static bool Matches(Transform line, Vector2 laneEnd, Vector2 dir, out float back)
    {
        Vector3 f = line.forward;
        Vector2 fwd = new Vector2(f.x, f.z);
        // The trigger box sits 0.25 m past the painted line.
        Vector2 linePos = new Vector2(line.position.x, line.position.z) - fwd * 0.25f;
        back = Vector2.Dot(laneEnd - linePos, dir);
        Vector2 side = (laneEnd - linePos) - dir * back;
        return Vector2.Dot(fwd, dir) > 0.9f && side.magnitude < 1f && back > -0.5f && back < 4f;
    }

    static void ApplySpeedZones(List<LaneB> lanes)
    {
        var zones = new List<(Rect rect, float limit)>();
        foreach (SpeedZone z in Object.FindObjectsByType<SpeedZone>(FindObjectsSortMode.None))
        {
            var box = z.GetComponent<BoxCollider>();
            if (box == null) continue;
            Vector3 c = z.transform.TransformPoint(box.center);
            Vector3 size = Vector3.Scale(box.size, z.transform.lossyScale);
            float limit = new SerializedObject(z).FindProperty("limitKmh").floatValue;
            zones.Add((new Rect(c.x - size.x * 0.5f, c.z - size.z * 0.5f, size.x, size.z), limit));
        }
        foreach (LaneB l in lanes)
        {
            if (l.Junction >= 0 || l.Turn != 0 || l.Points.Count != 2) continue;
            Vector2 mid = (l.Start + l.End) * 0.5f;
            float limit = 50f;
            bool found = false;
            foreach (var (rect, zl) in zones)
                if (rect.Contains(mid)) { limit = found ? Mathf.Min(limit, zl) : zl; found = true; }
            l.SpeedKmh = limit;
        }
        // Straight connectors copy the speed of the lane that leads into them (they were made before the zones).
        foreach (LaneB l in lanes)
            foreach (int n in l.Next)
                if (lanes[n].Turn == 0 && lanes[n].Points.Count == 2 && lanes[n].Junction >= 0)
                    lanes[n].SpeedKmh = Mathf.Min(40f, l.SpeedKmh);
    }

    // ------------------------------------------------------------------ cars

    static AICar[] MakeCarPrefabs(int zonesLayer, int obstacleMask)
    {
        EnsureFolder(Folder);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(CarModelPath);
        if (model == null) throw new InvalidOperationException("[TrafficBuilder] missing " + CarModelPath);
        Material lampOff = Lamp("TailLamp"), tailOn = Lamp("TailGlow"), brakeOn = Lamp("BrakeOn");

        var result = new List<AICar>();
        foreach (var (colourName, body) in Colours)
        {
            Material paint = PaintMaterial(colourName, body);
            var root = new GameObject("AICar_" + colourName);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            instance.name = "Model";
            TownBuilder.StripCockpit(instance);
            Transform M(string n)
            {
                Transform t = instance.transform.Find(n);
                if (t == null) throw new InvalidOperationException("[TrafficBuilder] LowPolyCar has no child " + n);
                return t;
            }

            var bounds = new Bounds();
            bool first = true;
            foreach (MeshRenderer r in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.sharedMaterial != null && r.sharedMaterial.name == "CarPalette") r.sharedMaterial = paint;
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
            }

            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var box = root.AddComponent<BoxCollider>();
            box.center = bounds.center + new Vector3(0f, 0.05f, 0f);
            box.size = bounds.size - new Vector3(0.05f, 0.1f, 0.05f);
            box.excludeLayers = 1 << zonesLayer;

            Transform fl = M("Wheel_FL"), rl = M("Wheel_RL");
            var ai = root.AddComponent<AICar>();
            var so = new SerializedObject(ai);
            so.FindProperty("halfLength").floatValue = bounds.extents.z;
            so.FindProperty("halfWidth").floatValue = bounds.extents.x;
            so.FindProperty("wheelBase").floatValue = Mathf.Abs(fl.localPosition.z - rl.localPosition.z);
            so.FindProperty("wheelRadius").floatValue = fl.GetComponent<Renderer>().bounds.extents.y;
            so.FindProperty("obstacleMask").intValue = obstacleMask;
            SetObjects(so, "wheels", M("Wheel_FL"), M("Wheel_FR"), M("Wheel_RL"), M("Wheel_RR"));
            SetObjects(so, "brakeLamps", M("TailLamp_L").GetComponent<Renderer>(), M("TailLamp_R").GetComponent<Renderer>());
            so.FindProperty("lampOff").objectReferenceValue = lampOff;
            so.FindProperty("tailOn").objectReferenceValue = tailOn;
            so.FindProperty("brakeOn").objectReferenceValue = brakeOn;
            SetObjects(so, "headlampLenses", M("HeadlampGlow_L").gameObject, M("HeadlampGlow_R").gameObject);
            SetObjects(so, "leftIndicators", M("Indicator_FL").gameObject, M("Indicator_RL").gameObject);
            SetObjects(so, "rightIndicators", M("Indicator_FR").gameObject, M("Indicator_RR").gameObject);
            so.ApplyModifiedPropertiesWithoutUndo();

            // Lamps start off (the scripts switch them on).
            foreach (string n in new[] { "HeadlampGlow_L", "HeadlampGlow_R", "Indicator_FL", "Indicator_RL", "Indicator_FR", "Indicator_RR" })
                M(n).gameObject.SetActive(false);
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = r.sharedMaterial == paint ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;

            string path = $"{Folder}/AICar_{colourName}.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            result.Add(saved.GetComponent<AICar>());
        }
        return result.ToArray();
    }

    static void SetObjects(SerializedObject so, string prop, params Object[] values)
    {
        SerializedProperty p = so.FindProperty(prop);
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    /// <summary>
    /// The car palette with cell 0 (body) repainted and the driving-school sign cells (13 red, 14 white)
    /// made transparent: an alpha-clipped material then removes the roof sign and the side stripe.
    /// </summary>
    static Material PaintMaterial(string colourName, Color body)
    {
        string texPath = $"{Folder}/car_palette_{colourName.ToLowerInvariant()}.png";
        var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        src.LoadImage(File.ReadAllBytes(PalettePath));
        const int cell = 32, grid = 8;
        Color32[] px = src.GetPixels32();
        int w = src.width;
        void Fill(int index, Color32 c)
        {
            int cx = index % grid, cy = index / grid;      // row 0 = bottom (texture space)
            for (int y = cy * cell; y < (cy + 1) * cell; y++)
                for (int x = cx * cell; x < (cx + 1) * cell; x++)
                    px[y * w + x] = c;
        }
        Fill(0, (Color32)body);
        Fill(13, new Color32(0, 0, 0, 0));
        Fill(14, new Color32(0, 0, 0, 0));
        var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(src);
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.textureType = TextureImporterType.Default;
        ti.mipmapEnabled = false;
        ti.filterMode = FilterMode.Point;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.maxTextureSize = 256;
        ti.sRGBTexture = true;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.SaveAndReimport();

        string matPath = $"{Folder}/CarPaint_{colourName}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.name = "CarPaint_" + colourName;
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.55f);
        mat.SetFloat("_Metallic", colourName == "Silver" || colourName == "Graphite" ? 0.35f : 0.1f);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Lamp(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(LampFolder + name + ".mat");
        if (m == null) throw new InvalidOperationException("[TrafficBuilder] missing " + LampFolder + name + ".mat");
        return m;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
