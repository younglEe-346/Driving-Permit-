using System.Reflection;
using UnityEngine.Rendering.Universal;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Renders a few views of the Town scene to PNG files (Screenshots/ folder next to Assets),
/// to review the layout without pressing Play. Menu: Driving Permit > Capture Town Screenshots.
/// </summary>
public static class TownSnapshots
{
    [MenuItem("Driving Permit/Capture Town Screenshots")]
    public static void Capture()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Town.unity", OpenSceneMode.Single);
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots"));
        Directory.CreateDirectory(dir);

        var go = new GameObject("Snapshot camera");
        var cam = go.AddComponent<Camera>();
        cam.farClipPlane = 1000f;
        cam.clearFlags = CameraClearFlags.Skybox;
        var urp = go.AddComponent<UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true; // bloom, tonemapping
        urp.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        try
        {
            Shot(cam, dir, "01_map_top_down", new Vector3(0f, 300f, 20f), Quaternion.Euler(90f, 0f, 0f), ortho: 205f);
            Shot(cam, dir, "02_car_start", new Vector3(2f, 4.2f, -137f), Quaternion.Euler(15f, 0f, 0f));
            Shot(cam, dir, "03_crossroad_lights", new Vector3(2f, 3f, -28f), Quaternion.Euler(8f, 0f, 0f));
            Shot(cam, dir, "04_zebra", new Vector3(2f, 3f, -78f), Quaternion.Euler(10f, 0f, 0f));
            Shot(cam, dir, "05_stop_sign", new Vector3(158f, 3f, 30f), Quaternion.Euler(10f, 180f, 0f));
            Shot(cam, dir, "06_roundabout", new Vector3(0f, 45f, 60f), Quaternion.Euler(40f, 0f, 0f));
            Shot(cam, dir, "07_parking", new Vector3(-80f, 14f, -18f), Quaternion.Euler(50f, 180f, 0f));
            Shot(cam, dir, "08_speed_sign", new Vector3(2f, 2.5f, -165f), Quaternion.Euler(3f, 0f, 0f));

            // Phase 2: new district, facades, civilians, night.
            Shot(cam, dir, "12_south_road", new Vector3(-60f, 4f, -96f), Quaternion.Euler(6f, 90f, 0f));
            Shot(cam, dir, "13_market_street", new Vector3(78f, 3.5f, -96f), Quaternion.Euler(5f, 0f, 0f));
            Shot(cam, dir, "14_buildings_close", new Vector3(-30f, 2f, -106f), Quaternion.Euler(-4f, 35f, 0f));
            GameObject crowd = Crowd(new Vector3(0f, 0f, -52f));
            Shot(cam, dir, "15_civilians", new Vector3(2f, 2.2f, -66f), Quaternion.Euler(8f, 0f, 0f));
            Object.DestroyImmediate(crowd);
            Night(cam, dir);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        Debug.Log("[TownSnapshots] saved to " + dir);
    }

