using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Art for the town, made by code so it stays light: a facade texture atlas (windows, shops,
/// doors, roof), building meshes with real window grids, street lamps with emissive heads and
/// fake light pools (no real-time lights), the post-processing profile, and the civilian prefabs.
/// Called by TownBuilder; everything goes to Assets/Generated (and Assets/Models/Civilians).
/// </summary>
public static class TownArt
{
    const string TexFolder = "Assets/Generated/Textures";
    const string FacadeAlbedo = TexFolder + "/facade_albedo.png";
    const string FacadeEmission = TexFolder + "/facade_emission.png";
    const string PoolTexture = TexFolder + "/light_pool.png";
    const string BuildingMeshes = "Assets/Generated/BuildingMeshes.asset";
    const string PostFxPath = "Assets/Generated/TownPostFX.asset";
    const string CivFolder = "Assets/Models/Civilians";

    // Facade atlas: 4 x 2 tiles of 64 px. Row 1 (top) = upper floors, row 0 = ground floor.
    const int Tile = 64, Cols = 4, Rows = 2;
    public enum FacadeTile { Window = 4, Curtained = 5, PlainWall = 6, Roof = 7, Shop = 0, Door = 1, GroundWindow = 2, Band = 3 }

    public static readonly Color WindowNightGlow = new Color(1.7f, 1.3f, 0.75f);      // softer, so bloom does not blow the windows out at night
    public static readonly Color LampNightGlow = new Color(7f, 5.2f, 3f);

    // ------------------------------------------------------------------ textures
    public static void MakeTextures()
    {
        EnsureFolder(TexFolder);
        int w = Tile * Cols, h = Tile * Rows;
        var albedo = new Color[w * h];
        var glow = new Color[w * h];
        var rng = new System.Random(7);
        for (int ty = 0; ty < Rows; ty++)
        for (int tx = 0; tx < Cols; tx++)
        {
            var tile = (FacadeTile)(ty * Cols + tx);
            for (int y = 0; y < Tile; y++)
            for (int x = 0; x < Tile; x++)
            {
                float noise = (float)rng.NextDouble() * 0.05f;
                PaintFacade(tile, x, y, noise, out Color a, out float e);
                int i = (ty * Tile + y) * w + tx * Tile + x;
                albedo[i] = a;
                glow[i] = new Color(e, e, e, 1f);
            }
        }
        WritePng(FacadeAlbedo, w, h, albedo);
        WritePng(FacadeEmission, w, h, glow);

        // Soft round light pool for under the street lamps.
        const int p = 64;
        var pool = new Color[p * p];
        for (int y = 0; y < p; y++)
        for (int x = 0; x < p; x++)
        {
            float dx = (x + 0.5f) / p * 2f - 1f, dy = (y + 0.5f) / p * 2f - 1f;
            float t = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            float v = t * t * 0.9f;
            pool[y * p + x] = new Color(v, v * 0.85f, v * 0.6f, 1f);
        }
        WritePng(PoolTexture, p, p, pool);
        AssetDatabase.Refresh();
        ConfigureTexture(FacadeAlbedo, true);
        ConfigureTexture(FacadeEmission, false);
        ConfigureTexture(PoolTexture, true);
    }

    static void PaintFacade(FacadeTile tile, int x, int y, float noise, out Color c, out float e)
    {
        float wall = 0.86f - noise;
        c = new Color(wall, wall, wall);
        e = 0f;
        if (y < 2) { c *= 0.78f; c.a = 1f; }                                   // floor line
        var glass = new Color(0.16f + noise, 0.2f + noise, 0.27f + noise);
        var frame = new Color(0.97f, 0.97f, 0.96f);
        switch (tile)
        {
            case FacadeTile.Window:
            case FacadeTile.Curtained:
            case FacadeTile.GroundWindow:
            {
                int y0 = tile == FacadeTile.GroundWindow ? 10 : 16;
                bool inFrame = x >= 16 && x < 48 && y >= y0 && y < 56;
                bool inGlass = x >= 18 && x < 46 && y >= y0 + 2 && y < 54;
                if (inFrame) c = frame;
                if (inGlass)
                {
                    bool mullion = x == 31 || x == 32 || y == y0 + 24;
                    c = mullion ? frame : tile == FacadeTile.Curtained ? new Color(0.45f, 0.36f, 0.3f) : glass;
                    // At night only curtained windows (someone home) and ground-floor windows glow; bare glass stays dark.
                    if (!mullion) e = tile == FacadeTile.Curtained ? 0.9f : tile == FacadeTile.GroundWindow ? 0.5f : 0f;
                }
                if (x >= 14 && x < 50 && y >= y0 - 3 && y < y0) c = new Color(0.7f, 0.7f, 0.7f);   // sill
                break;
            }
            case FacadeTile.PlainWall:
                if (y >= 30 && y < 33) c *= 0.9f;
                break;
            case FacadeTile.Roof:
                float g = 0.42f + noise * 2f;
                c = new Color(g, g, g * 0.97f);
                break;
            case FacadeTile.Shop:
                if (y >= 48 && y < 58) c = new Color(0.3f, 0.3f, 0.32f);                    // fascia / awning
                if (x >= 4 && x < 60 && y >= 6 && y < 46)
                {
                    c = (x < 6 || x >= 58 || y < 8 || y >= 44) ? new Color(0.25f, 0.25f, 0.27f) : glass * 1.2f;
                    if (x >= 6 && x < 58 && y >= 8 && y < 44) e = 0.6f;
                }
                break;
            case FacadeTile.Door:
                if (x >= 22 && x < 42 && y >= 2 && y < 44) c = new Color(0.36f, 0.26f, 0.19f);
                if (x >= 24 && x < 40 && y >= 30 && y < 41) { c = glass; e = 0.6f; }
                if (x >= 28 && x < 36 && y >= 47 && y < 51) { c = frame; e = 1f; }        // lamp over the door
                break;
            case FacadeTile.Band:
                c *= 0.82f;
                c.a = 1f;
                break;
        }
    }

    static void WritePng(string assetPath, int w, int h, Color[] px)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(Path.GetFullPath(assetPath), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    static void ConfigureTexture(string path, bool srgb)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = srgb;
        ti.mipmapEnabled = true;
        ti.filterMode = FilterMode.Bilinear;
        ti.anisoLevel = 2;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.SaveAndReimport();
    }

    // ------------------------------------------------------------------ materials
    /// <summary>Puts the facade atlas on a building material; the windows glow only when NightLights says.</summary>
    public static void MakeFacadeMaterial(Material m)
    {
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FacadeAlbedo));
        m.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FacadeEmission));
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        m.SetFloat("_Smoothness", 0.25f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
    }

    /// <summary>Additive, unlit, transparent: a cheap fake pool of lamp light on the road.</summary>
    public static Material LightPoolMaterial(string path)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (m == null) { m = new Material(unlit); AssetDatabase.CreateAsset(m, path); }
        m.shader = unlit;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(PoolTexture));
        m.SetColor("_BaseColor", new Color(1f, 0.85f, 0.6f, 1f));
        m.SetFloat("_Surface", 1f);           // transparent
        m.SetFloat("_Blend", 2f);             // additive
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ building meshes
    static readonly List<Mesh> pendingMeshes = new List<Mesh>();

    public static void BeginBuildings()
    {
        pendingMeshes.Clear();
        if (AssetDatabase.LoadAssetAtPath<Object>(BuildingMeshes) != null) AssetDatabase.DeleteAsset(BuildingMeshes);
    }

    /// <summary>
    /// A box building whose walls are a grid of window bays (about 3.2 m wide) by floors (3 m;
    /// ground floor 3.6 m), each quad showing one facade tile; flat roof with a low parapet.
    /// Origin at the centre of the footprint, on the ground.
    /// </summary>
    public static Mesh BuildingMesh(float w, float d, int floors, System.Random rng)
    {
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        const float ground = 3.6f, floorH = 3f, parapet = 0.7f;
        float roofY = ground + (floors - 1) * floorH;
        bool shopStreet = rng.NextDouble() < 0.6;

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 dd, FacadeTile t)
        {
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(dd);
            int i = (int)t;
            float u0 = (i % Cols) / (float)Cols, v0 = (i / Cols) / (float)Rows;
            float du = 1f / Cols, dv = 1f / Rows, pad = 0.004f;
            uv.Add(new Vector2(u0 + pad, v0 + pad));
            uv.Add(new Vector2(u0 + du - pad, v0 + pad));
            uv.Add(new Vector2(u0 + du - pad, v0 + dv - pad));
            uv.Add(new Vector2(u0 + pad, v0 + dv - pad));
            tris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
        }

        // Four walls, walking round the footprint; "right" runs along the wall, "outward" is its normal.
        var corners = new[] { new Vector3(-w / 2, 0, -d / 2), new Vector3(w / 2, 0, -d / 2), new Vector3(w / 2, 0, d / 2), new Vector3(-w / 2, 0, d / 2) };
        for (int side = 0; side < 4; side++)
        {
            Vector3 start = corners[side], end = corners[(side + 1) % 4];
            float length = Vector3.Distance(start, end);
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / 3.2f));
            Vector3 step = (end - start) / bays;
            int door = rng.Next(bays);
            for (int b = 0; b < bays; b++)
            {
                Vector3 a = start + step * b, c = a + step;
                for (int f = 0; f < floors; f++)
                {
                    float y0 = f == 0 ? 0f : ground + (f - 1) * floorH;
                    float y1 = f == 0 ? ground : y0 + floorH;
                    FacadeTile t;
                    if (f == 0) t = b == door ? FacadeTile.Door : shopStreet ? FacadeTile.Shop : FacadeTile.GroundWindow;
                    else
                    {
                        double r = rng.NextDouble();
                        t = r < 0.52 ? FacadeTile.Window : r < 0.86 ? FacadeTile.Curtained : FacadeTile.PlainWall;
                    }
                    Quad(a + Vector3.up * y0, c + Vector3.up * y0, c + Vector3.up * y1, a + Vector3.up * y1, t);
                }
                // parapet, outside and inside
                Quad(a + Vector3.up * roofY, c + Vector3.up * roofY, c + Vector3.up * (roofY + parapet), a + Vector3.up * (roofY + parapet), FacadeTile.Band);
                Quad(c + Vector3.up * roofY, a + Vector3.up * roofY, a + Vector3.up * (roofY + parapet), c + Vector3.up * (roofY + parapet), FacadeTile.Band);
            }
        }
        // roof
        Quad(corners[0] + Vector3.up * roofY, corners[1] + Vector3.up * roofY, corners[2] + Vector3.up * roofY,
             corners[3] + Vector3.up * roofY, FacadeTile.Roof);

        var mesh = new Mesh { name = $"Building {w:0}x{d:0}x{floors}" };
        mesh.SetVertices(v);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.UploadMeshData(false);
        pendingMeshes.Add(mesh);
        return mesh;
    }

    /// <summary>Saves every building mesh into one asset so the scene file stays small.</summary>
    public static void EndBuildings()
    {
        if (pendingMeshes.Count == 0) return;
        AssetDatabase.CreateAsset(pendingMeshes[0], BuildingMeshes);
        for (int i = 1; i < pendingMeshes.Count; i++) AssetDatabase.AddObjectToAsset(pendingMeshes[i], BuildingMeshes);
        AssetDatabase.SaveAssets();
        pendingMeshes.Clear();
    }

    // ------------------------------------------------------------------ post-processing
    /// <summary>Subtle bloom (so lamps and windows glow) and neutral tonemapping. F9 turns it off.</summary>
    public static VolumeProfile PostFxProfile()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PostFxPath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, PostFxPath);
        }
        if (!profile.TryGet(out Bloom bloom)) { bloom = profile.Add<Bloom>(true); AssetDatabase.AddObjectToAsset(bloom, profile); }
        bloom.threshold.Override(0.9f);      // tuned live over the MCP bridge: a little more sun glow
        bloom.intensity.Override(0.9f);
        bloom.scatter.Override(0.65f);
        bloom.highQualityFiltering.Override(false);
        bloom.downscale.Override(BloomDownscaleMode.Quarter);
        if (!profile.TryGet(out Tonemapping tone)) { tone = profile.Add<Tonemapping>(true); AssetDatabase.AddObjectToAsset(tone, profile); }
        tone.mode.Override(TonemappingMode.Neutral);
        if (!profile.TryGet(out ColorAdjustments color)) { color = profile.Add<ColorAdjustments>(true); AssetDatabase.AddObjectToAsset(color, profile); }
        color.saturation.Override(16f);      // richer colours, slightly warm
        color.contrast.Override(12f);
        color.colorFilter.Override(new Color(1f, 0.97f, 0.92f, 1f));
        if (!profile.TryGet(out Vignette vignette)) { vignette = profile.Add<Vignette>(true); AssetDatabase.AddObjectToAsset(vignette, profile); }
        vignette.intensity.Override(0.18f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    // ------------------------------------------------------------------ civilians
    /// <summary>The eight looks (Tools/blender_build_civilians.py) and each one's height scale.</summary>
    public static readonly string[] CivilianKeys = { "a", "b", "c", "d", "e", "f", "g", "h" };
    static readonly float[] CivilianScale = { 1.02f, 0.96f, 1.04f, 0.97f, 1.00f, 0.99f, 0.94f, 0.98f };
    /// <summary>The look of the scripted pedestrian at the Avenue zebra crossing (orange top, red cap).</summary>
    public const string ZebraPedestrianKey = "e";

    static Material civilianMat;
    static RuntimeAnimatorController civilianController;

    /// <summary>
    /// Imports the civilian palette and models and (re)builds the walk controller. Called once at the
    /// start of a town build, so everything that uses a civilian model shares the same controller asset.
    /// </summary>
    public static void PrepareCivilians()
    {
        string palettePath = CivFolder + "/civilians_palette.png";
        AssetDatabase.ImportAsset(palettePath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(palettePath);
        Require(ti, palettePath + " (run Tools/blender_build_civilians.py)");
        ti.mipmapEnabled = false;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.SaveAndReimport();

        string matPath = CivFolder + "/CivilianPalette.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(palettePath));
        mat.SetFloat("_Smoothness", 0.15f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        civilianMat = mat;

        foreach (string key in CivilianKeys)
        {
            string fbx = $"{CivFolder}/civilian_{key}.fbx";
            AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceSynchronousImport);
            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            Require(mi, fbx + " (run Tools/blender_build_civilians.py)");
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.importTangents = ModelImporterTangents.None;
            mi.addCollider = false;
            mi.SaveAndReimport();
        }
        civilianController = CivilianAnimation.Build();
    }

    /// <summary>
    /// A scene instance of one civilian look (unpacked), with the palette material and an Animator
    /// that plays the walk; the caller adds what moves it and a <see cref="CivilianAnimator"/>.
    /// </summary>
    public static GameObject CivilianModel(string key, out float heightScale)
    {
        if (civilianController == null || civilianMat == null) PrepareCivilians();
        int index = System.Array.IndexOf(CivilianKeys, key);
        if (index < 0) throw new System.ArgumentException("no civilian look " + key);
        heightScale = CivilianScale[index];

        var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{CivFolder}/civilian_{key}.fbx");
        Require(model, $"civilian_{key}.fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Civilian_" + key.ToUpperInvariant();
        // The FBX has the parts side by side: hang them on their joints (knee, ankle, elbow).
        foreach (string side in new[] { "L", "R" })
        {
            Joint(go, "Shin_" + side, "Leg_" + side);
            Joint(go, "Foot_" + side, "Shin_" + side);
            Joint(go, "Forearm_" + side, "Arm_" + side);
        }
        go.transform.localScale = Vector3.one * heightScale;
        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>())
        {
            r.sharedMaterial = civilianMat;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.shadowCastingMode = ShadowCastingMode.On;
        }
        var animator = go.AddComponent<Animator>();
        animator.runtimeAnimatorController = civilianController;
        animator.applyRootMotion = false;                          // the NavMeshAgent / script moves them
        animator.cullingMode = AnimatorCullingMode.CullCompletely;  // nothing to pay off screen
        return go;
    }

    static void Joint(GameObject root, string child, string parent)
    {
        Transform c = Deep(root.transform, child), p = Deep(root.transform, parent);
        Require(c, root.name + "/" + child);
        Require(p, root.name + "/" + parent);
        c.SetParent(p, true);
    }


    static Transform Deep(Transform t, string name)
    {
        foreach (Transform x in t.GetComponentsInChildren<Transform>(true)) if (x.name == name) return x;
        return null;
    }

    /// <summary>Sets up the CivilianAnimator: the walk clip covers one stride per cycle, scaled with the person.</summary>
    public static CivilianAnimator AddCivilianAnimator(GameObject go, float heightScale, NavMeshAgent agent, Pedestrian pedestrian)
    {
        var anim = go.AddComponent<CivilianAnimator>();
        var so = new SerializedObject(anim);
        so.FindProperty("agent").objectReferenceValue = agent;
        so.FindProperty("pedestrian").objectReferenceValue = pedestrian;
        so.FindProperty("walkClipSpeed").floatValue = CivilianAnimation.WalkSpeed * heightScale;
        so.ApplyModifiedPropertiesWithoutUndo();
        return anim;
    }

    /// <summary>Makes Assets/Models/Civilians/Civilian_A..H.prefab from the Blender exports.</summary>
    public static GameObject[] CivilianPrefabs(int agentTypeId)
    {
        var result = new List<GameObject>();
        foreach (string key in CivilianKeys)
        {
            GameObject go = CivilianModel(key, out float scale);

            // the transform scale also scales the agent's radius and height: give the unscaled size
            var agent = go.AddComponent<NavMeshAgent>();
            agent.agentTypeID = agentTypeId;
            agent.radius = 0.3f / scale;
            agent.height = 1.8f / scale;
            agent.speed = 1.4f * scale;                         // taller people walk a little faster
            agent.angularSpeed = 420f;
            agent.acceleration = 6f;
            agent.stoppingDistance = 0.3f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.9f, 0f);
            capsule.height = 1.8f;
            capsule.radius = 0.25f;
            go.AddComponent<Civilian>();
            AddCivilianAnimator(go, scale, agent, null);

            result.Add(PrefabUtility.SaveAsPrefabAsset(go, $"{CivFolder}/{go.name}.prefab"));
            Object.DestroyImmediate(go);
        }
        AssetDatabase.SaveAssets();
        return result.ToArray();
    }


    // ------------------------------------------------------------------ helpers
    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    static void Require(Object o, string what)
    {
        if (o == null) throw new System.InvalidOperationException("[TownArt] missing: " + what);
    }
}
