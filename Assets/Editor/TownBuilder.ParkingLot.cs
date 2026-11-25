using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The parking lot (reverse parking test), made to look like a real one while staying cheap:
///   * two rows of bays (back row with the coned test bay, front row of 8 with an accessible bay),
///     kerbs, an entrance, a hedge along the back;
///   * planters with low-poly trees (20-triangle crowns) and 4 lamps (lit at night by NightLights);
///   * pavements on three sides, baked into the civilians' NavMesh, lined with trees;
///   * a blue "P" sign, a pay machine and a bin at the entrance;
///   * parked vehicles: the low-poly car in the 6 traffic colours (no school sign), plus a parked
///     truck and a motorcycle on its side stand, with small random offsets so it looks lived in.
/// The test bay, its cones and its free neighbours are unchanged, so the exam is just as hard.
/// Everything static is marked for static batching; parked cars have one box collider each.
/// </summary>
public static partial class TownBuilder
{
    const string LotName = "Parking lot (reverse parking test)";
    const string TreeCrownPath = "Assets/Generated/LowPolyTreeCrown.asset";
    const float BackRowZ = -39.25f;           // centre of the back row bays (the test bay row)
    const float FrontRowZ = -11.25f;          // centre of the front row bays
    const float BayDepth = 5.5f;
    const float AccessibleBayX = -88f;

    static Transform parkingLot;
    static Mesh treeCrown;

    static readonly float[] BackRowBays = { -95f, -92f, -89f, -86f, -83f, -80f, -77f, -74f, -71f, -68f, -65f };
    static readonly float[] FrontRowBays = { -97f, -94f, -91f, -88f, -72f, -69f, -66f, -63f };

    static ParkingBay BuildParkingLot()
    {
        Transform p = Group(LotName);
        parkingLot = p;
        ExtraLamps.Clear();
        for (int i = 0; i < 3; i++) rng.Next(0, 2);   // the old cube cars drew 3 colours: keep the buildings' random sequence
        Prim(PrimitiveType.Cube, "Lot", p, new Vector3(-80f, 0.011f, -25f), new Vector3(40f, 0.02f, 34f), "Asphalt");
        Prim(PrimitiveType.Cube, "Driveway", p, new Vector3(-80f, 0.011f, -6f), new Vector3(8f, 0.02f, 6f), "Asphalt");

        // ---- back row (the test row): lines every 3 m, back line
        for (int k = -6; k <= 5; k++)
            Prim(PrimitiveType.Cube, "Bay line", p, new Vector3(-78.5f + 3f * k, LineY, BackRowZ), new Vector3(0.12f, 0.02f, BayDepth), "Line");
        Prim(PrimitiveType.Cube, "Bay back line", p, new Vector3(-80f, LineY, -41.95f), new Vector3(36f, 0.02f, 0.12f), "Line");

        // ---- front row: 4 bays each side of the entrance, backs against the north kerb
        foreach (float x0 in new[] { -98.5f, -73.5f })
        {
            for (int k = 0; k <= 4; k++)
                Prim(PrimitiveType.Cube, "Bay line", p, new Vector3(x0 + 3f * k, LineY, FrontRowZ), new Vector3(0.12f, 0.02f, BayDepth), "Line");
            Prim(PrimitiveType.Cube, "Bay back line", p, new Vector3(x0 + 6f, LineY, -8.55f), new Vector3(12f, 0.02f, 0.12f), "Line");
        }
        // Accessible bay: blue fill and a white wheelchair-style mark (a ring and a seat).
        Prim(PrimitiveType.Cube, "Accessible bay", p, new Vector3(AccessibleBayX, 0.017f, FrontRowZ), new Vector3(2.85f, 0.01f, BayDepth - 0.1f), "BayBlue");
        Prim(PrimitiveType.Cylinder, "Accessible mark", p, new Vector3(AccessibleBayX, 0.024f, FrontRowZ - 0.6f), new Vector3(1.1f, 0.004f, 1.1f), "Line");
        Prim(PrimitiveType.Cylinder, "Accessible mark hole", p, new Vector3(AccessibleBayX, 0.026f, FrontRowZ - 0.6f), new Vector3(0.8f, 0.004f, 0.8f), "BayBlue");
        Prim(PrimitiveType.Cube, "Accessible mark seat", p, new Vector3(AccessibleBayX - 0.15f, 0.028f, FrontRowZ + 0.15f), new Vector3(0.14f, 0.004f, 0.9f), "Line");

        // Driveway centre dashes and an entrance stop line.
        for (float z = -8.5f; z < -3.5f; z += 2f)
            Prim(PrimitiveType.Cube, "Driveway dash", p, new Vector3(-80f, LineY, z), new Vector3(0.12f, 0.02f, 1f), "Line");

        // ---- the test bay, framed by cones just outside its corners (unchanged)
        var bayGo = new GameObject("Test bay");
        bayGo.transform.SetParent(p, false);
        bayGo.transform.SetPositionAndRotation(new Vector3(-80f, 0f, BackRowZ), Quaternion.identity); // forward = +Z = out to the aisle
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
            GameObject cone = Prim(PrimitiveType.Cylinder, "Cone", p, new Vector3(-80f + dx, 0.38f, BackRowZ + dz), new Vector3(0.32f, 0.38f, 0.32f), "Cone");
            cone.AddComponent<MeshCollider>().convex = true; // replaces the primitive's capsule
            var rb = cone.AddComponent<Rigidbody>();
            rb.mass = 3f;
            cone.AddComponent<Cone>();
        }

