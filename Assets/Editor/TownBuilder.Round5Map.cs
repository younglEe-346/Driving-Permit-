using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Round 5 map: the town becomes a floating island. A big rock hangs under it (Blender), clouds
/// drift around it, the outskirts are filled with buildings, a river with a bridge cuts the south,
/// a tunnel goes through a rocky hill in the east, and Blender props decorate the streets
/// (bus shelters, market stalls, a fountain). A second petrol station sits on the east highway.
/// </summary>
public static partial class TownBuilder
{
    const string PropsFolder = "Assets/Models/Props";

    // island: x -320..320, z -270..350 (the river cuts the south)
    const float IslandHalfX = 320f, IslandMinZ = -270f, IslandMaxZ = 350f;
    static readonly Rect RiverRect = new Rect(-243f, IslandMinZ, 26f, IslandMaxZ - IslandMinZ);   // N-S river on the west side
    static readonly float[] BridgeZ = { -245f, 0f, 190f, 320f };                                  // ring south, Boulevard, North Road, ring north
    static readonly Rect TestGroundRect = new Rect(-46f, -226f, 92f, 64f);                      // the exam's hill start / parallel parking pad
    static readonly Rect HillArea = new Rect(214f, -24f, 76f, 48f);
    static readonly Rect StationArea = new Rect(198f, -26f, 30f, 20f);
    static readonly Vector3 Station2 = new Vector3(213f, 0f, -17f);
    static Collider pumpArea2;

    static void Round5Materials()
    {
        Mat("Rock", new Color(0.5f, 0.44f, 0.38f), 0.08f, new Color(0.5f, 0.42f, 0.35f));
        Mats["Rock"].SetFloat("_Cull", 0f);
        // the underside of the island: lit with flat facets (see Prop), two-sided, a little self-light so no face goes black
        Mat("RockUnder", new Color(0.52f, 0.43f, 0.34f), 0.0f, new Color(0.07f, 0.056f, 0.045f));
        Mats["RockUnder"].SetFloat("_Cull", 0f);
        EditorUtility.SetDirty(Mats["Rock"]); EditorUtility.SetDirty(Mats["RockUnder"]);          // two-sided: no holes seen from below
        Mat("Wood", new Color(0.5f, 0.34f, 0.2f), 0.15f);
        Mat("AwningA", new Color(0.85f, 0.15f, 0.12f), 0.2f);
        Mat("AwningB", new Color(0.96f, 0.94f, 0.88f), 0.2f);
        Mat("FruitR", new Color(0.8f, 0.1f, 0.08f), 0.3f);
        Mat("FruitG", new Color(0.3f, 0.65f, 0.15f), 0.3f);
        Mat("FruitY", new Color(0.95f, 0.78f, 0.15f), 0.3f);
        Mat("TunnelLamp", new Color(1f, 0.92f, 0.7f), 0.5f, new Color(3f, 2.6f, 1.6f));
        Mat("Bird", new Color(0.08f, 0.08f, 0.1f), 0.1f);
        Mat("Cloud", new Color(0.96f, 0.97f, 1f), 0.05f, new Color(0.55f, 0.57f, 0.62f));
        Mat("Hill", new Color(0.3f, 0.45f, 0.24f), 0.05f);
        Mat("River", new Color(0.12f, 0.42f, 0.62f), 0.7f, new Color(0.03f, 0.12f, 0.2f));
        Mat("Concrete", new Color(0.55f, 0.55f, 0.53f), 0.1f);
    }

