using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Self-test for a built game: start it with <c>-autoplay</c> and it drives a short tour on its
/// own (drive, cockpit view, reverse, rain, ambulance, menu), saves a screenshot at each step,
/// logs the frame rate, then quits. Screenshots go to <c>-autoplayOut &lt;folder&gt;</c>
/// (default: the persistent data folder). Does nothing in a normal game.
/// </summary>
public class AutoplayTour : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!GameSession.Autoplay || Application.isEditor) return;
        if (FindFirstObjectByType<AutoplayTour>() != null) return;
        var go = new GameObject("Autoplay tour");
        DontDestroyOnLoad(go);
        go.AddComponent<AutoplayTour>();
    }

    string outDir;
    readonly List<float> frameTimes = new List<float>();
    readonly StringBuilder log = new StringBuilder();

    IEnumerator Start()
    {
        outDir = Arg("-autoplayOut") ?? Path.Combine(Application.persistentDataPath, "Autoplay");
        Directory.CreateDirectory(outDir);
        Note($"autoplay: {Screen.width}x{Screen.height}, graphics {QualitySettings.names[QualitySettings.GetQualityLevel()]}, out {outDir}");

        yield return Real(4f);                                   // let the town settle
        var cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        var car = FindFirstObjectByType<CarState>();
        var weather = FindFirstObjectByType<WeatherSystem>();
        var dispatch = FindFirstObjectByType<AmbulanceDispatcher>();
        var menu = FindFirstObjectByType<GameMenu>();
        if (cam != null) cam.Select(CameraFollow.View.Chase);
        yield return Shot("01_start_chase");

        CarInput.Scripted = true;
        Drive(0.5f, 0f, 0f);
        yield return Measure(5f, "drive");
        yield return Shot("02_driving_chase");
        if (cam != null) cam.Select(CameraFollow.View.Driver);
        yield return Real(1f);
        yield return Shot("03_driving_cockpit_mirror");
        if (cam != null) { cam.SetLook(-80f, -5f); yield return Real(0.3f); yield return Shot("04_cockpit_look_left"); }

        Drive(0f, 1f, 0f);                                     // stop, then keep the brake on: reverse
        yield return Real(3f);
        Note($"stopped at {(car != null ? car.SpeedKmh : 0f):0.0} km/h");
        yield return Measure(3f, "reverse");
        yield return Shot("05_reversing_cockpit");
        if (cam != null) cam.Select(CameraFollow.View.Chase);
        yield return Real(0.8f);
        yield return Shot("06_reversing_chase");
        Drive(0f, 0f, 0f);

        if (weather != null)
        {
            weather.ApplyNow(true);
            yield return Measure(6f, "rain");
            yield return Shot("07_rain");
            var wipers = FindFirstObjectByType<Wipers>();
            if (cam != null && wipers != null)
            {
                cam.Select(CameraFollow.View.Driver);
                yield return Real(3f);
                yield return Shot("07b_rain_cockpit_drops");
                wipers.Toggle();
                yield return Measure(3f, "rain cockpit wipers");
                yield return Shot("07c_rain_cockpit_wipers");
                wipers.Toggle();
                cam.Select(CameraFollow.View.Chase);
            }
            weather.ApplyNow(false);
        }

        // the ambulance: on the Boulevard (a long straight road), waiting so it goes round us
        var teleporter = FindFirstObjectByType<DebugTeleporter>();
        if (teleporter != null) { teleporter.TeleportToPoint(6); yield return Real(1.5f); }   // key 7: Boulevard westbound
        Drive(0f, 0f, 0f);
        if (dispatch == null) Note("ambulance: no dispatcher in the scene");
        else if (!dispatch.SpawnNow()) Note("ambulance: no lane behind the car");
        else
        {
            if (cam != null) cam.Select(CameraFollow.View.Chase);
            float end = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < end && dispatch.Current != null
                   && Vector3.Dot(dispatch.Current.transform.position - car.Position, car.Forward) < 6f)
                yield return null;
            Note($"ambulance: moved over {(dispatch.Current != null ? dispatch.Current.Lateral : 0f):0.0} m");
            yield return Shot("08_ambulance");
        }
        CarInput.Scripted = false;

        if (menu != null)
        {
            menu.ShowMain(false);
            yield return Real(0.6f);
            yield return Shot("09_menu");
            // the real launch path: click "Free drive", the scene reloads, the game must be playable
            yield return Click("Free drive");
            yield return Real(3f);
            yield return Report("after Free drive");
            yield return Shot("10_free_drive_started");
            menu = FindFirstObjectByType<GameMenu>();
            if (menu != null)
            {
                menu.ShowMain(false);
                yield return Real(0.3f);
                yield return Click("Missions");
                yield return Real(0.3f);
                yield return Shot("11_missions_page");
                yield return Click("3. Bike courier");
                yield return Real(3f);
                yield return Report("after Bike courier");
                yield return Shot("12_mission_started");
                menu = FindFirstObjectByType<GameMenu>();
                if (menu != null)
                {
                    menu.ShowMain(false);
                    yield return Real(0.3f);
                    yield return Click("Missions");
                    yield return Real(0.3f);
                    yield return Click("4. Hill start");
                    yield return Real(3f);
                    yield return Report("after Hill start");
                    yield return Measure(3f, "test ground");
                    yield return Shot("13_hill_mission");
                }
            }
        }

        File.WriteAllText(Path.Combine(outDir, "autoplay.txt"), log.ToString());
        Note("autoplay: done");
        Application.Quit(0);
    }

    IEnumerator Click(string label)
    {
        yield return null;
        foreach (UnityEngine.UI.Button b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
        {
            if (!b.isActiveAndEnabled) continue;
            var text = b.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            if (text == null || !text.text.StartsWith(label, System.StringComparison.OrdinalIgnoreCase)) continue;
            Note("click " + label);
            b.onClick.Invoke();
            yield break;
        }
        Note("no button " + label);
    }

    IEnumerator Report(string when)
    {
        yield return null;
        var director = ModeDirector.Instance;
        var car = FindFirstObjectByType<VehicleSwitcher>();
        Note($"{when}: mode {(director != null ? director.Mode.ToString() : "?")}, vehicle {(car != null ? car.VehicleName : "?")}, " +
             $"timeScale {Time.timeScale}, input blocked {SessionInput.Blocked}, menu open {GameMenu.AnyOpen}");
    }

    static void Drive(float throttle, float brake, float steer)
    {
        CarInput.ScriptThrottle = throttle;
        CarInput.ScriptBrake = brake;
        CarInput.ScriptSteer = steer;
    }

    IEnumerator Measure(float seconds, string what)
    {
        frameTimes.Clear();
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end) { frameTimes.Add(Time.unscaledDeltaTime); yield return null; }
        if (frameTimes.Count < 2) yield break;
        frameTimes.Sort();
        float sum = 0f;
        foreach (float f in frameTimes) sum += f;
        float avg = frameTimes.Count / sum;
        float worst = 1f / frameTimes[Mathf.Min(frameTimes.Count - 1, (int)(frameTimes.Count * 0.99f))];
        Note($"fps {what}: average {avg:0}, 1% low {worst:0}");
    }

    static IEnumerator Real(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
        Note("shot " + name);
    }

    void Note(string line)
    {
        Debug.Log("[Autoplay] " + line);
        log.AppendLine(line);
    }

    static string Arg(string name)
    {
        string[] a = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
}
