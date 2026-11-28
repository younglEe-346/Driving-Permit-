using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Turns the Blender export (Assets/Models/Car/lowpoly_car.fbx) into a ready-to-use prefab:
/// import settings for a low-end PC, one URP material with the palette texture, lamp materials,
/// and preview pictures in Screenshots/. Menu: Driving Permit > Build Low-Poly Car Prefab.
/// Re-run it after re-exporting the car from Blender.
/// </summary>
public static class CarModelSetup
{
    const string Folder = "Assets/Models/Car";
    const string FbxPath = Folder + "/lowpoly_car.fbx";
    const string PalettePath = Folder + "/car_palette.png";
    const string MaterialPath = Folder + "/CarPalette.mat";
    const string PrefabPath = Folder + "/LowPolyCar.prefab";
    const string LampMaterials = "Assets/Generated/Materials/";

    [MenuItem("Driving Permit/Build Low-Poly Car Prefab")]
    public static void Build()
    {
        ConfigureTexture();
        ConfigureModel();
        Material palette = PaletteMaterial();
        GameObject prefab = MakePrefab(palette);
        Report(prefab);
        RenderPreviews(prefab);
        Debug.Log("[CarModelSetup] prefab ready: " + PrefabPath);
    }

    public static void BuildBatch()
    {
        try { Build(); EditorApplication.Exit(0); }
        catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    // ------------------------------------------------------------------ import settings
    static void ConfigureTexture()
    {
        AssetDatabase.ImportAsset(PalettePath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(PalettePath);
        Require(ti, PalettePath);
        ti.textureType = TextureImporterType.Default;
        ti.mipmapEnabled = false;                 // mip levels would blend neighbouring colour cells
        ti.filterMode = FilterMode.Point;         // each face reads the exact cell colour
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.Uncompressed;   // 256 x 256 = 192 KB
        ti.maxTextureSize = 256;
        ti.sRGBTexture = true;
        ti.SaveAndReimport();
    }

    static void ConfigureModel()
    {
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
        var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        Require(mi, FbxPath);
        mi.globalScale = 1f;
        mi.useFileScale = true;
        mi.bakeAxisConversion = false;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importVisibility = false;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;   // our own URP material
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.isReadable = true;                     // round 4: crash dents move the vertices
        mi.optimizeMeshPolygons = true;
        mi.optimizeMeshVertices = true;
        mi.importNormals = ModelImporterNormals.Import;    // flat shading from Blender
        mi.importTangents = ModelImporterTangents.None;    // no normal map: skip tangents
        mi.generateSecondaryUV = false;
        mi.addCollider = false;                   // physics stays on the old Body box collider
        mi.SaveAndReimport();
    }

    static Material PaletteMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Require(lit, "shader Universal Render Pipeline/Lit");
            mat = new Material(lit) { name = "CarPalette" };
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.45f);
        mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    // ------------------------------------------------------------------ prefab
    static GameObject MakePrefab(Material palette)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        Require(model, FbxPath);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "LowPolyCar";

        Material headlamp = Lamp("Headlamp");
        Material indicator = Lamp("Indicator");
        Material tail = Lamp("TailLamp");
        Material lampOff = Lamp("LampOff");

        foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = r.gameObject.name;
            bool isLamp = true;
            if (n.StartsWith("HeadlampGlow")) r.sharedMaterial = headlamp;
            else if (n.StartsWith("Indicator")) r.sharedMaterial = indicator;
            else if (n.StartsWith("TailLamp")) r.sharedMaterial = tail;
            else if (n.StartsWith("ReverseLamp")) r.sharedMaterial = lampOff;
            else { r.sharedMaterial = palette; isLamp = false; }

            r.shadowCastingMode = isLamp ? ShadowCastingMode.Off : ShadowCastingMode.On;
            r.receiveShadows = !isLamp;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
        Object.DestroyImmediate(go);
        return saved;
    }

    static Material Lamp(string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(LampMaterials + name + ".mat");
        Require(m, LampMaterials + name + ".mat (run Rebuild Town once to create it)");
        return m;
    }

    static void Report(GameObject prefab)
    {
        int tris = 0;
        var bounds = new Bounds(Vector3.zero, Vector3.zero);
        foreach (MeshFilter f in prefab.GetComponentsInChildren<MeshFilter>(true))
        {
            tris += (int)(f.sharedMesh.GetIndexCount(0) / 3);
            Transform t = f.transform;
            Debug.Log($"CARCHECK {t.name} localPos={t.localPosition:F3} localRot={t.localEulerAngles:F1} " +
                      $"localScale={t.localScale:F2} meshBounds={f.sharedMesh.bounds.size:F3}");
        }
        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            bounds.Encapsulate(r.bounds);
        Debug.Log($"CARCHECK total triangles={tris} bounds centre={bounds.center:F2} size={bounds.size:F2}");
    }

    // ------------------------------------------------------------------ previews
    static void RenderPreviews(GameObject prefab)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale = new Vector3(4f, 1f, 4f);
        var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        groundMat.SetColor("_BaseColor", new Color(0.36f, 0.37f, 0.39f));
        ground.GetComponent<Renderer>().sharedMaterial = groundMat;

        // The car root sits 0.60 m above the road at rest (measured from the WheelColliders).
        var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        car.transform.position = new Vector3(0f, 0.60f, 0f);

        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) l.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
        Directory.CreateDirectory(dir);
        var cam = Camera.main;
        cam.fieldOfView = 35f;
        Shot(cam, dir, "09_car_front", new Vector3(5.2f, 2.2f, 6.2f), new Vector3(0f, 0.7f, 0f));
        Shot(cam, dir, "10_car_rear", new Vector3(-5.0f, 2.0f, -6.5f), new Vector3(0f, 0.7f, 0f));
        Shot(cam, dir, "11_car_side", new Vector3(-9f, 1.2f, 0f), new Vector3(0f, 0.7f, 0f));
        Object.DestroyImmediate(groundMat);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
    }

    static void Shot(Camera cam, string dir, string file, Vector3 pos, Vector3 lookAt)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);
        const int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(dir, file + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }

    static void Require(Object o, string what)
    {
        if (o == null) throw new System.InvalidOperationException("[CarModelSetup] missing: " + what);
    }
}
