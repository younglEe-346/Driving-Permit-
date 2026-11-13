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
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        Debug.Log("[TownSnapshots] saved to " + dir);
    }

    public static void CaptureBatch()
    {
        Capture();
        EditorApplication.Exit(0);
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