        // ---- kerbs round the lot (gap for the entrance), a hedge along the back
        Prim(PrimitiveType.Cube, "Kerb", p, new Vector3(-92.05f, 0.06f, -8.1f), new Vector3(15.9f, 0.12f, 0.2f), "Kerb");
        Prim(PrimitiveType.Cube, "Kerb", p, new Vector3(-67.95f, 0.06f, -8.1f), new Vector3(15.9f, 0.12f, 0.2f), "Kerb");
        Prim(PrimitiveType.Cube, "Kerb", p, new Vector3(-100.1f, 0.06f, -25f), new Vector3(0.2f, 0.12f, 34.4f), "Kerb");
        Prim(PrimitiveType.Cube, "Kerb", p, new Vector3(-59.9f, 0.06f, -25f), new Vector3(0.2f, 0.12f, 34.4f), "Kerb");
        Prim(PrimitiveType.Cube, "Kerb", p, new Vector3(-80f, 0.06f, -42.1f), new Vector3(40.4f, 0.12f, 0.2f), "Kerb");
        Prim(PrimitiveType.Cube, "Hedge", p, new Vector3(-80f, 0.55f, -43.05f), new Vector3(40f, 1.1f, 0.9f), "LeavesDark", keepCollider: true);   // behind the back cones (z -42.5)

        // ---- planters (raised grass with a kerb) with a tree and a lamp
        Planter(p, new Vector3(-98.25f, 0f, BackRowZ), new Vector2(3.1f, BayDepth), Vector3.forward, lamp: true);
        Planter(p, new Vector3(-61.75f, 0f, BackRowZ), new Vector2(3.1f, BayDepth), Vector3.forward, lamp: true);
        Planter(p, new Vector3(-85.35f, 0f, FrontRowZ), new Vector2(2.1f, BayDepth), Vector3.back, lamp: true);
        Planter(p, new Vector3(-74.65f, 0f, FrontRowZ), new Vector2(2.1f, BayDepth), Vector3.back, lamp: true);
        Planter(p, new Vector3(-99.25f, 0f, FrontRowZ), new Vector2(1.3f, BayDepth), Vector3.back, lamp: false);

        // ---- pavements on three sides (walkable: baked into the civilians' NavMesh), trees on the grass
        Prim(PrimitiveType.Cube, "Lot pavement west", walkways, new Vector3(-101.05f, 0.015f, -25.55f), new Vector3(1.5f, 0.03f, 39.1f), "Sidewalk");
        Prim(PrimitiveType.Cube, "Lot pavement east", walkways, new Vector3(-58.95f, 0.015f, -25.55f), new Vector3(1.5f, 0.03f, 39.1f), "Sidewalk");
        Prim(PrimitiveType.Cube, "Lot pavement south", walkways, new Vector3(-80f, 0.015f, -44.35f), new Vector3(43.6f, 0.03f, 1.5f), "Sidewalk");
        var rng2 = new System.Random(41);
        for (float z = -40f; z <= -12f; z += 9.3f)
        {
            Tree(p, new Vector3(-103.6f, 0f, z), rng2);
            Tree(p, new Vector3(-56.4f, 0f, z + 4.5f), rng2);
        }
        for (float x = -96f; x <= -64f; x += 10.6f) Tree(p, new Vector3(x, 0f, -46.8f), rng2);