    /// <summary>A few civilians on both pavements around <paramref name="at"/> (edit mode: they are only spawned in Play).</summary>
    static GameObject Crowd(Vector3 at)
    {
        var root = new GameObject("Snapshot crowd");
        string[] keys = { "A", "B", "C", "D" };
        for (int i = 0; i < 8; i++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Civilians/Civilian_{keys[i % 4]}.prefab");
            if (prefab == null) continue;
            float side = i % 2 == 0 ? 1f : -1f;
            var p = at + new Vector3(side * (RoadHalf + 1.2f), 0.02f, -i * 2.2f);
            var c = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            c.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, side > 0 ? 200f : 20f + i * 10f, 0f));
        }
        return root;
    }

    const float RoadHalf = 4f;

    /// <summary>Runs the scene's own DayNightCycle and NightLights in edit mode to 22:00, shoots, then restores.</summary>
    static void Night(Camera cam, string dir)
    {
        var cycle = Object.FindFirstObjectByType<DayNightCycle>();
        var lights = Object.FindFirstObjectByType<NightLights>();
        if (cycle == null || lights == null) { Debug.LogWarning("[TownSnapshots] no day/night rig: skip night shots."); return; }
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(DayNightCycle).GetMethod("Awake", F).Invoke(cycle, null);
        typeof(NightLights).GetMethod("Awake", F).Invoke(lights, null);
        typeof(NightLights).GetMethod("OnEnable", F).Invoke(lights, null);
        try
        {
            cycle.Skip(11f); // 11:00 -> 22:00
            Shot(cam, dir, "16_night_zebra", new Vector3(2f, 3f, -78f), Quaternion.Euler(10f, 0f, 0f));
            Shot(cam, dir, "17_night_overview", new Vector3(0f, 40f, -150f), Quaternion.Euler(28f, 0f, 0f));
            Shot(cam, dir, "18_night_south_road", new Vector3(-60f, 4f, -96f), Quaternion.Euler(6f, 90f, 0f));
            cycle.Skip(-3.5f); // 18:30 dusk
            Shot(cam, dir, "19_dusk_crossroad", new Vector3(2f, 3f, -28f), Quaternion.Euler(8f, 0f, 0f));
        }
        finally
        {
            typeof(NightLights).GetMethod("OnDisable", F).Invoke(lights, null);
            typeof(DayNightCycle).GetMethod("OnDisable", F).Invoke(cycle, null);
        }
    }

    public static void CaptureBatch()
    {
        Capture();
        EditorApplication.Exit(0);
    }

    /// <summary>Round 5 map views (batch: -executeMethod TownSnapshots.CaptureIslandBatch).</summary>
    public static void CaptureIslandBatch()
    {
        try { CaptureIsland(); EditorApplication.Exit(0); }
        catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    public static void CaptureIsland()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Town.unity", OpenSceneMode.Single);
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Screenshots", "island"));
        Directory.CreateDirectory(dir);
        var go = new GameObject("Snapshot camera");
        var cam = go.AddComponent<Camera>();
        cam.farClipPlane = 1500f;
        cam.clearFlags = CameraClearFlags.Skybox;
        var urp = go.AddComponent<UniversalAdditionalCameraData>();
        urp.renderPostProcessing = true;
        urp.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        RenderSettings.fog = false;
        try
        {
            Shot(cam, dir, "a_island_side", new Vector3(0f, 60f, -620f), Quaternion.Euler(6f, 0f, 0f));
            Shot(cam, dir, "b_island_corner", new Vector3(520f, 120f, -420f), Quaternion.Euler(14f, -50f, 0f));
            Shot(cam, dir, "c_island_below", new Vector3(300f, -150f, -500f), Quaternion.Euler(-10f, -30f, 0f));
            Shot(cam, dir, "d_top", new Vector3(0f, 520f, 40f), Quaternion.Euler(90f, 0f, 0f), ortho: 340f);
            Shot(cam, dir, "e_tunnel_west", new Vector3(190f, 3f, -2f), Quaternion.Euler(4f, 90f, 0f));
            Shot(cam, dir, "f_tunnel_east", new Vector3(300f, 4f, 2f), Quaternion.Euler(6f, -90f, 0f));
            Shot(cam, dir, "g_bridge", new Vector3(2f, 7f, -165f), Quaternion.Euler(18f, 180f, 0f));
            Shot(cam, dir, "h_station", new Vector3(190f, 6f, -4f), Quaternion.Euler(14f, 70f, 0f));
            Shot(cam, dir, "i_park", new Vector3(8f, 14f, 140f), Quaternion.Euler(24f, 0f, 0f));
            Shot(cam, dir, "j_shelter", new Vector3(-70f, 9f, -2f), Quaternion.Euler(40f, 0f, 0f));
        }
        finally { Object.DestroyImmediate(go); }
    }

    static void Shot(Camera cam, string dir, string file, Vector3 pos, Quaternion rot, float ortho = 0f)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        cam.orthographic = ortho > 0f;
        if (ortho > 0f) cam.orthographicSize = ortho;
        cam.fieldOfView = 60f;

        const int w = 1280, h = 720;
        int width = ortho > 0f ? 900 : w;
        int height = ortho > 0f ? 900 : h;
        var rt = new RenderTexture(width, height, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(Path.Combine(dir, file + ".png"), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
    }
}
