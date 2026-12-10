using System.Collections;
using DrivingPermit.Rules;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Demo chapters beyond the exam: the living town, the three vehicles, weather and night, road
/// events, the police chase, the island, the menu with a mission, and the closing shots.
/// </summary>
public partial class DemoDirector
{
    static readonly Vector3 Roundabout = new Vector3(0f, 0f, 110f);

    // ------------------------------------------------------------------ helpers

    /// <summary>Pull over to the right of the lane and stop (lets an ambulance by, a flat tyre).</summary>
    IEnumerator PullOver(float side = 2.6f)
    {
        Vector3 f = car.Forward; f.y = 0f; f.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, f);
        Vector3 p = car.Position;
        // nobody on the pavement where the car stops
        foreach (Civilian c in FindObjectsByType<Civilian>(FindObjectsSortMode.None))
            if (Flat(c.transform.position - (p + f * 12f + r * 3f)) < 16f) Destroy(c.gameObject);
        float v = Mathf.Max(car.SpeedKmh, 12f);
        pilot.DriveThrough(new[] { p + f * (6f + v * 0.25f) + r * side * 0.6f, p + f * (14f + v * 0.35f) + r * side }, Mathf.Min(v, 22f));
        yield return Until(() => pilot.Arrived && car.IsStopped, 10f);
    }

    /// <summary>Shows the game menu alone: its canvas on, everything else on that canvas faded out.</summary>
    void OnlyMenu()
    {
        GameObject root = GameObject.Find("Game menu");
        if (root == null) return;
        Canvas own = root.GetComponentInParent<Canvas>().rootCanvas;
        own.enabled = true;
        for (Transform t = root.transform; t != own.transform; t = t.parent)
            foreach (Transform other in t.parent)
                if (other != t) (other.TryGetComponent(out CanvasGroup g) ? g : other.gameObject.AddComponent<CanvasGroup>()).alpha = 0f;
    }

    /// <summary>Drives the ambulance up from behind, out round the car and away, then removes it.</summary>
    IEnumerator PassBy(AICar a)
    {
        a.enabled = false;
        Vector3 f = car.Forward; f.y = 0f; f.Normalize();
        Vector3 left = -Vector3.Cross(Vector3.up, f);
        Vector3 origin = car.Position;
        origin.y = a.transform.position.y;
        float along = -42f, side = 0f;
        while (a != null)
        {
            float rel = along - Vector3.Dot(car.Position - origin, f);       // metres ahead of the player
            if (rel > 45f) break;
            float want = rel > -16f && rel < 14f ? 3f : 0f;
            side = Mathf.MoveTowards(side, want, 3f * Time.deltaTime);
            along += (rel < -20f ? 9f : 11f) * Time.deltaTime;
            a.transform.SetPositionAndRotation(origin + f * along + left * side, Quaternion.LookRotation(f));
            // oncoming cars are removed behind the camera, before they can drive through the ambulance
            foreach (AICar o in FindObjectsByType<AICar>(FindObjectsSortMode.None))
            {
                Vector3 d = o.transform.position - car.Position;
                if (o != a && o != pilot.Pacer && !o.IsEmergency && Vector3.Dot(d, f) > 18f && Vector3.Dot(d, f) < 130f && Mathf.Abs(Vector3.Dot(d, left)) < 10f)
                    Destroy(o.gameObject);
            }
            yield return null;
        }
        if (a != null) Destroy(a.gameObject);
    }

    /// <summary>Skips the clock forward to <paramref name="hour"/> (0-24).</summary>
    void SkipTo(float hour)
    {
        var dn = FindFirstObjectByType<DayNightCycle>();
        if (dn == null) return;
        float h = ((hour - dn.Hours) % 24f + 24f) % 24f;
        if (h > 0.01f) dn.Skip(h);
    }

    /// <summary>Time-lapse: the clock runs <paramref name="hoursPerSecond"/> for <paramref name="seconds"/> of film.</summary>
    IEnumerator TimeLapse(float hoursPerSecond, float seconds)
    {
        var dn = FindFirstObjectByType<DayNightCycle>();
        float end = Now + seconds;
        while (Now < end)
        {
            if (dn != null) dn.Skip(hoursPerSecond * (Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime));
            yield return null;
        }
    }

    AICar FindBus()
    {
        AICar best = null;
        float bestD = float.PositiveInfinity;
        foreach (AICar a in FindObjectsByType<AICar>(FindObjectsSortMode.None))
        {
            if (!a.IsBus) continue;
            float d = Flat(a.transform.position - new Vector3(0f, 0f, 0f));
            if (d < bestD) { bestD = d; best = a; }
        }
        return best;
    }

    // ------------------------------------------------------------------ the living town

    IEnumerator Town()
    {
        overlay.Hud(false);
        film.Orbit(Roundabout, null, 52f, 36f, 9f, 200f, 50f);
        yield return Wait(0.3f);
        yield return Card("Chapter 4", "A living town", "AI drivers · buses · pedestrians · day and night", 3.2f, 0.6f);
        Label("AI traffic", "Same rules as you: give way, lights, STOP signs, safe distance");
        yield return Say("town_1");
        yield return Wait(6.5f);
        Still(new Vector3(16f, 7f, -20f), new Vector3(0f, 0f, 0f), 50f);
        Label("Traffic lights", "The AI waits on red and goes on green");
        yield return Wait(6f);
        AICar bus = FindBus();
        if (bus != null) film.Drone(bus.transform, 16f, 7f, 6f, 55f);
        else Still(new Vector3(-20f, 6f, 14f), new Vector3(0f, 0f, 0f), 50f);
        Label("Buses and pedestrians", "Bus lines with stops · people on the pavements and zebras");
        yield return Say("town_2");
        yield return Wait(8f);
        film.Orbit(new Vector3(-24f, 0f, 160f), null, 42f, 14f, 8f, 140f, 50f);
        Label("The park", "Pond, paths, benches and birds");
        yield return Say("town_3");
        yield return Wait(6f);
        film.Orbit(new Vector3(20f, 0f, 0f), null, 210f, 95f, 5f, 30f, 50f);
        Label("Day and night", "Time-lapse: a full day in ten seconds");
        yield return TimeLapse(2.4f, 10f);
        NoLabel();
        yield return Quiet();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ vehicles

    IEnumerator Vehicles()
    {
        var switcher = FindFirstObjectByType<VehicleSwitcher>();
        View(CameraFollow.View.Chase);
        yield return Wait(0.3f);
        overlay.Hud(false);
        yield return Card("Chapter 5", "Three vehicles", "Car · truck · motorcycle");
        pilot.Signals = true;
        pilot.Follow(pilot.Toward(Roundabout), 0.95f);
        film.Drone(car.transform, 9f, 3.2f, 4.5f, 52f);
        Label("Car", "1.2 t hatchback · automatic or manual gearbox");
        yield return Say("veh_1");
        yield return Wait(6.5f);

        pilot.Stop();
        yield return Until(() => car.IsStopped, 6f);
        if (switcher != null) Cue("truck " + switcher.Select(1));
        pilot.Bind();
        yield return Wait(0.6f);
        pilot.Follow(pilot.Toward(Roundabout), 0.95f);
        film.Drone(car.transform, 13f, 4.5f, -5f, 55f);
        Label("Truck", "Heavy: slow to speed up, long to stop, wide turns");
        yield return Wait(7f);

        pilot.Stop();
        yield return Until(() => car.IsStopped, 8f);
        if (switcher != null) Cue("motorcycle " + switcher.Select(2));
        pilot.Bind();
        yield return Wait(0.6f);
        pilot.Follow(pilot.Turns(0, 0, 0), 1f);
        View(CameraFollow.View.Chase);
        Label("Motorcycle", "Leans into the bends");
        yield return Say("veh_2");
        yield return Wait(5f);
        film.Drone(car.transform, 7f, 1.6f, 3.5f, 55f);
        yield return Wait(6f);
        overlay.Hud(true);
        View(CameraFollow.View.Driver);
        Label("Every vehicle", "Its own engine sound, mass and cameras");
        yield return Say("veh_3");
        yield return Wait(6f);
        View(CameraFollow.View.Chase);
        NoLabel();
        yield return Quiet();
        pilot.Stop();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ weather and night

    IEnumerator Weather()
    {
        var weather = FindFirstObjectByType<WeatherSystem>();
        overlay.Hud(false);
        View(CameraFollow.View.Chase);
        yield return Wait(0.3f);
        yield return Card("Chapter 6", "Weather and night", "Rain · wipers · wet roads · street lamps · headlights");
        pilot.Signals = true;
        pilot.Follow(pilot.Toward(Roundabout), 0.9f);
        yield return Wait(1f);
        if (weather != null) weather.ApplyNow(true);
        Label("Rain", "Wet road, less grip, longer braking");
        yield return Say("wx_1");
        yield return Wait(2.5f);
        input.PressWipers();
        Cue("wipers");
        overlay.Hud(true);
        View(CameraFollow.View.Driver);
        Label("Wipers", "They sweep the drops off the windscreen");
        yield return Wait(6f);
        overlay.Hud(false);
        View(CameraFollow.View.Chase);
        yield return Wait(2f);
        yield return Quiet();

        SkipTo(21.5f);
        input.PressLights();
        Cue("night, headlights");
        Label("Night", "Street lamps come on · the examiner checks your headlights");
        yield return Say("wx_2");
        yield return Wait(5f);
        film.Drone(car.transform, 10f, 3.5f, -4f, 55f);
        yield return Wait(6f);
        View(CameraFollow.View.Chase);
        NoLabel();
        yield return Quiet();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ road events

    IEnumerator Events()
    {
        var amb = FindFirstObjectByType<AmbulanceDispatcher>();
        var dash = FindFirstObjectByType<ChildDash>();
        var flat = FindFirstObjectByType<Breakdowns>();
        View(CameraFollow.View.Chase);
        yield return Wait(0.3f);
        yield return Card("Chapter 7", "Road events", "Ambulance · a child on the road · flat tyre · crash damage");

        // ---- the ambulance: pull over and let it pass
        pilot.Signals = true;
        pilot.Follow(pilot.Toward(Roundabout), 0.95f);
        yield return Wait(2f);
        bool spawned = false;
        float tries = Now + 12f;
        while (!spawned && Now < tries) { spawned = amb != null && amb.SpawnNow(); if (!spawned) yield return Wait(0.5f); }
        // for the film it comes up on a fixed line: left to the traffic rules it can sit behind a busy junction
        ClearTraffic(car.Position, 110f);
        if (spawned && amb.Current != null) StartCoroutine(PassBy(amb.Current));
        Cue("ambulance " + spawned);
        film.Drone(car.transform, -12f, 6.8f, -1f, 55f);        // from ahead, looking back: the ambulance is in frame
        Label("Ambulance", "Siren behind you: pull over and let it pass");
        yield return Say("ev_1");
        yield return Until(() => amb == null || amb.Current == null || Flat(amb.Current.transform.position - car.Position) < 30f, 20f);
        yield return PullOver(1.3f);
        yield return Until(() => amb == null || amb.Current == null || Vector3.Dot(amb.Current.transform.position - car.Position, car.Forward) > 12f, 15f);
        Cue("ambulance passed");
        yield return Wait(2.5f);
        View(CameraFollow.View.Chase);
        yield return Quiet();

        // ---- the child after the ball
        pilot.Follow(pilot.Toward(Roundabout), 0.95f);
        Label("A child on the road", "A ball, then a child: stop in time");
        bool child = false;
        float until = Now + 25f;
        while (!child && Now < until)
        {
            if (car.SpeedKmh > 22f && dash != null) child = dash.TrySpawn();
            yield return Wait(0.5f);
        }
        Cue("child " + child);
        if (child)
        {
            // from beyond the child, looking back at the car that has to stop
            Vector3 f = car.Forward; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 spot = dash.Child.transform.position - r * 3.6f;      // the child starts on the kerb
            spot.y = 0f;
            ClearTraffic(spot, 70f);
            film.Glide(spot + f * 9f - r * 3.2f + Vector3.up * 2.5f, spot - f * 4f + Vector3.up * 0.9f,
                       spot + f * 7f - r * 3.6f + Vector3.up * 2.2f, spot - f * 4f + Vector3.up * 0.9f, 7f, 48f);
            yield return Say("ev_2");
            yield return Until(() => dash.Child == null || dash.ChildInLane || Flat(dash.Child.transform.position - car.Position) < 26f, 10f);
            pilot.Stop();
            yield return Until(() => dash.Child == null || dash.ChildInLane, 6f);
            yield return Until(() => dash.Child == null || !dash.ChildInLane, 12f);
            yield return Wait(1.5f);
            View(CameraFollow.View.Chase);
            pilot.Follow(pilot.Toward(Roundabout), 0.95f);
            yield return Quiet();
        }

        // ---- the flat tyre, on the long straight of the Boulevard
        ClearTraffic(new Vector3(-100f, 0f, 0f), 110f);
        Launch(new Vector3(-30f, 0.6f, 2f), 270f, 30f);
        var straight = new Vector3[16];                          // close points: the pilot holds the lane against the pull
        for (int i = 0; i < straight.Length; i++) straight[i] = new Vector3(-42f - 12f * i, 0f, 1.4f);
        pilot.DriveThrough(straight, 30f);
        View(CameraFollow.View.Chase);
        Cue("segment\tflat");
        yield return Wait(1f);
        bool isFlat = flat != null && flat.StartFlat();
        Cue("flat " + isFlat);
        Label("Flat tyre", "It pulls to one side: stop on the right, hazard lights on");
        yield return Say("ev_3");
        yield return Wait(2.5f);
        yield return PullOver(1.1f);
        if (signals != null) signals.SetHazards(true);
        Vector3 ahead = car.Forward; ahead.y = 0f; ahead.Normalize();
        Vector3 kerbSide = Vector3.Cross(Vector3.up, ahead);
        Vector3 here = car.Position;                              // filmed from the road, clear of the buildings
        film.Glide(here + ahead * 9f - kerbSide * 4.5f + Vector3.up * 2.2f, here + Vector3.up * 0.7f,
                   here - ahead * 4f - kerbSide * 5.5f + Vector3.up * 2.8f, here + Vector3.up * 0.7f, 10f, 48f);
        yield return Until(() => flat == null || !flat.IsFlat, 12f);
        Cue("repaired");
        if (signals != null) signals.SetHazards(false);
        View(CameraFollow.View.Chase);
        yield return Quiet();
        NoLabel();

        // ---- crash damage: into the back of a car waiting at a red light
        AICar target = null;
        until = Now + 30f;
        while (target == null && Now < until)
        {
            foreach (AICar a in FindObjectsByType<AICar>(FindObjectsSortMode.None))
            {
                if (a.IsBus || a.IsEmergency || a == pilot.Pacer || a.Speed > 0.2f || a.WaitingFor != "red light") continue;
                Vector3 back = -a.transform.forward;
                bool clear = true;
                foreach (AICar o in FindObjectsByType<AICar>(FindObjectsSortMode.None))
                {
                    if (o == a || o == pilot.Pacer) continue;
                    Vector3 rel = o.transform.position - a.transform.position;
                    float along = Vector3.Dot(rel, back), side = Vector3.Dot(rel, Vector3.Cross(Vector3.up, back));
                    if (along > -2f && along < 40f && Mathf.Abs(side) < 3f) { clear = false; break; }
                }
                if (clear) { target = a; break; }
            }
            if (target == null) yield return Wait(0.5f);
        }
        Cue("crash target " + (target != null));
        if (target != null)
        {
            Vector3 f = target.transform.forward; f.y = 0f; f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f);
            Vector3 tp = target.transform.position;
            Launch(tp - f * 30f + Vector3.up * 0.6f, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 40f);
            pilot.Hold(40f);
            Still(tp + r * 9f - f * 6f + Vector3.up * 2.4f, tp - f * 4f + Vector3.up * 0.6f, 50f);
            Label("Crash damage", "Damage by impact energy · the other car puts its hazards on");
            yield return Say("ev_4");
            yield return Until(() => Flat(car.Position - tp) < 5.5f, 6f);
            pilot.Off();
            CarInput.Scripted = true;
            CarInput.ScriptBrake = 1f;
            yield return Wait(1.5f);
            CarInput.ScriptBrake = 0f;
            CarInput.ScriptHandbrake = true;
            yield return Wait(1.5f);
            film.Orbit(Vector3.zero, car.transform, 6.5f, 2.2f, 22f, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 50f);
            yield return Wait(6f);
        }
        NoLabel();
        yield return Quiet();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ police

    IEnumerator Police()
    {
        var police = FindFirstObjectByType<PoliceDispatcher>();
        View(CameraFollow.View.Chase);
        yield return Wait(0.3f);
        yield return Card("Chapter 8", "Speed camera and police", "Free drive: flashed, chased, busted");
        ClearTraffic(new Vector3(-120f, 0f, 0f), 115f);
        Launch(new Vector3(-28f, 0.6f, 2f), 270f, 60f);
        pilot.Signals = false;
        pilot.DriveThrough(new[] { new Vector3(-100f, 0f, 2f), new Vector3(-180f, 0f, 2f), new Vector3(-262f, 0f, 2f) }, 68f);
        Label("Speed camera", "On the Boulevard, by the car park");
        yield return Say("pol_1");
        yield return Until(() => police != null && police.Active, 10f);
        if (police != null && !police.Active) Cue("no flash, call " + police.Call(car.SpeedKmh, 50f));
        Cue("police " + (police != null && police.Active));
        yield return Quiet();
        Cue("segment\tchase");
        pilot.DriveThrough(new[] { new Vector3(-180f, 0f, 2f), new Vector3(-262f, 0f, 2f) }, 40f);   // so they catch up
        film.Drone(car.transform, -13f, 6.5f, 3f, 55f);          // looking back at the police behind
        Label("Police chase", "One more star every 14 s: a second car, then a roadblock");
        yield return Say("pol_2");
        yield return Until(() => police == null || police.Level >= 2, 18f);
        yield return Wait(3f);
        View(CameraFollow.View.Chase);
        pilot.Stop();
        Label("Busted", "Stop near them: a fine, saved in the records");
        yield return Say("pol_3");
        yield return Until(() => police == null || police.Busted || !police.Active, 15f);
        Cue($"busted {(police != null && police.Busted)} fine {(police != null ? police.Fine : 0)}");
        film.Orbit(Vector3.zero, car.transform, 11f, 4f, 12f, 120f, 50f);
        yield return Wait(6f);
        NoLabel();
        yield return Quiet();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ the island

    IEnumerator Island()
    {
        overlay.Hud(false);
        film.Orbit(new Vector3(0f, 0f, -100f), null, 430f, 360f, 2.5f, 168f, 45f);
        yield return Wait(0.3f);
        yield return Card("Chapter 9", "The island", "Ring highway · bridges · tunnel · service station", 3.2f, 0.55f);
        Label("Ring highway", "Round the island at 90 km/h");
        yield return Say("isl_1");
        yield return Wait(7f);

        ClearTraffic(new Vector3(298f, 0f, -40f), 120f);
        Launch(new Vector3(298f, 0.6f, -120f), 0f, 80f);
        pilot.DriveThrough(new[] { new Vector3(298f, 0f, 0f), new Vector3(298f, 0f, 120f), new Vector3(298f, 0f, 260f) }, 85f);
        Cue("segment\thighway");
        film.Drone(car.transform, 16f, 7f, 6f, 55f);
        Label("Ring highway · tunnel hill · service station", "90 km/h round the island");
        yield return Say("isl_2");
        yield return Wait(6f);
        View(CameraFollow.View.Chase);
        yield return Wait(6f);
        Cue("segment\tbridges");
        film.Glide(new Vector3(-170f, 75f, -90f), new Vector3(-230f, 0f, 0f), new Vector3(-280f, 55f, 80f), new Vector3(-230f, 0f, 0f), 8f, 50f);
        Label("Bridges", "Four bridges over the river");
        yield return Wait(8f);
        NoLabel();
        yield return Quiet();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ menu, settings, records, a mission

    IEnumerator Menu()
    {
        var menu = FindFirstObjectByType<GameMenu>();
        overlay.Hud(false);                                     // the driving HUD behind the menu is only clutter
        film.Orbit(new Vector3(20f, 0f, 0f), null, 190f, 80f, 4f, 60f, 50f);
        yield return Wait(0.3f);
        yield return Card("Chapter 10", "Menu, settings and missions", "English or French · records and badges · missions", 3.2f, 0.6f);
        if (menu != null) menu.ShowMain(true);
        yield return null;
        OnlyMenu();
        Cue("menu");
        yield return Say("menu_1");
        yield return Wait(4.5f);
        Click("Settings");
        yield return Say("menu_3");
        yield return Wait(5f);
        Click("Language");
        Cue("french");
        yield return Say("menu_2");
        yield return Wait(4f);
        Click("Langue");
        yield return Wait(1.2f);
        Click("More settings");
        yield return Wait(3f);
        Click("Back");
        yield return Wait(0.5f);
        Click("Back");
        yield return Wait(0.6f);
        Click("Records");
        yield return Say("menu_4");
        yield return Wait(5f);
        Click("Back");
        yield return Wait(0.6f);
        Click("Missions");
        yield return Say("mis_1");
        yield return Wait(3f);

        bool loaded = false;
        UnityEngine.Events.UnityAction<Scene, LoadSceneMode> onLoad = (s, m) => loaded = true;
        SceneManager.sceneLoaded += onLoad;
        Click("4.");
        yield return Until(() => loaded, 10f);
        SceneManager.sceneLoaded -= onLoad;
        yield return null;
        yield return null;
        Rebind();
        overlay.Hud(true);
        Cue("mission loaded " + loaded);

        // hill start: stop at the line on the slope, handbrake, pull away without rolling back
        Still(new Vector3(-20f, 6.8f, -177.5f), new Vector3(-25f, 0.5f, -186f), 48f);   // high enough to see over the guard rail
        pilot.DriveThrough(new[] { new Vector3(-31f, 0f, -186f), new Vector3(-21f, 0f, -186f) }, 11f);   // it stops ~2 m before the last point
        yield return Until(() => pilot.Arrived && car.IsStopped, 15f);
        CarInput.ScriptHandbrake = true;
        Cue("at the line");
        Label("Mission · Hill start", "Stop at the line, handbrake, pull away without rolling back");
        yield return Wait(2.5f);
        pilot.Hold(12f);
        CarInput.ScriptHandbrake = true;
        yield return Wait(0.9f);
        CarInput.ScriptHandbrake = false;
        yield return Until(() => car.Position.x > -14f, 10f);
        View(CameraFollow.View.Chase);
        pilot.DriveThrough(new[] { new Vector3(0f, 0f, -186f), new Vector3(6f, 0f, -186f) }, 12f);
        yield return Until(() => runner.IsFinished || (pilot.Arrived && car.IsStopped), 15f);
        CarInput.ScriptHandbrake = true;
        yield return Until(() => runner.IsFinished, 5f);
        Cue("mission finished " + runner.IsFinished);
        NoLabel();
        yield return Say("mis_2");
        yield return Wait(6f);
        yield return Quiet();
    }

    // ------------------------------------------------------------------ under the hood, credits

    IEnumerator Outro()
    {
        overlay.Hud(false);
        var gfx = FindFirstObjectByType<GraphicsQuality>();
        film.Orbit(new Vector3(20f, 0f, 10f), null, 150f, 55f, 5f, 300f, 50f);
        yield return Wait(0.3f);
        yield return Say("hood_1");
        yield return Card("Under the hood", "220+ automated tests", "Plain C# rules, tested outside Unity  ·  PlayMode tests in the real town", 9f, 0.55f);
        Label("Graphics: Low", "Three tiers, picked from the machine");
        if (gfx != null) gfx.Set(GraphicsTier.Low, "demo video");
        yield return Say("hood_2");
        yield return Wait(2.5f);
        Label("Graphics: Medium", "Three tiers, picked from the machine");
        if (gfx != null) gfx.Set(GraphicsTier.Medium, "demo video");
        yield return Wait(2.5f);
        Label("Graphics: High", "Three tiers, picked from the machine");
        if (gfx != null) gfx.Set(GraphicsTier.High, "demo video");
        yield return Wait(2.5f);
        NoLabel();
        yield return Quiet();

        SkipTo(17.5f);
        film.Orbit(new Vector3(0f, 0f, -100f), null, 430f, 360f, 2.5f, 170f, 45f);
        StartCoroutine(TimeLapse(0.35f, 16f));
        yield return Wait(1f);
        yield return Say("outro_1");
        yield return Card("Thanks for watching", "Driving Permit", "Soulaimane Lbah  ·  ENSAM  ·  Unity 6", 9f);
        yield return Quiet();
        yield return Wait(1f);
    }
}