    /// <summary>An FBX prop from Blender, with the town materials given by each part's name prefix (Material__part).</summary>
    static GameObject Prop(string file, Transform parent, Vector3 pos, Quaternion rot, Vector3? scale = null, bool collide = false)
    {
        if (file == "island_rock" && AssetImporter.GetAtPath($"{PropsFolder}/{file}.fbx") is ModelImporter mi && (mi.importNormals != ModelImporterNormals.Calculate || mi.normalSmoothingAngle > 0f))
        {
            mi.importNormals = ModelImporterNormals.Calculate;      // the Blender normals of the rock shell are not reliable
            mi.normalSmoothingAngle = 0f;                           // flat facets: it reads as rock, not as a brown blob
            mi.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsFolder}/{file}.fbx");
        Require(model, $"{file}.fbx");
        GameObject go = Object.Instantiate(model, parent, false);
        go.name = file;
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale ?? Vector3.one;
        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            string key = r.name.Contains("__") ? r.name.Substring(0, r.name.IndexOf("__")) : r.name;
            if (Mats.TryGetValue(key, out Material m)) r.sharedMaterial = m;
            if (collide) r.gameObject.AddComponent<MeshCollider>();
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
        }
        return go;
    }

    // ------------------------------------------------------------------ ground, rock, river, clouds

    static void BuildGroundRound5()
    {
        Transform g = Group("Island");
        float midZ = (IslandMinZ + IslandMaxZ) * 0.5f, lenZ = IslandMaxZ - IslandMinZ;
        float east = RiverRect.xMax, west = RiverRect.xMin;
        Prim(PrimitiveType.Cube, "Ground", g, new Vector3((east + IslandHalfX) * 0.5f, -0.5f, midZ), new Vector3(IslandHalfX - east, 1f, lenZ), "Grass", keepCollider: true);
        Prim(PrimitiveType.Cube, "Ground west of the river", g, new Vector3((west - IslandHalfX) * 0.5f, -0.5f, midZ), new Vector3(west + IslandHalfX, 1f, lenZ), "Grass", keepCollider: true);

        // the river: bed, water almost up to the banks, and a bridge wherever a road crosses
        float rx = RiverRect.center.x, rw = RiverRect.width;
        Prim(PrimitiveType.Cube, "River bed", g, new Vector3(rx, -2.5f, midZ), new Vector3(rw, 1f, lenZ), "Rock", keepCollider: true);
        Prim(PrimitiveType.Cube, "River", g, new Vector3(rx, -0.45f, midZ), new Vector3(rw, 0.05f, lenZ), "River");
        foreach (float bz in BridgeZ)
        {
            Prim(PrimitiveType.Cube, "Bridge deck", g, new Vector3(rx, -0.5f, bz), new Vector3(rw + 2f, 1f, 14f), "Concrete", keepCollider: true);
            foreach (float sz in new[] { -1f, 1f })                // bridge parapets, solid
                Prim(PrimitiveType.Cube, "Bridge rail", g, new Vector3(rx, 0.55f, bz + sz * 6.9f), new Vector3(rw + 2f, 1.1f, 0.3f), "Concrete", keepCollider: true);
        }
        // low walls along both banks (a car cannot roll into the river), open at the bridges
        var gaps = new List<float>(BridgeZ);
        gaps.Sort();
        foreach (float bx in new[] { west - 0.3f, east + 0.3f })
        {
            float z0 = IslandMinZ;
            for (int i = 0; i <= gaps.Count; i++)
            {
                float z1 = i < gaps.Count ? gaps[i] - 7f : IslandMaxZ;
                if (z1 > z0) Prim(PrimitiveType.Cube, "Bank wall", g, new Vector3(bx, 0.45f, (z0 + z1) * 0.5f), new Vector3(0.5f, 0.9f, z1 - z0), "Concrete", keepCollider: true);
                if (i < gaps.Count) z0 = gaps[i] + 7f;
            }
        }

        // visible low barrier all round the island's edge (no driving into the void)
        foreach (float side in new[] { -1f, 1f })
        {
            Prim(PrimitiveType.Cube, "Edge barrier", g, new Vector3(side * (IslandHalfX - 3f), 0.55f, midZ), new Vector3(1f, 1.1f, lenZ - 4f), "Concrete", keepCollider: true);
            Prim(PrimitiveType.Cube, "Edge barrier", g, new Vector3(0f, 0.55f, side < 0 ? IslandMinZ + 3f : IslandMaxZ - 3f), new Vector3(IslandHalfX * 2f - 4f, 1.1f, 1f), "Concrete", keepCollider: true);
        }
        // invisible walls on the island's edge
        EdgeWall(g, new Vector3(-IslandHalfX, 5f, midZ), new Vector3(2f, 10f, lenZ));
        EdgeWall(g, new Vector3(IslandHalfX, 5f, midZ), new Vector3(2f, 10f, lenZ));
        EdgeWall(g, new Vector3(0f, 5f, IslandMaxZ), new Vector3(IslandHalfX * 2f, 10f, 2f));
        EdgeWall(g, new Vector3(0f, 5f, IslandMinZ), new Vector3(IslandHalfX * 2f, 10f, 2f));

        // the rock under the floating city (Blender), scaled to the island
        float rockX = IslandHalfX - 4f, rzs = lenZ * 0.5f - 4f;
        GameObject rock = Prop("island_rock", g, new Vector3(0f, -0.95f, midZ), Quaternion.identity, new Vector3(rockX, 150f, rzs));
        foreach (MeshRenderer rr in rock.GetComponentsInChildren<MeshRenderer>()) { rr.sharedMaterial = Mats["RockUnder"]; rr.receiveShadows = false; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }

        // clouds drifting around and below the island
        var r = new System.Random(31);
        for (int i = 0; i < 26; i++)
        {
            float a = i / 26f * Mathf.PI * 2f + (float)r.NextDouble() * 0.2f;
            float rad = 380f + (float)r.NextDouble() * 220f;
            var pos = new Vector3(Mathf.Cos(a) * rad, -50f - (float)r.NextDouble() * 140f, midZ + Mathf.Sin(a) * rad * 0.85f);
            var sc = new Vector3(70f + (float)r.NextDouble() * 90f, 12f + (float)r.NextDouble() * 10f, 45f + (float)r.NextDouble() * 50f);
            for (int k = 0; k < 4; k++)
            {
                var off = new Vector3((k - 1.5f) * sc.x * 0.28f, (float)r.NextDouble() * 4f, ((float)r.NextDouble() - 0.5f) * sc.z * 0.4f);
                float f = k == 1 || k == 2 ? 1f : 0.65f;
                GameObject c = Prim(PrimitiveType.Sphere, "Cloud", g, pos + off, new Vector3(sc.x * 0.5f * f, sc.y * 1.5f * f, sc.z * 0.7f * f), "Cloud");
                c.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(c, StaticEditorFlags.BatchingStatic);
            }
        }
    }

    static void EdgeWall(Transform parent, Vector3 pos, Vector3 size)
    {
        var go = new GameObject("Edge wall");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.AddComponent<BoxCollider>().size = size;
    }

    // ------------------------------------------------------------------ roads, tunnel, station, props

    static void BuildRound5Map()
    {
        Transform m = Group("Round 5 map");
        busStops.Clear();

        // tunnel through a rocky hill on the east highway: five 10 m sections along x, a portal at each end
        float x0 = 225f;
        for (int i = 0; i < 5; i++)
            Prop("tunnel_section", m, new Vector3(x0 + i * 10f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f), collide: true);
        Prop("tunnel_portal", m, new Vector3(x0, 0f, 0f), Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(0f, 180f, 0f), collide: true);
        Prop("tunnel_portal", m, new Vector3(x0 + 50f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, 180f, 0f), collide: true);
        // the hill itself (no collider: the tunnel walls and roof are solid)
        // terraced mound: nothing inside the tunnel opening (|z| < 7.2, y < 7.4)
        foreach (float sz in new[] { -1f, 1f })
        {
            Prim(PrimitiveType.Cube, "Hill side", m, new Vector3(x0 + 25f, 4.5f, sz * 14.5f), new Vector3(48f, 9f, 14.6f), "Rock");
            Prim(PrimitiveType.Cube, "Hill side step", m, new Vector3(x0 + 25f, 3f, sz * 25f), new Vector3(40f, 6f, 8f), "Rock");
            Prim(PrimitiveType.Cube, "Hill grass step", m, new Vector3(x0 + 25f, 6.4f, sz * 25f), new Vector3(40.4f, 0.8f, 8.4f), "Hill");
        }
        Prim(PrimitiveType.Cube, "Hill roof", m, new Vector3(x0 + 25f, 10.2f, 0f), new Vector3(46f, 5.6f, 30f), "Rock");
        Prim(PrimitiveType.Cube, "Hill grass", m, new Vector3(x0 + 25f, 13.3f, 0f), new Vector3(46.4f, 0.8f, 30.4f), "Hill");
        Prim(PrimitiveType.Cube, "Hill crest", m, new Vector3(x0 + 25f, 15f, 0f), new Vector3(30f, 2.6f, 18f), "Hill");
        for (int i = 0; i < 9; i++)
        {
            var r = new System.Random(200 + i);
            Tree(m, new Vector3(x0 + 12f + i * 3.4f, 16.3f, -6f + (float)r.NextDouble() * 12f), r);
        }

        // second petrol station: apron, island, pumps, canopy (re-uses the first station's design)
        Prim(PrimitiveType.Cube, "Station apron", m, new Vector3(213f, 0.015f, -15.5f), new Vector3(28f, 0.02f, 17f), "Asphalt");
        pumpArea2 = BuildFuelStationAt(m, Station2, "Fuel station (highway)");

        // bus shelters on the Boulevard, facing the road
        foreach (float x in new[] { -70f, -33f, 46f, 112f })
        {
            Prop("bus_shelter", m, new Vector3(x, 0f, 7.6f), Quaternion.Euler(0f, 180f, 0f));
            Prop("bus_shelter", m, new Vector3(x + 9f, 0f, -7.6f), Quaternion.identity);
            BusStopAt(m, new Vector3(x, 0f, 5.5f), Vector3.back);
            BusStopAt(m, new Vector3(x + 9f, 0f, -5.5f), Vector3.forward);
        }
        // fountain in the park and a row of market stalls on the park's south path
        Prop("fountain", m, new Vector3(8f, 0f, 163f), Quaternion.identity);
        for (int i = 0; i < 4; i++)
            Prop("market_stall", m, new Vector3(-46f + i * 4f, 0f, 172.5f), Quaternion.Euler(0f, 180f, 0f));
        // birds over the park and the roundabout
        GameObject birdModel = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsFolder}/bird.fbx");
        var flock = new GameObject("Birds");
        flock.transform.SetParent(m, false);
        var bf = flock.AddComponent<BirdFlock>();
        Set(bf, "birdModel", Require(birdModel, "bird.fbx"));
        SetV2(bf, "centre", new Vector2(0f, 150f));
        var matSo = new SerializedObject(bf);
        matSo.FindProperty("material").objectReferenceValue = Mats["Bird"];
        matSo.ApplyModifiedPropertiesWithoutUndo();
    }

    static readonly List<BusStop> busStops = new List<BusStop>();

    static void BusStopAt(Transform parent, Vector3 pos, Vector3 facing)
    {
        var go = new GameObject("Bus stop queue");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        var b = go.AddComponent<BusStop>();
        var so = new SerializedObject(b);
        so.FindProperty("facing").vector3Value = facing;
        so.ApplyModifiedPropertiesWithoutUndo();
        busStops.Add(b);
    }

    /// <summary>The fuel station design, at any place (first one: the car park).</summary>
    static Collider BuildFuelStationAt(Transform parent, Vector3 c, string stationName)
    {
        Transform p = new GameObject(stationName).transform;
        p.SetParent(parent, false);
        Prim(PrimitiveType.Cube, "Island", p, c + new Vector3(0f, 0.075f, 0f), new Vector3(6.5f, 0.15f, 1.3f), "Kerb", keepCollider: true);
        foreach (float dx in new[] { -1.8f, 1.8f })
        {
            GameObject pump = Prim(PrimitiveType.Cube, "Pump", p, c + new Vector3(dx, 0.95f, 0f), new Vector3(0.75f, 1.6f, 0.5f), "Line", keepCollider: true);
            Prim(PrimitiveType.Cube, "Pump band", pump.transform, new Vector3(0f, 0.32f, 0f), new Vector3(1.02f, 0.18f, 1.04f), "SignBlue");
            Prim(PrimitiveType.Cube, "Pump screen", pump.transform, new Vector3(0f, 0.1f, 0.52f), new Vector3(0.6f, 0.12f, 0.04f), "Glass");
            Prim(PrimitiveType.Cube, "Pump screen", pump.transform, new Vector3(0f, 0.1f, -0.52f), new Vector3(0.6f, 0.12f, 0.04f), "Glass");
        }
        foreach (float dx in new[] { -3f, 3f })
            Prim(PrimitiveType.Cube, "Canopy post", p, c + new Vector3(dx, 2.3f, 0f), new Vector3(0.3f, 4.3f, 0.3f), "Pole", keepCollider: true);
        Prim(PrimitiveType.Cube, "Canopy", p, c + new Vector3(0f, 4.55f, 0f), new Vector3(10f, 0.3f, 8f), "Line");
        Prim(PrimitiveType.Cube, "Canopy band", p, c + new Vector3(0f, 4.55f, 0f), new Vector3(10.06f, 0.18f, 8.06f), "SignBlue");
        var area = new GameObject("Pump area").AddComponent<BoxCollider>();
        area.transform.SetParent(p, false);
        area.transform.position = c + new Vector3(0f, 1f, 0f);
        area.size = new Vector3(9f, 3f, 9f);
        area.isTrigger = true;
        area.gameObject.layer = zonesLayer;
        return area;
    }

    static void OuterBlocks(Transform b)
    {
        // east and west outskirts
        Block(b, 206f, -150f, 292f, -28f);
        Block(b, 206f, 28f, 292f, 270f);
        Block(b, -292f, -150f, -206f, -12f);
        Block(b, -292f, 12f, -206f, 270f);
        // corners and a far north row
        Block(b, -292f, 200f, -198f, 270f);
        Block(b, 198f, 200f, 292f, 270f);
        Block(b, -280f, 276f, 280f, 312f);
        // south: north of the exam pad and between the south blocks (not on the pad), and south of the ring road
        Block(b, -151f, 118f, -133f, 190f);                  // the empty strip between West Street and Mill Street (map sketch)
        Block(b, -292f, -176f, -50f, -154f);
        Block(b, 50f, -176f, 292f, -154f);
        Block(b, -292f, -262f, 292f, -252f);
    }
}