        // ---- entrance: blue P sign, pay machine, bin
        ParkingSign(p, new Vector3(-85.6f, 0f, -7.75f));
        GameObject machine = Prim(PrimitiveType.Cube, "Pay machine", p, new Vector3(-85.35f, 0.85f, -9.15f), new Vector3(0.55f, 1.4f, 0.45f), "Pole", keepCollider: true);
        Prim(PrimitiveType.Cube, "Pay machine screen", machine.transform, new Vector3(0.51f, 0.2f, 0f), new Vector3(0.05f, 0.18f, 0.6f), "Glass");
        Prim(PrimitiveType.Cube, "Pay machine sign", machine.transform, new Vector3(0f, 0.56f, 0f), new Vector3(1.04f, 0.12f, 1.04f), "SignBlue");
        Prim(PrimitiveType.Cylinder, "Bin", p, new Vector3(-74.65f, 0.56f, -9.1f), new Vector3(0.5f, 0.4f, 0.5f), "LeavesDark", keepCollider: true);

        foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true))
            if (r.GetComponentInParent<Cone>() == null)
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
        return bay;
    }

    static void Planter(Transform p, Vector3 centre, Vector2 size, Vector3 lampFacing, bool lamp)
    {
        GameObject bed = Prim(PrimitiveType.Cube, "Planter", p, centre + new Vector3(0f, 0.08f, 0f), new Vector3(size.x, 0.16f, size.y), "Kerb", keepCollider: true);
        Prim(PrimitiveType.Cube, "Planter grass", p, centre + new Vector3(0f, 0.165f, 0f), new Vector3(size.x - 0.3f, 0.01f, size.y - 0.3f), "Grass");
        float treeZ = lamp ? -lampFacing.z * 0.9f : 0f;
        Tree(p, centre + new Vector3(0f, 0.16f, treeZ), new System.Random((int)(centre.x * 10f + centre.z)));
        if (lamp) ExtraLamps.Add((centre + new Vector3(0f, 0.16f, lampFacing.z * (size.y * 0.5f - 0.5f)), lampFacing));
    }

    /// <summary>A low-poly tree: a cylinder trunk and one or two 20-triangle crowns (flat shaded).</summary>
    static void Tree(Transform parent, Vector3 basePos, System.Random r)
    {
        var root = new GameObject("Tree").transform;
        root.SetParent(parent, false);
        root.SetPositionAndRotation(basePos, Quaternion.Euler(0f, (float)r.NextDouble() * 360f, 0f));
        float h = 1.6f + (float)r.NextDouble() * 0.8f;
        GameObject trunk = Prim(PrimitiveType.Cylinder, "Trunk", root, new Vector3(0f, h * 0.5f, 0f), new Vector3(0.22f, h * 0.5f, 0.22f), "Bark", keepCollider: true);
        float s = 1.5f + (float)r.NextDouble() * 0.7f;
        Crown(root, new Vector3(0f, h + s * 0.55f, 0f), new Vector3(s, s * 1.1f, s), r.NextDouble() < 0.5 ? "Leaves" : "LeavesDark");
        if (r.NextDouble() < 0.6)
            Crown(root, new Vector3(0.35f, h + s * 1.25f, -0.2f), new Vector3(s * 0.65f, s * 0.7f, s * 0.65f), "Leaves");
        GameObjectUtility.SetStaticEditorFlags(trunk, StaticEditorFlags.BatchingStatic);
    }

    static void Crown(Transform root, Vector3 pos, Vector3 scale, string mat)
    {
        var go = new GameObject("Crown");
        go.transform.SetParent(root, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = TreeCrownMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = Mats[mat];
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    /// <summary>A unit icosahedron (12 corners, 20 flat triangles), saved once as an asset.</summary>
    static Mesh TreeCrownMesh()
    {
        if (treeCrown != null) return treeCrown;
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        Vector3[] c =
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        int[] f =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < f.Length; i++)
        {
            verts.Add(c[f[i]].normalized * 0.5f);
            tris.Add(i);
        }
        var mesh = new Mesh { name = "LowPolyTreeCrown" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();          // no shared vertices: flat shading
        mesh.RecalculateBounds();
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(TreeCrownPath);
        if (old != null) AssetDatabase.DeleteAsset(TreeCrownPath);
        AssetDatabase.CreateAsset(mesh, TreeCrownPath);
        treeCrown = mesh;
        return mesh;
    }

    /// <summary>Blue square sign with a white "P" on both faces, facing along the boulevard.</summary>
    static void ParkingSign(Transform p, Vector3 basePos)
    {
        var root = new GameObject("Parking sign").transform;
        root.SetParent(p, false);
        root.position = basePos;
        Prim(PrimitiveType.Cylinder, "Pole", root, new Vector3(0f, 1.25f, 0f), new Vector3(0.07f, 1.25f, 0.07f), "Pole", keepCollider: true);
        Prim(PrimitiveType.Cube, "Plate", root, new Vector3(0f, 2.75f, 0f), new Vector3(0.05f, 0.75f, 0.75f), "SignBlue");
        foreach (float side in new[] { -1f, 1f })
        {
            float x = side * 0.03f;
            Prim(PrimitiveType.Cube, "P stem", root, new Vector3(x, 2.75f, -0.14f), new Vector3(0.012f, 0.5f, 0.1f), "SignWhite");
            Prim(PrimitiveType.Cube, "P top", root, new Vector3(x, 2.95f, 0f), new Vector3(0.012f, 0.09f, 0.3f), "SignWhite");
            Prim(PrimitiveType.Cube, "P middle", root, new Vector3(x, 2.73f, 0f), new Vector3(0.012f, 0.09f, 0.3f), "SignWhite");
            Prim(PrimitiveType.Cube, "P bowl", root, new Vector3(x, 2.84f, 0.13f), new Vector3(0.012f, 0.3f, 0.09f), "SignWhite");
        }
    }

    // ------------------------------------------------------------------ parked vehicles (after the traffic: it makes the paints)

    static void FillParkingLot()
    {
        Require(parkingLot, "parking lot (BuildParkingLot)");
        var carModel = AssetDatabase.LoadAssetAtPath<GameObject>(CarModelPath);
        Require(carModel, CarModelPath);
        string[] colours = { "Red", "White", "Graphite", "Silver", "Green", "Yellow" };
        var paints = new Material[colours.Length];
        for (int i = 0; i < colours.Length; i++)
        {
            paints[i] = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Generated/Traffic/CarPaint_{colours[i]}.mat");
            Require(paints[i], $"CarPaint_{colours[i]}.mat (TrafficBuilder)");
        }
        Transform group = new GameObject("Parked vehicles").transform;
        group.SetParent(parkingLot, false);
        var r = new System.Random(77);
        int cars = 0;

        // Back row: the test bay (-80) and its neighbours (-83, -77) stay free, as before; -86 must stay taken (collision test).
        foreach (float x in new[] { -95f, -92f, -86f, -74f, -68f, -65f })
            ParkedCar(group, carModel, paints[cars++ % paints.Length], new Vector3(x, 0f, BackRowZ), facingAisle: Vector3.forward, r);
        // Front row: the accessible bay stays free; a motorcycle and a truck take two bays.
        foreach (float x in new[] { -97f, -91f, -72f, -69f })
            ParkedCar(group, carModel, paints[cars++ % paints.Length], new Vector3(x, 0f, FrontRowZ), facingAisle: Vector3.back, r);
        ParkedMotorcycle(group, new Vector3(-94f, 0f, FrontRowZ - 0.8f));
        ParkedTruck(group, new Vector3(-64.5f, 0f, -12.6f));

        foreach (Renderer rd in group.GetComponentsInChildren<Renderer>(true))
            GameObjectUtility.SetStaticEditorFlags(rd.gameObject, StaticEditorFlags.BatchingStatic);
        Debug.Log($"[TownBuilder] parking lot: {cars} parked cars, 1 truck, 1 motorcycle.");
    }

    static void ParkedCar(Transform group, GameObject model, Material paint, Vector3 bayCentre, Vector3 facingAisle, System.Random r)
    {
        // Half the drivers reversed in (nose to the aisle), half drove in nose first; nobody parks perfectly.
        bool reversedIn = r.NextDouble() < 0.5;
        Vector3 forward = reversedIn ? facingAisle : -facingAisle;
        float yaw = Quaternion.LookRotation(forward).eulerAngles.y + ((float)r.NextDouble() - 0.5f) * 5f;
        Vector3 jitter = new Vector3(((float)r.NextDouble() - 0.5f) * 0.3f, 0f, -facingAisle.z * (0.1f + (float)r.NextDouble() * 0.2f));
        var root = new GameObject("Parked car");
        root.transform.SetParent(group, false);
        root.transform.SetPositionAndRotation(bayCentre + jitter + new Vector3(0f, 0.6f, 0f), Quaternion.Euler(0f, yaw, 0f));
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        StripCockpit(go);
        Bounds b = default;
        bool first = true;
        foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = mr.gameObject.name;
            if (n.StartsWith("HeadlampGlow") || n.StartsWith("Indicator")) { mr.gameObject.SetActive(false); continue; }
            if (mr.sharedMaterial != null && mr.sharedMaterial.name == "CarPalette") mr.sharedMaterial = paint;
            Bounds wb = mr.bounds;
            if (first) { b = wb; first = false; } else b.Encapsulate(wb);
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(b.center);
        box.size = new Vector3(1.85f, b.size.y - 0.1f, 4.2f);
    }

    static void ParkedMotorcycle(Transform group, Vector3 groundPos)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(BikeFbx);
        Require(asset, BikeFbx);
        // Pivot on the ground: the bike leans 9 deg onto its side stand, angled in the bay.
        var pivot = new GameObject("Parked motorcycle").transform;
        pivot.SetParent(group, false);
        pivot.SetPositionAndRotation(groundPos, Quaternion.Euler(0f, 160f, 0f) * Quaternion.Euler(0f, 0f, 9f));
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, pivot);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        go.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        go.transform.localRotation = Quaternion.identity;
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            if (t != null && t.name.StartsWith("Rider_")) Object.DestroyImmediate(t.gameObject);   // nobody on it
        PaintVehicle(go);
        Prim(PrimitiveType.Cube, "Side stand", pivot, new Vector3(-0.2f, 0.17f, -0.1f), new Vector3(0.03f, 0.36f, 0.03f), "Black",
             rot: Quaternion.Euler(0f, 0f, -25f));
        var box = pivot.gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.6f, 0f);
        box.size = new Vector3(0.5f, 1.1f, 2.05f);
    }

    static void ParkedTruck(Transform group, Vector3 groundPos)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(TruckFbx);
        Require(asset, TruckFbx);
        // Reversed in against the kerb for a delivery, nose out to the aisle.
        var root = new GameObject("Parked truck");
        root.transform.SetParent(group, false);
        root.transform.SetPositionAndRotation(groundPos + new Vector3(0f, 0.6f, 0f), Quaternion.Euler(0f, 181.5f, 0f));
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Model";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        StripCockpit(go);
        PaintVehicle(go);
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 1.1f, -0.1f);
        box.size = new Vector3(2.5f, 2.9f, 7.4f);
    }

    /// <summary>Palette on the body, lamps off (a parked vehicle).</summary>
    static void PaintVehicle(GameObject go)
    {
        Material palette = AssetDatabase.LoadAssetAtPath<Material>(VehicleMaterialPath);
        Require(palette, VehicleMaterialPath);
        foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = mr.gameObject.name;
            if (n.StartsWith("HeadlampGlow") || n.StartsWith("Indicator")) { mr.gameObject.SetActive(false); continue; }
            mr.sharedMaterial = n.StartsWith("TailLamp") ? Mats["TailLamp"] : n.StartsWith("ReverseLamp") ? Mats["LampOff"] : palette;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
