using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DrivingPermit.Rules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DrivingPermit.Tests
{
    /// <summary>
    /// End-to-end tests in the real Town scene: the car is moved through the real triggers
    /// and the real Examiner must record exactly the expected faults.
    /// Any Debug.LogError (e.g. a missing Inspector reference) fails the test.
    /// </summary>
    public class TownPlayModeTests
    {
        ExamRunner runner;
        CarState car;
        Rigidbody body;
        CarController controller;
        DebugTeleporter teleporter;
        ParkingChecker parking;

        [UnitySetUp]
        public IEnumerator LoadTown()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene("Town");
            yield return null;
            yield return null;
            runner = Object.FindFirstObjectByType<ExamRunner>();
            car = Object.FindFirstObjectByType<CarState>();
            controller = Object.FindFirstObjectByType<CarController>();
            teleporter = Object.FindFirstObjectByType<DebugTeleporter>();
            parking = Object.FindFirstObjectByType<ParkingChecker>();
            Assert.IsNotNull(runner, "ExamRunner");
            Assert.IsNotNull(car, "CarState");
            Assert.IsNotNull(controller, "CarController");
            Assert.IsNotNull(teleporter, "DebugTeleporter");
            Assert.IsNotNull(parking, "ParkingChecker");
            body = car.GetComponent<Rigidbody>();
            // Wandering civilians would make the exam tests random: count them, then remove them.
            var spawner = Object.FindFirstObjectByType<CivilianSpawner>();
            spawnedCivilians = spawner != null ? spawner.Spawned : -1;
            foreach (Civilian c in Object.FindObjectsByType<Civilian>(FindObjectsSortMode.None)) { if (c.Standing) standingCivilians++; Object.Destroy(c.gameObject); }
            // Same for the AI traffic: count it, keep one car (switched off) as a template for the traffic tests.
            network = Object.FindFirstObjectByType<TrafficNetwork>();
            traffic = Object.FindFirstObjectByType<TrafficSpawner>();
            spawnedTraffic = traffic != null ? traffic.Cars.Count : -1;
            if (traffic != null)
            {
                traffic.enabled = false;
                foreach (AICar c in traffic.Cars) Object.Destroy(c.gameObject);
            }
            yield return Simulate(1f);
        }

        int spawnedCivilians, standingCivilians;
        int spawnedTraffic;
        TrafficNetwork network;
        TrafficSpawner traffic;

        [TearDown]
        public void Restore() => Time.timeScale = 1f;

        // ---------------------------------------------------------------- helpers

        static IEnumerator Simulate(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
        }

        /// <summary>Take the wheel away from the player: no torque, no brake, scripted velocity.</summary>
        void Autopilot()
        {
            controller.enabled = false;
            foreach (WheelCollider w in car.GetComponentsInChildren<WheelCollider>())
            {
                w.motorTorque = 0f;
                w.brakeTorque = 0f;
                w.steerAngle = 0f;
            }
        }

        IEnumerator Place(Vector3 pos, float yaw)
        {
            Autopilot();
            var rot = Quaternion.Euler(0f, yaw, 0f);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = pos;
            body.rotation = rot;
            body.transform.SetPositionAndRotation(pos, rot);
            yield return Simulate(0.5f);
        }

        void Hold(float kmh)
        {
            Vector3 v = car.Forward * (kmh / 3.6f);
            v.y = body.linearVelocity.y;
            body.linearVelocity = v;
            body.angularVelocity = Vector3.zero;
        }

        IEnumerator Drive(float kmh, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.fixedDeltaTime)
            {
                Hold(kmh);
                yield return new WaitForFixedUpdate();
            }
        }

        int Count(string rule) => runner.Faults.Count(f => f.Rule == rule);
        Fault First(string rule) => runner.Faults.First(f => f.Rule == rule);

        TrafficLight NorthboundLight()
        {
            return Object.FindObjectsByType<TrafficLightLine>(FindObjectsSortMode.None)
                         .Where(l => Vector3.Dot(l.transform.forward, Vector3.forward) > 0.9f)
                         .OrderBy(l => Vector3.Distance(l.transform.position, new Vector3(2f, 1.5f, -4.75f))).First().Light;
        }

        // ---------------------------------------------------------------- tests

        // ---------------------------------------------------------------- Step 1: physics, anti-flip, ABS

        /// <summary>A big flat pad far from the town, so nothing gets in the way at speed.</summary>
        IEnumerator OnTestPad(Vector3 start, float kmh)
        {
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Test pad";
            pad.transform.position = new Vector3(3000f, -0.5f, 3000f);
            pad.transform.localScale = new Vector3(1200f, 1f, 1200f);
            yield return Place(start, 0f);
            // Hold the start speed for a few physics steps so CarState and the wheels catch up.
            for (int i = 0; i < 5; i++)
            {
                Hold(kmh);
                foreach (WheelCollider w in car.GetComponentsInChildren<WheelCollider>()) w.brakeTorque = 0f;
                yield return new WaitForFixedUpdate();
            }
            Assert.Greater(car.SpeedKmh, kmh - 5f, "start speed reached");
            controller.enabled = true;
        }

        Keyboard VirtualKeyboard(out InputSettings previous)
        {
            previous = InputSystem.settings;
            var settings = ScriptableObject.CreateInstance<InputSettings>();
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = settings;
            return InputSystem.AddDevice<Keyboard>();
        }

        [UnityTest]
        public IEnumerator Full_lock_turn_at_90_kmh_does_not_flip_the_car()
        {
            var stability = car.GetComponent<VehicleStability>();
            Assert.IsNotNull(stability, "VehicleStability on the car");
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnTestPad(new Vector3(3000f, 0.7f, 2600f), 90f);
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.D));
                float maxRoll = 0f, minUp = 1f, limitAtSpeed = 0f;
                for (float t = 0f; t < 6f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    maxRoll = Mathf.Max(maxRoll, stability.RollDegrees);
                    minUp = Mathf.Min(minUp, car.transform.up.y);
                    if (t < 0.5f) limitAtSpeed = Mathf.Max(limitAtSpeed, controller.SteerLimit);
                }
                Debug.Log($"[Test] 90 km/h full lock: max roll {maxRoll:0.0} deg, min up.y {minUp:0.00}, speed now {car.SpeedKmh:0}, steer limit at speed {limitAtSpeed:0.0}");
                Assert.Greater(minUp, 0.9f, "car stays upright");
                Assert.Less(maxRoll, 12f, "body roll stays small");
                Assert.Less(limitAtSpeed, 12f, "steering is limited at speed");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Emergency_brake_at_70_kmh_with_steering_uses_abs_and_still_turns()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnTestPad(new Vector3(3000f, 0.7f, 2600f), 70f);
                float yaw0 = car.transform.eulerAngles.y;
                Vector3 p0 = car.Position;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S, Key.A));
                bool sawAbs = false;
                float t = 0f, maxSideways = 0f;
                for (; t < 8f && car.SpeedKmh > 2f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    sawAbs |= controller.AbsActive;
                    maxSideways = Mathf.Max(maxSideways, Mathf.Abs(Vector3.Dot(body.linearVelocity, car.transform.right)));
                }
                float turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, car.transform.eulerAngles.y));
                float distance = Vector3.Distance(p0, car.Position);
                Debug.Log($"[Test] ABS stop from 70: {t:0.00} s, {distance:0.0} m, turned {turned:0.0} deg, pulses {controller.AbsPulses}, max sideways {maxSideways:0.0} m/s");
                Assert.Less(car.SpeedKmh, 3f, "car stops");
                Assert.IsTrue(sawAbs, "ABS released a wheel at least once");
                Assert.Greater(turned, 8f, "front wheels kept rolling, so the car still turned");
                Assert.Less(distance, 45f, "stops in a sensible distance");
                Assert.Less(maxSideways, 4f, "no spin: the car turns, it does not slide sideways");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        // ---------------------------------------------------------------- Step 2: tyre audio from slip

        /// <summary>On the test pad at <paramref name="kmh"/>, hold <paramref name="keys"/> and record the loudest tyre levels.</summary>
        IEnumerator TyreRun(float kmh, float seconds, Key[] keys, float[] result)
        {
            TyreAudio tyres = car.GetComponentInChildren<TyreAudio>();
            Assert.IsNotNull(tyres, "TyreAudio on the car");
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnTestPad(new Vector3(3000f, 0.7f, 2600f), kmh);
                InputSystem.QueueStateEvent(kb, new KeyboardState(keys));
                float maxSkid = 0f, maxScrub = 0f, sumSkid = 0f, sumScrub = 0f;
                int steps = 0;
                for (float t = 0f; t < seconds && car.SpeedKmh > 5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (t < 0.1f) continue;                       // let the wheels spin up after the teleport
                    maxSkid = Mathf.Max(maxSkid, tyres.SkidTarget);
                    maxScrub = Mathf.Max(maxScrub, tyres.ScrubTarget);
                    sumSkid += tyres.SkidTarget;
                    sumScrub += tyres.ScrubTarget;
                    steps++;
                }
                result[0] = maxSkid;
                result[1] = maxScrub;
                result[2] = steps > 0 ? sumSkid / steps : 0f;     // average = what you hear over time
                result[3] = steps > 0 ? sumScrub / steps : 0f;
                Debug.Log($"[Test] tyres at {kmh} km/h with [{string.Join("+", keys)}]: skid peak {maxSkid:0.00} avg {result[2]:0.00}, scrub peak {maxScrub:0.00} avg {result[3]:0.00}");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Tyres_are_silent_when_cruising_straight()
        {
            var r = new float[4];
            yield return TyreRun(50f, 2f, new Key[0], r);
            Assert.Less(r[0], 0.05f, "no screech");
            Assert.Less(r[1], 0.05f, "no scrub");
        }

        [UnityTest]
        public IEnumerator Tyres_screech_when_the_car_slides_in_a_hard_turn()
        {
            var r = new float[4];
            yield return TyreRun(70f, 2f, new[] { Key.D }, r);
            Assert.Greater(r[0], 0.3f, "screech from sideways slip");
        }

        [UnityTest]
        public IEnumerator Handbrake_lock_scrubs_but_an_abs_stop_stays_quiet()
        {
            var locked = new float[4];
            yield return TyreRun(50f, 1.5f, new[] { Key.Space }, locked);
            Assert.Greater(locked[3], 0.5f, "locked rear wheels scrub continuously");

            var abs = new float[4];
            yield return TyreRun(50f, 1.5f, new[] { Key.S }, abs);
            Assert.Less(abs[3], locked[3] * 0.6f, "ABS keeps the wheels rolling: short chirps, much less scrub on average");
        }

        // ---------------------------------------------------------------- Step 3: minimap and route guidance

        [UnityTest]
        public IEnumerator Route_guidance_starts_with_the_first_instruction()
        {
            var nav = Object.FindFirstObjectByType<RouteNavigator>();
            Assert.IsNotNull(nav, "RouteNavigator");
            yield return null;
            Assert.IsTrue(nav.Ready);
            Assert.IsFalse(nav.OffRoute, "the car starts on the route");
            Assert.AreEqual(Maneuver.Straight, nav.NextManeuver);
            Assert.That(nav.DistanceToManeuver, Is.InRange(15f, 40f), "South Road crossing ahead");
            Assert.Greater(nav.RemainingDistance, 600f, "whole exam route ahead");
        }

        [UnityTest]
        public IEnumerator Minimap_shows_the_route_line_and_the_driving_camera_does_not()
        {
            var map = Object.FindFirstObjectByType<Minimap>();
            Assert.IsNotNull(map, "Minimap");
            int layer = LayerMask.NameToLayer("Minimap");
            Assert.GreaterOrEqual(layer, 0, "Minimap layer");
            Assert.AreEqual(0, Camera.main.cullingMask & (1 << layer), "driving camera hides the route line");

            Camera mapCam = map.GetComponentInChildren<Camera>();
            Assert.IsNotNull(mapCam.targetTexture, "minimap renders into a texture");
            yield return null;
            mapCam.Render();
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = mapCam.targetTexture;
            int w = mapCam.targetTexture.width, h = mapCam.targetTexture.height;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            int blue = 0;
            foreach (Color32 c in tex.GetPixels32())
                if (c.b > 200 && c.r < 110 && c.g > 120) blue++;
            Object.Destroy(tex);
            Debug.Log($"[Test] minimap {w}x{h}: {blue} route-line pixels");
            Assert.Greater(blue, w * 2, "the blue route line is visible on the minimap");
        }

        /// <summary>Renders the driving view WITH the HUD into Screenshots/ (batch mode has no screen to capture).</summary>
        static void SaveHudScreenshot(string file)
        {
            Canvas canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(c => c.isRootCanvas);
            Camera cam = Camera.main;
            RenderMode mode = canvas.renderMode;
            Camera oldCam = canvas.worldCamera;
            var rt = new RenderTexture(1920, 1080, 24);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                // The real HUD is a screen overlay. Here it is a plane in front of the camera: in a
                // cockpit (short near plane) it must sit closer than the steering wheel (0.35 m).
                canvas.planeDistance = cam.nearClipPlane < 0.1f ? 0.2f : 1f;
                cam.targetTexture = rt;
                Canvas.ForceUpdateCanvases();
                foreach (var m in Object.FindObjectsByType<Minimap>(FindObjectsSortMode.None))
                    m.GetComponentInChildren<Camera>().Render();
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));
                if (System.IO.Directory.Exists(dir)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, file), tex.EncodeToPNG());
                Object.Destroy(tex);
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                canvas.renderMode = mode;
                canvas.worldCamera = oldCam;
                rt.Release();
            }
        }

        [UnityTest]
        public IEnumerator Hud_screenshots_with_minimap()
        {
            yield return Simulate(0.5f);
            SaveHudScreenshot("20_hud_minimap_start.png");
            yield return Place(new Vector3(158f, 0.7f, 40f), 180f);   // East Street, STOP ahead
            yield return Simulate(0.5f);
            SaveHudScreenshot("21_hud_minimap_stop_ahead.png");
            yield return Place(new Vector3(2f, 0.7f, 76f), 0f);       // just before the roundabout
            yield return Simulate(0.5f);
            SaveHudScreenshot("22_hud_minimap_roundabout.png");
        }

        [UnityTest]
        public IEnumerator Route_guidance_follows_the_car_to_the_stop_sign()
        {
            var nav = Object.FindFirstObjectByType<RouteNavigator>();
            yield return Place(new Vector3(158f, 0.7f, 60f), 180f);   // East Street southbound
            yield return null;
            Assert.IsFalse(nav.OffRoute);
            Assert.AreEqual(Maneuver.Stop, nav.NextManeuver);
            Assert.That(nav.DistanceToManeuver, Is.InRange(45f, 60f));
            Assert.That(nav.Instruction, Does.Contain("STOP"));
        }

        [UnityTest]
        public IEnumerator Civilians_spawn_on_the_pavement_navmesh()
        {
            Assert.Greater(spawnedCivilians, 10, "civilians spawned");
            yield break;
        }

        [UnityTest]
        public IEnumerator Skipping_to_night_turns_the_street_lights_on()
        {
            var cycle = Object.FindFirstObjectByType<DayNightCycle>();
            var lights = Object.FindFirstObjectByType<NightLights>();
            Assert.IsNotNull(cycle, "DayNightCycle");
            Assert.IsNotNull(lights, "NightLights");
            Assert.IsFalse(cycle.IsNight, "starts by day");
            Assert.IsFalse(lights.LightsOn, "lamps off by day");
            cycle.Skip(11f); // 11:00 -> 22:00
            yield return null;
            yield return null;
            Assert.IsTrue(cycle.IsNight, "22:00 is night");
            Assert.IsTrue(lights.LightsOn, "lamps on at night");
            cycle.Skip(10f); // -> 08:00
            yield return null;
            yield return null;
            Assert.IsFalse(lights.LightsOn, "lamps off again in the morning");
        }

        [UnityTest]
        public IEnumerator Scene_loads_wired_and_car_rests_on_its_wheels()
        {
            yield return Simulate(2f);
            Assert.Less(car.SpeedKmh, 1f, "car should rest");
            Assert.That(car.Position.y, Is.InRange(0.2f, 1.2f), "car height");
            Assert.AreEqual(0, runner.Faults.Count, "no fault at rest");
        }

        [UnityTest]
        public IEnumerator Keyboard_drives_the_car_and_kmh_match_distance_over_time()
        {
            // Headless runs have no window focus: let the virtual keyboard through anyway.
            InputSettings previous = InputSystem.settings;
            var settings = ScriptableObject.CreateInstance<InputSettings>();
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = settings;

            var kb = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
                yield return null;
                Debug.Log($"[Test] virtual keyboard W pressed: {kb.wKey.isPressed}");
                yield return Simulate(2f);
                Assert.Greater(car.ForwardSpeedKmh, 8f, "W should accelerate");

                // km/h shown vs distance over time, while still accelerating.
                Vector3 start = car.Position;
                float integrated = 0f;
                float seconds = 0f;
                for (; seconds < 2f; seconds += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    integrated += car.SpeedKmh / 3.6f * Time.fixedDeltaTime;
                }
                float travelled = Vector3.Distance(start, car.Position);
                Assert.AreEqual(travelled, integrated, travelled * 0.05f + 0.3f, "km/h must match distance / time");

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                yield return Simulate(4f);
                Assert.Less(car.ForwardSpeedKmh, 3f, "S should brake (then reverse)");

                // Low-speed full-lock turn in the empty parking lot: no sideways sliding.
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Place(new Vector3(-80f, 0.7f, -22f), 90f);
                controller.enabled = true;
                float maxLateral = 0f;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.A));
                for (float t = 0f; t < 2.5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    Vector3 right = body.rotation * Vector3.right;
                    maxLateral = Mathf.Max(maxLateral, Mathf.Abs(Vector3.Dot(body.linearVelocity, right)));
                }
                Debug.Log($"[Test] low-speed turn: {car.SpeedKmh:0.0} km/h, max sideways {maxLateral:0.00} m/s");
                Assert.Less(maxLateral, 1.5f, "car slides sideways at low speed");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null)
                {
                    InputSystem.settings = previous;
                    Object.Destroy(settings);
                }
            }
        }

        [UnityTest]
        public IEnumerator Speeding_55_in_50_for_3s_gives_exactly_one_fault()
        {
            yield return Place(new Vector3(2f, 0.7f, -140f), 0f);
            yield return Drive(55f, 3.2f);
            Assert.AreEqual(1, Count(SpeedLimitRule.RuleName));
            Assert.AreEqual(Severity.Minor, First(SpeedLimitRule.RuleName).Severity);
        }

        [UnityTest]
        public IEnumerator Rolling_through_stop_at_3_kmh_is_a_serious_fault()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(158f, 0.7f, 20f), 180f);
            while (car.Position.z > 1f) { Hold(3f); yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(1, Count(StopSignRule.RuleName));
            Assert.AreEqual(Severity.Serious, First(StopSignRule.RuleName).Severity);
        }

        [UnityTest]
        public IEnumerator Full_stop_before_the_line_is_not_a_fault()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(158f, 0.7f, 22f), 180f);
            while (car.Position.z > 8f) { Hold(10f); yield return new WaitForFixedUpdate(); }
            yield return Drive(0f, 1f);
            Assert.IsTrue(car.IsStopped);
            while (car.Position.z > 0f) { Hold(10f); yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(0, Count(StopSignRule.RuleName));
        }

        [UnityTest]
        public IEnumerator Entering_on_red_is_a_serious_fault()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(2f, 0.7f, -25f), 0f);
            TrafficLight light = NorthboundLight();
            float guard = 0f;
            while (!(light.Color == LightColor.Red && light.TimeInColor < 3f) && guard < 60f)
            {
                guard += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(LightColor.Red, light.Color);
            while (car.Position.z < 2f) { Hold(30f); yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(1, Count(RedLightRule.RuleName));
            Assert.AreEqual(Severity.Serious, First(RedLightRule.RuleName).Severity);
        }

        float NoseZ() => car.GetComponentsInChildren<Collider>()
                             .Where(c => c.enabled && !c.isTrigger && !(c is WheelCollider)).Max(c => c.bounds.max.z);

        [UnityTest]
        public IEnumerator Stopping_on_the_line_at_red_is_fine_and_a_little_over_it_is_minor()
        {
            Time.timeScale = 4f;
            yield return Place(new Vector3(2f, 0.7f, -25f), 0f);
            TrafficLight light = NorthboundLight();
            TrafficLightLine line = Object.FindObjectsByType<TrafficLightLine>(FindObjectsSortMode.None).First(l => l.Light == light);
            float lineZ = line.transform.position.z - 0.25f;
            float guard = 0f;
            while (!(light.Color == LightColor.Red && light.TimeInColor < 2f) && guard < 60f)
            {
                guard += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(LightColor.Red, light.Color);
            while (NoseZ() - lineZ < 0.3f) { Hold(8f); yield return new WaitForFixedUpdate(); }
            Hold(0f);
            yield return Simulate(2f);
            Debug.Log($"[Test] red light: stopped with the nose {NoseZ() - lineZ:0.00} m over the line");
            Assert.AreEqual(0, Count(RedLightRule.RuleName), "stopped on the line: no fault");
            while (NoseZ() - lineZ < 1.2f) { Hold(5f); yield return new WaitForFixedUpdate(); }
            Hold(0f);
            yield return Simulate(2f);
            Assert.AreEqual(LightColor.Red, light.Color);
            Assert.AreEqual(1, Count(RedLightRule.RuleName));
            Assert.AreEqual(Severity.Minor, First(RedLightRule.RuleName).Severity, "a little over the line: minor, not a fail");
        }

        [UnityTest]
        public IEnumerator Entering_on_fresh_amber_close_to_the_line_is_allowed()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(2f, 0.7f, -11f), 0f);
            TrafficLight light = NorthboundLight();
            float guard = 0f;
            while (light.Color != LightColor.Green && guard < 60f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            while (light.Color != LightColor.Amber && guard < 60f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(LightColor.Amber, light.Color);
            while (car.Position.z < 2f) { Hold(40f); yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(0, Count(RedLightRule.RuleName));
        }

        [UnityTest]
        public IEnumerator Parking_pose_A_passes()
        {
            teleporter.PlaceParkingPose(0);
            yield return Simulate(1f);
            Assert.IsTrue(parking.IsInBayArea);
            ParkingResult r = parking.JudgeNow();
            Assert.IsTrue(r.Passed, r.Summary);
        }

        [UnityTest]
        public IEnumerator Parking_pose_B_15_degrees_fails()
        {
            teleporter.PlaceParkingPose(1);
            yield return Simulate(1f);
            ParkingResult r = parking.JudgeNow();
            Assert.IsFalse(r.Passed, r.Summary);
            Assert.IsFalse(r.Straight);
            Assert.AreEqual(1, Count(ParkingTestRule.RuleName));
        }

        [UnityTest]
        public IEnumerator Parking_pose_C_half_out_fails()
        {
            teleporter.PlaceParkingPose(2);
            yield return Simulate(1f);
            ParkingResult r = parking.JudgeNow();
            Assert.IsFalse(r.Passed, r.Summary);
            Assert.IsFalse(r.Inside);
        }

        [UnityTest]
        public IEnumerator Hitting_a_parked_car_is_one_serious_collision()
        {
            yield return Place(new Vector3(-86f, 0.7f, -29f), 180f);
            yield return Drive(20f, 2.5f);
            Assert.AreEqual(1, Count(CollisionRule.RuleName));
            Assert.AreEqual(Severity.Serious, First(CollisionRule.RuleName).Severity);
        }

        [UnityTest]
        public IEnumerator Driving_onto_occupied_zebra_crossing_is_serious()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(2f, 0.7f, -72f), 0f);
            ZebraCrossing crossing = ZebraCrossing.All.OrderBy(z => Vector3.Distance(z.Center, car.Position)).First(); // Avenue crossing ahead
            var ped = Object.FindFirstObjectByType<Pedestrian>();
            float guard = 0f;
            // drive off as the pedestrian is about to reach the car's lane (x = 2 m)
            while (!(ped.IsWalking && ped.Position.x > -1f) && guard < 40f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.IsTrue(crossing.IsOccupied);
            yield return Drive(20f, 2.5f);
            Assert.GreaterOrEqual(Count(PedestrianRule.RuleName), 1);
            Assert.AreEqual(Severity.Serious, First(PedestrianRule.RuleName).Severity);
        }

        [UnityTest]
        public IEnumerator Driving_on_once_the_pedestrian_has_crossed_your_lane_is_not_a_fault()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(2f, 0.7f, -72f), 0f);              // Avenue northbound, waiting before the zebra
            var ped = Object.FindFirstObjectByType<Pedestrian>();
            float guard = 0f;
            while (!(ped.IsWalking && ped.Position.x > 4.9f) && guard < 40f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.IsTrue(ped.IsWalking, "still on the crossing, walking away from the car's lane");
            yield return Drive(20f, 2.5f);
            Assert.AreEqual(0, Count(PedestrianRule.RuleName), "the pedestrian had already crossed the car's lane");
        }

        [UnityTest]
        public IEnumerator Zebra_pedestrian_waits_for_cars_that_cannot_stop_and_lets_a_waiting_car_go()
        {
            Time.timeScale = 5f;
            ZebraCrossing crossing = ZebraCrossing.All.OrderBy(z => Vector3.Distance(z.Center, new Vector3(0f, 0f, -60f))).First();
            var ped = Object.FindFirstObjectByType<Pedestrian>();

            // 50 km/h, 30 m before the crossing: it could not stop, so nobody steps out
            yield return Place(new Vector3(2f, 0.7f, -94f), 0f);
            for (int i = 0; i < 5; i++) { Hold(50f); yield return new WaitForFixedUpdate(); }
            Assert.IsFalse(crossing.MayStepOut(car), "never step out in front of a car that cannot stop");

            // stopped at the line: the driver is giving way, so the pedestrian crosses
            yield return Place(new Vector3(2f, 0.7f, -70f), 0f);
            Assert.IsTrue(crossing.MayStepOut(car));
            float guard = 0f;
            while (!ped.IsWalking && guard < 40f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.IsTrue(ped.IsWalking, "crosses in front of the waiting car");
            while (ped.IsWalking && guard < 60f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.IsFalse(ped.IsWalking, "finished crossing");
            Assert.IsFalse(crossing.IsOccupied);

            // now it is the car's turn: nobody steps out, and the pedestrian stays on the far pavement
            Assert.IsTrue(crossing.CarHasTurn, "the car waited: it gets its turn");
            Assert.IsFalse(crossing.MayStepOut(car));
            Vector3 across = ped.Position;
            for (float t = 0f; t < 6f; t += Time.fixedDeltaTime)
            {
                Assert.IsFalse(ped.IsWalking, $"no crossing back at {t:0.0} s");
                yield return new WaitForFixedUpdate();
            }
            Assert.Less(Vector3.Distance(across, ped.Position), 0.1f);
            yield return Drive(20f, 2.5f);
            Assert.AreEqual(0, Count(PedestrianRule.RuleName), "drove on during its turn: no fault");
            Debug.Log($"[Test] zebra: pedestrian crossed in front of the waiting car, then waited on the far side ({ped.Position.x:0.0}, {ped.Position.z:0.0})");
        }

        /// <summary>
        /// Rue East eastbound, right turn at the north-east corner into East Street southbound.
        /// <paramref name="indicator"/> is shown before the turn; it is switched off
        /// <paramref name="offAfterSeconds"/> after leaving the corner (negative = never).
        /// </summary>
        IEnumerator RightTurnAtCorner(TurnSignal indicator, float offAfterSeconds)
        {
            Time.timeScale = 4f;
            TurnSignals signals = car.GetComponent<TurnSignals>();
            yield return Place(new Vector3(125f, 0.7f, 108f), 90f);
            signals.Set(indicator);

            const float kmh = 20f;
            while (car.Position.x < 152f) { Hold(kmh); yield return new WaitForFixedUpdate(); }

            float w = kmh / 3.6f / 6f; // 6 m radius
            while (Mathf.DeltaAngle(car.HeadingDeg, 180f) > 1f)
            {
                body.linearVelocity = car.Forward * (kmh / 3.6f);
                body.angularVelocity = new Vector3(0f, w, 0f);
                yield return new WaitForFixedUpdate();
            }
            body.rotation = Quaternion.Euler(0f, 180f, 0f);

            while (car.Position.z > 92f) { Hold(kmh); yield return new WaitForFixedUpdate(); } // out of the corner zone
            for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
            {
                if (offAfterSeconds >= 0f && t >= offAfterSeconds) signals.Set(TurnSignal.Off);
                Hold(kmh);
                yield return new WaitForFixedUpdate();
            }
        }

        [UnityTest]
        public IEnumerator Turning_without_indicator_is_a_fault()
        {
            yield return RightTurnAtCorner(TurnSignal.Off, -1f);
            Assert.AreEqual(1, Count(IndicatorRule.RuleName));
            StringAssert.Contains("without indicating", First(IndicatorRule.RuleName).Description);
        }

        [UnityTest]
        public IEnumerator Turning_with_indicator_then_cancelling_is_fine()
        {
            yield return RightTurnAtCorner(TurnSignal.Right, 1f);
            Assert.AreEqual(0, Count(IndicatorRule.RuleName));
        }

        [UnityTest]
        public IEnumerator Indicator_left_on_after_the_turn_is_a_fault()
        {
            yield return RightTurnAtCorner(TurnSignal.Right, -1f);
            Assert.AreEqual(1, Count(IndicatorRule.RuleName));
            StringAssert.Contains("left on", First(IndicatorRule.RuleName).Description);
        }

        [UnityTest]
        public IEnumerator Finishing_shows_report_and_decides_by_thresholds()
        {
            yield return Place(new Vector3(2f, 0.7f, -140f), 0f);
            yield return Drive(55f, 3.2f);           // one minor fault
            runner.Finish();
            yield return null;
            Assert.IsTrue(runner.IsFinished);
            Assert.IsTrue(runner.Report.Decision.Passed, runner.Report.Decision.Reason);
            Assert.AreEqual(1, runner.Report.Faults.Count);
            Assert.IsTrue(GameObject.Find("Report panel") != null, "report panel should be visible");
            Time.timeScale = 1f;
        }

        // ---------------------------------------------------------------- Step 4: AI traffic

        AICar SpawnAI(int lane, float s, float kmh, int seed = 1)
        {
            Assert.IsNotNull(traffic, "the scene has AI traffic");
            int pick = seed % traffic.Prefabs.Count;
            if (traffic.Prefabs[pick].IsBus) pick = (pick + 1) % traffic.Prefabs.Count;   // the old tests mean a car
            AICar ai = Object.Instantiate(traffic.Prefabs[pick]);
            ai.Init(network, lane, s, seed, kmh / 3.6f);
            return ai;
        }

        /// <summary>The straight road lane through <paramref name="p"/> going <paramref name="dir"/>.</summary>
        int LaneThrough(Vector2 p, Vector2 dir)
        {
            for (int i = 0; i < network.LaneCount; i++)
            {
                TrafficNetwork.Lane l = network.Info(i);
                if (l.junction >= 0 || l.turn != 0 || l.points.Length != 2) continue;
                Vector2 a = l.points[0], b = l.points[1], d = (b - a).normalized;
                if (Vector2.Dot(d, dir) < 0.99f) continue;
                float along = Vector2.Dot(p - a, d);
                if (along < 0f || along > (b - a).magnitude) continue;
                if ((p - a - d * along).magnitude < 0.5f) return i;
            }
            Assert.Fail($"no lane through {p} going {dir}");
            return -1;
        }

        /// <summary>Park the player's car far away on a test pad so it is not in the AI cars' way.</summary>
        IEnumerator PlayerOutOfTheWay()
        {
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Test pad";
            pad.transform.position = new Vector3(3000f, -0.5f, 3000f);
            pad.transform.localScale = new Vector3(100f, 1f, 100f);
            yield return Place(new Vector3(3000f, 0.7f, 3000f), 0f);
        }

        [UnityTest]
        public IEnumerator Ai_traffic_spawns_on_the_lane_network()
        {
            Assert.AreEqual(20, spawnedTraffic, "AI cars spawned");
            Assert.Greater(network.LaneCount, 100, "lanes generated from the roads");
            int lights = 0, stops = 0;
            for (int i = 0; i < network.LaneCount; i++)
            {
                TrafficNetwork.Lane l = network.Info(i);
                Assert.Greater(l.next.Length, 0, $"lane {i} leads somewhere");
                if (l.trafficLight != null) lights++;
                if (l.stopSign) stops++;
            }
            Assert.AreEqual(8, lights, "the 4 approaches of each of the two signalised crossroads");
            Assert.AreEqual(16, stops, "the 10 original + 6 north-district STOP lines (Market Street / Rue has lights now)");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Ai_car_stops_at_red_and_goes_on_green()
        {
            Time.timeScale = 5f;
            yield return PlayerOutOfTheWay();
            TrafficLight light = NorthboundLight();
            int lane = LaneThrough(new Vector2(2f, -50f), Vector2.up);
            Assert.AreSame(light, network.Info(lane).trafficLight);
            float stopAt = network.Info(lane).stopAt;

            float guard = 0f;
            while (!(light.Color == LightColor.Red && light.TimeInColor < 1f) && guard < 60f)
            { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.AreEqual(LightColor.Red, light.Color);

            AICar ai = SpawnAI(lane, stopAt - 50f, 50f);
            float maxFront = float.NegativeInfinity, stoppedFor = 0f;
            while (light.Color == LightColor.Red)
            {
                if (ai.Lane == lane) maxFront = Mathf.Max(maxFront, ai.DistanceAlong + ai.HalfLength);
                if (ai.Speed < 0.1f) stoppedFor += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"TRAFFICTEST red: front stopped {stopAt - maxFront:F2} m before the line, stopped {stoppedFor:F1} s");
            Assert.AreEqual(lane, ai.Lane, "still waiting on its lane");
            Assert.LessOrEqual(maxFront, stopAt + 0.2f, "never crossed the line on red");
            Assert.Less(stopAt - maxFront, 4f, "stopped close to the line");
            Assert.Greater(stoppedFor, 2f, "waited for the green");

            guard = 0f;
            while (ai.Lane == lane && guard < 8f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.AreNotEqual(lane, ai.Lane, "drove on when the light turned green");
            Object.Destroy(ai.gameObject);
        }

        [UnityTest]
        public IEnumerator Ai_car_makes_a_full_stop_at_a_stop_sign()
        {
            Time.timeScale = 5f;
            yield return PlayerOutOfTheWay();
            int lane = LaneThrough(new Vector2(82f, -50f), Vector2.up);          // Market Street northbound
            Assert.IsTrue(network.Info(lane).stopSign);
            float stopAt = network.Info(lane).stopAt;
            AICar ai = SpawnAI(lane, stopAt - 35f, 30f);

            float stillNearLine = 0f, guard = 0f, firstOverLine = -1f;
            while (ai.Lane == lane && guard < 20f)
            {
                float front = ai.DistanceAlong + ai.HalfLength;
                if (ai.Speed < 0.3f && stopAt - front < 3f) stillNearLine += Time.fixedDeltaTime;
                if (front > stopAt + 0.3f && firstOverLine < 0f) firstOverLine = stillNearLine;
                guard += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            if (firstOverLine < 0f) firstOverLine = stillNearLine;
            Debug.Log($"TRAFFICTEST stop sign: stood {firstOverLine:F2} s at the line before crossing");
            Assert.AreNotEqual(lane, ai.Lane, "went on after the stop");
            Assert.GreaterOrEqual(firstOverLine, 1f, "stood still at the line for at least 1 s before crossing it");
            Object.Destroy(ai.gameObject);
        }

        [UnityTest]
        public IEnumerator Ai_car_keeps_its_distance_and_never_hits_the_stopped_player()
        {
            Time.timeScale = 5f;
            yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);     // Boulevard eastbound, standing still
            Vector3 playerStart = car.Position;
            int lane = LaneThrough(new Vector2(-100f, -2f), Vector2.right);
            AICar ai = SpawnAI(lane, 8f, 60f);                          // 60 km/h, 70 m behind the player

            float minGap = float.PositiveInfinity;
            for (float t = 0f; t < 12f; t += Time.fixedDeltaTime)
            {
                float gap = (car.Position.x - 2.2f) - (ai.transform.position.x + ai.HalfLength);
                minGap = Mathf.Min(minGap, gap);
                yield return new WaitForFixedUpdate();
            }
            Debug.Log($"TRAFFICTEST queue: closest gap {minGap:F2} m, waiting for '{ai.WaitingFor}'");
            Assert.Less(ai.Speed, 0.1f, "stopped behind the player");
            Assert.That(minGap, Is.InRange(1f, 5f), "stopped a safe car-gap behind");
            Assert.AreEqual("player's car", ai.WaitingFor);
            Assert.AreEqual(0, Count(CollisionRule.RuleName), "no collision");
            Assert.Less(Vector3.Distance(playerStart, car.Position), 0.3f, "the player was not pushed");
            Object.Destroy(ai.gameObject);
        }

        [UnityTest]
        public IEnumerator Ai_traffic_drives_through_town_for_two_minutes_without_a_crash()
        {
            Time.timeScale = 6f;
            yield return PlayerOutOfTheWay();
            var cars = new System.Collections.Generic.List<AICar>();
            var placed = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < network.LaneCount && cars.Count < 12; i += 3)
            {
                TrafficNetwork.Lane l = network.Info(i);
                float len = network.Path(i).Length;
                if (l.junction >= 0 || l.turn != 0 || len < 30f) continue;
                Vector3 p = network.PointOn(i, len * 0.4f, out _);
                if (placed.Any(q => Vector3.Distance(p, q) < 25f)) continue;
                placed.Add(p);
                cars.Add(SpawnAI(i, len * 0.4f, 30f, seed: 100 + i));
            }
            Assert.AreEqual(12, cars.Count);

            var travelled = new float[cars.Count];
            var last = cars.Select(c => c.transform.position).ToArray();
            var boxes = cars.Select(c => c.GetComponent<BoxCollider>()).ToArray();
            int crashes = 0, junctionEntries = 0;
            var lastLane = cars.Select(c => c.Lane).ToArray();
            float worstWait = 0f;
            string crashInfo = "";
            for (float t = 0f; t < 120f; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                for (int i = 0; i < cars.Count; i++)
                {
                    travelled[i] += Vector3.Distance(last[i], cars[i].transform.position);
                    last[i] = cars[i].transform.position;
                    worstWait = Mathf.Max(worstWait, cars[i].WaitingSeconds);
                    if (cars[i].Lane != lastLane[i] && network.Info(cars[i].Lane).junction >= 0 && network.Info(lastLane[i]).junction < 0)
                        junctionEntries++;
                    lastLane[i] = cars[i].Lane;
                    for (int k = i + 1; k < cars.Count; k++)
                    {
                        if (!boxes[i].bounds.Intersects(boxes[k].bounds)) continue;
                        if (Physics.ComputePenetration(boxes[i], boxes[i].transform.position, boxes[i].transform.rotation,
                                                       boxes[k], boxes[k].transform.position, boxes[k].transform.rotation, out _, out float depth)
                            && depth > 0.05f)
                        {
                            crashes++;
                            crashInfo = $"{cars[i].name} and {cars[k].name} at {cars[i].transform.position} (t={t:F1})";
                        }
                    }
                }
            }
            int moving = travelled.Count(d => d > 150f);
            Debug.Log($"TRAFFICTEST town: {moving}/12 cars drove > 150 m (min {travelled.Min():F0} m, max {travelled.Max():F0} m), " +
                      $"{junctionEntries} junction entries, worst wait {worstWait:F1} s, crashes {crashes} {crashInfo}");
            Assert.AreEqual(0, crashes, "AI cars overlapped: " + crashInfo);
            Assert.GreaterOrEqual(moving, 10, "traffic flows");
            Assert.Greater(junctionEntries, 20, "cars cross junctions");
            foreach (AICar c in cars) Object.Destroy(c.gameObject);
        }

        static void SaveCameraShot(Vector3 from, Vector3 lookAt, string file)
        {
            var camGo = new GameObject("Screenshot camera");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.cullingMask = ~(1 << LayerMask.NameToLayer("Minimap") | 1 << LayerMask.NameToLayer("Zones") | 1 << 5);
            camGo.transform.position = from;
            camGo.transform.LookAt(lookAt);
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));
            if (System.IO.Directory.Exists(dir)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, file), tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator Traffic_screenshots()
        {
            Time.timeScale = 4f;
            yield return Place(new Vector3(2f, 0.7f, -45f), 0f);       // Avenue northbound, crossroad ahead
            TrafficLight light = NorthboundLight();
            float guard = 0f;
            while (!(light.Color == LightColor.Red && light.TimeInColor < 1f) && guard < 60f)
            { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            int north = LaneThrough(new Vector2(2f, -50f), Vector2.up);
            float stopAt = network.Info(north).stopAt;
            var cars = new System.Collections.Generic.List<AICar>
            {
                SpawnAI(north, stopAt - 14f, 30f, 1),
                SpawnAI(north, stopAt - 24f, 30f, 2),
                SpawnAI(LaneThrough(new Vector2(-30f, -2f), Vector2.right), 70f, 40f, 3),
                SpawnAI(LaneThrough(new Vector2(30f, 2f), Vector2.left), 50f, 40f, 4),
                SpawnAI(LaneThrough(new Vector2(-2f, 40f), Vector2.down), 60f, 40f, 5),
                SpawnAI(LaneThrough(new Vector2(-60f, 2f), Vector2.left), 20f, 40f, 6),
            };
            yield return Simulate(6f);
            SaveHudScreenshot("23_traffic_queue_at_red.png");
            SaveCameraShot(new Vector3(0f, 24f, -42f), new Vector3(0f, 0f, -4f), "24_traffic_crossroad.png");
            foreach (AICar c in cars) Object.Destroy(c.gameObject);
        }

        // ---------------------------------------------------------------- Step 5: truck, motorcycle, pedestrians

        VehicleSwitcher Switcher()
        {
            var sw = car.GetComponent<VehicleSwitcher>();
            Assert.IsNotNull(sw, "VehicleSwitcher on the car");
            return sw;
        }

        /// <summary>On the flat test pad, stopped, driving kit `kit` (0 car, 1 truck, 2 motorcycle).</summary>
        IEnumerator OnPadIn(int kit, Vector3 start)
        {
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Test pad";
            pad.transform.position = new Vector3(3000f, -0.5f, 3000f);
            pad.transform.localScale = new Vector3(1200f, 1f, 1200f);
            yield return Place(start, 0f);
            if (kit != 0) Assert.IsTrue(Switcher().Select(kit), "switch while stopped");
            yield return Simulate(1.5f);
        }

        WheelCollider[] ActiveWheels() => car.GetComponentsInChildren<WheelCollider>();

        [UnityTest]
        public IEnumerator Vehicle_switch_cycles_car_truck_motorcycle_only_when_stopped()
        {
            VehicleSwitcher sw = Switcher();
            Assert.AreEqual(3, sw.Count);
            Assert.AreEqual("Car", sw.VehicleName, "starts in the car");
            string shown = null, refused = null;
            sw.Switched += n => shown = n;
            sw.Refused += r => refused = r;
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(0, new Vector3(3000f, 0.7f, 2500f));
                // V key -> truck.
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.V));
                yield return null;
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null;
                Assert.AreEqual("Truck", sw.VehicleName, "V switches to the truck");
                Assert.AreEqual("Truck", shown, "HUD event");
                Assert.IsFalse(car.transform.Find("WC_FL").gameObject.activeInHierarchy, "car wheels off");
                Assert.AreEqual(4500f, body.mass, 1f, "truck mass");
                yield return Simulate(2f);
                WheelCollider[] wheels = ActiveWheels();
                Assert.AreEqual(4, wheels.Length, "truck wheels");
                Assert.IsTrue(wheels.All(w => w.isGrounded), "truck rests on 4 wheels");
                float truckY = car.Position.y;

                sw.Next();
                Assert.AreEqual("Motorcycle", sw.VehicleName);
                yield return Simulate(2f);
                wheels = ActiveWheels();
                Assert.AreEqual(2, wheels.Length, "motorcycle wheels");
                Assert.IsTrue(wheels.All(w => w.isGrounded), "motorcycle rests on 2 wheels");
                Assert.Greater(car.transform.up.y, 0.99f, "motorcycle stands upright at rest");
                Assert.AreEqual(250f, body.mass, 1f, "motorcycle mass");
                Debug.Log($"[Test] rest heights: truck root {truckY:0.00} m, motorcycle root {car.Position.y:0.00} m above the pad");

                // Moving: refused, nothing changes.
                for (int i = 0; i < 5; i++) { Hold(20f); yield return new WaitForFixedUpdate(); }
                Assert.IsFalse(sw.Select(0), "no switch at 20 km/h");
                Assert.IsNotNull(refused, "refusal shown");
                Assert.AreEqual("Motorcycle", sw.VehicleName);

                body.linearVelocity = Vector3.zero;
                yield return Simulate(1.5f);
                sw.Next();
                Assert.AreEqual("Car", sw.VehicleName, "back to the car");
                Assert.IsTrue(controller.enabled, "car controller back on");
                yield return Simulate(1.5f);
                Assert.AreEqual(4, ActiveWheels().Length);
                Assert.Less(car.SpeedKmh, 1f, "car rests after the switch");
                Assert.AreEqual(0, runner.Faults.Count, "switching is not a fault");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Truck_accelerates_turns_at_speed_and_brakes_without_flipping()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(1, new Vector3(3000f, 0.9f, 2500f));
                VehicleSwitcher sw = Switcher();
                var truck = (CarController)sw.Drive;
                VehicleStability roll = sw.Current.stability;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
                float t50 = -1f;
                for (float t = 0f; t < 30f && car.SpeedKmh < 60f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (t50 < 0f && car.SpeedKmh >= 50f) t50 = t;
                }
                Assert.Greater(t50, 0f, "truck reaches 50 km/h");

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.D));
                float minUp = 1f, maxRoll = 0f, yaw0 = car.transform.eulerAngles.y;
                for (float t = 0f; t < 5f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    minUp = Mathf.Min(minUp, car.transform.up.y);
                    maxRoll = Mathf.Max(maxRoll, roll.RollDegrees);
                }
                float turned = Mathf.Abs(Mathf.DeltaAngle(yaw0, car.transform.eulerAngles.y));

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                float from = car.SpeedKmh, stopT = 0f;
                for (; stopT < 15f && car.SpeedKmh > 1f; stopT += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                Debug.Log($"[Test] truck: 0-50 in {t50:0.0} s, full lock at speed: turned {turned:0} deg, max roll {maxRoll:0.0} deg, " +
                          $"min up.y {minUp:0.00}; brake from {from:0} km/h in {stopT:0.0} s, ABS pulses {truck.AbsPulses}");
                Assert.Greater(minUp, 0.9f, "truck stays on its wheels");
                Assert.Greater(turned, 20f, "truck turns");
                Assert.Less(stopT, 15f, "truck stops");
                Assert.Greater(t50, 8f, "a truck is slower than the car");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Motorcycle_stays_upright_leans_into_turns_and_brakes()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(2, new Vector3(3000f, 0.9f, 2500f));
                VehicleSwitcher sw = Switcher();
                var bike = (BikeController)sw.Drive;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
                float t50 = -1f;
                for (float t = 0f; t < 20f && car.SpeedKmh < 40f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (t50 < 0f && car.SpeedKmh >= 40f) t50 = t;
                }
                Assert.Greater(car.SpeedKmh, 39f, "motorcycle reaches 40 km/h");

                // Hold about 40 km/h and steer right, then left.
                float maxLeanRight = 0f, maxLeanLeft = 0f, minUp = 1f, maxBodyRoll = 0f, yaw0 = car.transform.eulerAngles.y;
                foreach (Key turnKey in new[] { Key.D, Key.A })
                {
                    for (float t = 0f; t < 3f; t += Time.fixedDeltaTime)
                    {
                        InputSystem.QueueStateEvent(kb, car.SpeedKmh < 40f ? new KeyboardState(Key.W, turnKey) : new KeyboardState(turnKey));
                        yield return new WaitForFixedUpdate();
                        maxLeanRight = Mathf.Max(maxLeanRight, bike.LeanDegrees);
                        maxLeanLeft = Mathf.Max(maxLeanLeft, -bike.LeanDegrees);
                        minUp = Mathf.Min(minUp, car.transform.up.y);
                        maxBodyRoll = Mathf.Max(maxBodyRoll, Mathf.Abs(bike.BodyRollDegrees));
                    }
                }
                float speedInTurns = car.SpeedKmh;

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                float from = car.SpeedKmh, stopT = 0f;
                for (; stopT < 10f && car.SpeedKmh > 1f; stopT += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Simulate(1.5f);
                Debug.Log($"[Test] motorcycle: 0-40 in {t50:0.0} s; lean right {maxLeanRight:0} deg, left {maxLeanLeft:0} deg at ~{speedInTurns:0} km/h, " +
                          $"body roll max {maxBodyRoll:0.0} deg, min up.y {minUp:0.00}; brake from {from:0} km/h in {stopT:0.0} s, ABS pulses {bike.AbsPulses}; " +
                          $"rest up.y {car.transform.up.y:0.000}");
                Assert.Greater(minUp, 0.95f, "the physics body never falls over");
                Assert.Greater(maxLeanRight, 8f, "leans right in a right turn");
                Assert.Greater(maxLeanLeft, 8f, "leans left in a left turn");
                Assert.Less(stopT, 10f, "motorcycle stops");
                Assert.Greater(car.transform.up.y, 0.99f, "stands upright when stopped");
                Assert.Less(Mathf.Abs(bike.LeanDegrees), 2f, "no lean when stopped");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Civilian_walk_animation_follows_the_navmesh_agent_speed()
        {
            var spawner = Object.FindFirstObjectByType<CivilianSpawner>();
            Assert.IsNotNull(spawner, "CivilianSpawner");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(8f, 0f, -100f), out UnityEngine.AI.NavMeshHit hit, 30f,
                                                                UnityEngine.AI.NavMesh.AllAreas), "pavement near the start");
            GameObject go = Object.Instantiate(spawner.Prefabs[0], hit.position, Quaternion.identity);
            go.GetComponent<Civilian>().Init(car, 11);
            var anim = go.GetComponent<CivilianAnimator>();
            var animator = go.GetComponent<Animator>();
            Assert.IsNotNull(anim, "CivilianAnimator");
            Assert.IsNotNull(animator.runtimeAnimatorController, "Animator controller");
            Assert.IsFalse(animator.applyRootMotion, "the agent moves the body, not the clip");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;     // headless: nothing is on screen
            Transform leg = go.GetComponentsInChildren<Transform>().First(t => t.name == "Leg_L");
            Transform shin = go.GetComponentsInChildren<Transform>().First(t => t.name == "Shin_L");
            var agent = go.GetComponent<UnityEngine.AI.NavMeshAgent>();

            float maxSpeed = 0f, minLeg = 999f, maxLeg = -999f, maxMismatch = 0f, minKnee = 999f, maxKnee = -999f;
            for (float t = 0f; t < 12f; t += Time.deltaTime)
            {
                yield return null;
                float v = agent.velocity.magnitude;
                maxSpeed = Mathf.Max(maxSpeed, anim.Speed);
                if (anim.Speed > 1f)
                {
                    float x = Mathf.DeltaAngle(0f, leg.localEulerAngles.x);
                    minLeg = Mathf.Min(minLeg, x);
                    maxLeg = Mathf.Max(maxLeg, x);
                    float k = Mathf.DeltaAngle(0f, shin.localEulerAngles.x);
                    minKnee = Mathf.Min(minKnee, k);
                    maxKnee = Mathf.Max(maxKnee, k);
                    maxMismatch = Mathf.Max(maxMismatch, Mathf.Abs(animator.GetFloat("AnimRate") - anim.Speed / anim.WalkClipSpeed));
                }
            }
            Debug.Log($"[Test] civilian: max speed {maxSpeed:0.00} m/s, leg swing {minLeg:0} .. {maxLeg:0} deg, " +
                      $"knee {minKnee:0} .. {maxKnee:0} deg while walking, rate mismatch {maxMismatch:0.000}");
            Assert.Greater(maxSpeed, 0.8f, "the civilian walks");
            Assert.Greater(maxLeg - minLeg, 30f, "legs swing while walking");
            Assert.Greater(maxKnee - minKnee, 30f, "knees bend while walking");
            Assert.Less(maxMismatch, 0.01f, "clip rate = speed / walk clip speed (no foot sliding)");
            Object.Destroy(go);
        }

        [UnityTest]
        public IEnumerator Vehicle_screenshots()
        {
            VehicleSwitcher sw = Switcher();
            yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
            sw.Select(1);
            yield return Simulate(2f);
            SaveCameraShot(new Vector3(9f, 3.2f, -101f), new Vector3(2f, 1.2f, -110f), "25_truck.png");
            SaveHudScreenshot("26_truck_driving_view.png");
            body.linearVelocity = Vector3.zero;
            yield return Simulate(0.5f);
            sw.Select(2);
            yield return Simulate(2f);
            SaveCameraShot(new Vector3(5.5f, 1.6f, -106.5f), new Vector3(2f, 0.6f, -110f), "27_motorcycle.png");
            SaveHudScreenshot("28_motorcycle_driving_view.png");
            sw.Select(0);
            yield return Simulate(0.5f);
        }

        // ---------------------------------------------------------------- Parking lot

        [UnityTest]
        public IEnumerator Parking_lot_has_parked_vehicles_a_clear_test_bay_and_walkways()
        {
            Transform[] parked = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                                       .Where(t => t.name.StartsWith("Parked ") && t.name != "Parked vehicles").ToArray();
            Assert.GreaterOrEqual(parked.Count(t => t.name == "Parked car"), 10, "parked cars");
            Assert.AreEqual(1, parked.Count(t => t.name == "Parked truck"), "parked truck");
            Assert.AreEqual(1, parked.Count(t => t.name == "Parked motorcycle"), "parked motorcycle");
            Assert.IsTrue(parked.All(t => t.GetComponent<Collider>() != null), "every parked vehicle can be hit");

            // The test bay and the bays either side stay empty (only the cones), as before.
            Collider[] inBays = Physics.OverlapBox(new Vector3(-80f, 1f, -39.25f), new Vector3(4.4f, 0.8f, 2.6f))
                                       .Where(c => !c.isTrigger && c.GetComponent<Cone>() == null).ToArray();
            Assert.AreEqual(0, inBays.Length, "solid things near the test bay: " + string.Join(", ", inBays.Select(c => c.name)));
            foreach (Cone cone in Object.FindObjectsByType<Cone>(FindObjectsSortMode.None))
                Assert.Greater(cone.transform.up.y, 0.95f, "test cones stand upright: " + cone.transform.position);

            // Civilians can walk from the boulevard pavement round to the back of the lot.
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-90f, 0f, -5.2f), out UnityEngine.AI.NavMeshHit from, 1.5f, UnityEngine.AI.NavMesh.AllAreas), "boulevard pavement");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-80f, 0f, -44.35f), out UnityEngine.AI.NavMeshHit to, 1.5f, UnityEngine.AI.NavMesh.AllAreas), "pavement behind the lot");
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.CalculatePath(from.position, to.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "walkable path round the lot");
            yield break;
        }

        [UnityTest]
        public IEnumerator Parking_lot_screenshots()
        {
            yield return Place(new Vector3(-88f, 0.7f, -26f), 90f);    // in the aisle, facing east
            yield return Simulate(1.5f);
            SaveCameraShot(new Vector3(-56f, 17f, -2f), new Vector3(-81f, 0f, -27f), "29_parking_lot.png");
            SaveCameraShot(new Vector3(-67f, 1.7f, -21f), new Vector3(-84f, 0.9f, -37f), "30_parking_lot_ground.png");
            SaveCameraShot(new Vector3(-92f, 1.8f, -30f), new Vector3(-80f, 0.8f, -12f), "31_parking_lot_front_row.png");
            var cycle = Object.FindFirstObjectByType<DayNightCycle>();
            cycle.Skip(11f);                                            // 22:00
            yield return null;
            yield return null;
            SaveCameraShot(new Vector3(-56f, 17f, -2f), new Vector3(-81f, 0f, -27f), "32_parking_lot_night.png");
        }

        // ---------------------------------------------------------------- Round 2, step 1: camera views

        CameraFollow Cam()
        {
            var c = Camera.main.GetComponent<CameraFollow>();
            Assert.IsNotNull(c, "CameraFollow on the main camera");
            return c;
        }

        static bool CockpitShown(VehicleSwitcher.Kit k) => k.cockpit.Length > 0 && k.cockpit.All(g => g.activeInHierarchy);
        static bool CockpitHidden(VehicleSwitcher.Kit k) => k.cockpit.All(g => !g.activeInHierarchy);

        static VehicleSwitcher.Kit SwitcherKit(VehicleSwitcher sw, int i)
        {
            var kits = (VehicleSwitcher.Kit[])typeof(VehicleSwitcher)
                .GetField("kits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(sw);
            return kits[i];
        }

        [UnityTest]
        public IEnumerator Tab_cycles_chase_driver_and_front_views_for_every_vehicle()
        {
            VehicleSwitcher sw = Switcher();
            CameraFollow cam = Cam();
            Assert.AreEqual(CameraFollow.View.Chase, cam.Current, "starts in the chase view");
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(0, new Vector3(3000f, 0.7f, 2500f));
                Assert.IsTrue(CockpitHidden(sw.Current), "no interior drawn in the chase view");
                float chaseNear = cam.Camera.nearClipPlane;

                var seen = new List<CameraFollow.View>();
                for (int i = 0; i < 3; i++)
                {
                    InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Tab));
                    yield return null;
                    InputSystem.QueueStateEvent(kb, new KeyboardState());
                    yield return null;
                    seen.Add(cam.Current);
                }
                CollectionAssert.AreEqual(new[] { CameraFollow.View.Driver, CameraFollow.View.Front, CameraFollow.View.Chase }, seen, "Tab order");

                string[] names = { "Car", "Truck", "Motorcycle" };
                for (int kit = 0; kit < 3; kit++)
                {
                    // Switching vehicle while in the driver's seat puts you in the new driver's seat.
                    cam.Select(CameraFollow.View.Driver);
                    if (kit > 0) { Assert.IsTrue(sw.Select(kit), "switch to " + names[kit]); yield return Simulate(1.5f); }
                    yield return null;
                    VehicleSwitcher.Kit k = sw.Current;
                    Assert.AreEqual(CameraFollow.View.Driver, cam.Current, names[kit] + ": still in the driver view");
                    Assert.IsNotNull(k.driverEye, names[kit] + " driver eye");
                    Assert.Less(Vector3.Distance(cam.transform.position, k.driverEye.position), 0.02f, names[kit] + ": camera at the eye");
                    Vector3 local = car.transform.InverseTransformPoint(cam.transform.position);
                    Assert.Less(Mathf.Abs(local.x), 1.2f, names[kit] + ": eye inside the vehicle's width");
                    Assert.Greater(local.y, 0.2f, names[kit] + ": eye above the seat");
                    Assert.Less(cam.Camera.nearClipPlane, 0.1f, "near plane short enough for the steering wheel");
                    if (kit < 2) Assert.IsTrue(CockpitShown(k), names[kit] + ": interior shown in the driver view");
                    for (int other = 0; other < 3; other++)
                        if (other != kit) Assert.IsTrue(CockpitHidden(SwitcherKit(sw, other)), "other vehicles' interiors hidden");
                    Assert.Greater(Vector3.Dot(cam.transform.forward, car.transform.forward), 0.95f, names[kit] + ": looking ahead");

                    cam.Select(CameraFollow.View.Front);
                    yield return null;
                    Assert.Less(Vector3.Distance(cam.transform.position, k.frontEye.position), 0.02f, names[kit] + ": front camera");
                    Assert.Greater(car.transform.InverseTransformPoint(cam.transform.position).z, 0.3f, names[kit] + ": front camera is at the front");
                    Assert.IsTrue(CockpitHidden(k), names[kit] + ": interior hidden in the front view");

                    cam.Select(CameraFollow.View.Chase);
                    yield return null;
                    Assert.AreEqual(chaseNear, cam.Camera.nearClipPlane, 1e-4f, "chase near plane restored");
                    Assert.IsTrue(CockpitHidden(k), names[kit] + ": interior hidden in the chase view");
                    body.linearVelocity = Vector3.zero;
                    yield return Simulate(0.5f);
                }
                sw.Select(0);
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Steering_wheel_turns_with_the_wheels_and_the_needle_shows_the_speed()
        {
            VehicleSwitcher sw = Switcher();
            CameraFollow cam = Cam();
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(0, new Vector3(3000f, 0.7f, 2500f));
                cam.Select(CameraFollow.View.Driver);
                yield return null;
                var inst = sw.Current.cockpit[0].GetComponent<CockpitInstruments>();
                Assert.IsNotNull(inst, "CockpitInstruments on the car's cockpit");
                Transform wheel = sw.Current.cockpit.First(g => g.name == "SteeringWheel").transform;
                Transform needle = sw.Current.cockpit.First(g => g.name == "SpeedNeedle").transform;
                yield return null;
                Quaternion wheelRest = wheel.localRotation, needleAtZero = needle.localRotation;
                // The top of the rim, in car space (the wheel leans back 22 degrees).
                Vector3 topLocal = new Vector3(0f, Mathf.Cos(22f * Mathf.Deg2Rad), Mathf.Sin(22f * Mathf.Deg2Rad));

                // Steer right for 3 physics steps: the wheels turn ~7 degrees, the steering wheel ~100.
                controller.enabled = true;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.D));
                for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
                controller.enabled = false;        // freeze the angle, then let LateUpdate draw it
                yield return null;
                yield return null;
                float shown = inst.WheelAngle;
                Assert.Greater(controller.SteerAngle, 2f, "front wheels turned right");
                Assert.AreEqual(controller.SteerAngle * 14f, shown, 0.01f, "steering ratio 14:1");
                Assert.AreEqual(Mathf.Abs(Mathf.DeltaAngle(0f, shown)), Quaternion.Angle(wheelRest, wheel.localRotation), 1f, "rim turned by that angle");
                Vector3 topNow = wheel.localRotation * Quaternion.Inverse(wheelRest) * topLocal;
                Assert.Greater(topNow.x, 0.3f, "turning right moves the top of the rim to the right (clockwise)");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return null;

                // 50 km/h for 2 s: 260 degrees of sweep for 160 km/h -> 81 degrees clockwise.
                controller.enabled = false;
                yield return Drive(50f, 2f);
                float swept = Quaternion.Angle(needleAtZero, needle.localRotation);
                Debug.Log($"[Test] cockpit: wheel {shown:0} deg for {controller.SteerAngle:0.0} deg of lock, needle {swept:0} deg at {car.SpeedKmh:0} km/h");
                Assert.AreEqual(260f * car.SpeedKmh / 160f, swept, 4f, "needle angle matches the speed");
                Vector3 tip = needle.localRotation * Quaternion.Inverse(needleAtZero) * new Vector3(-Mathf.Sin(130f * Mathf.Deg2Rad), Mathf.Cos(130f * Mathf.Deg2Rad), 0f);
                Assert.Greater(tip.y, 0.3f, "at 50 km/h the needle has swept clockwise up from bottom-left");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Camera_view_screenshots()
        {
            VehicleSwitcher sw = Switcher();
            CameraFollow cam = Cam();
            string[] names = { "car", "truck", "motorcycle" };
            int shot = 33;
            for (int kit = 0; kit < 3; kit++)
            {
                yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
                if (kit > 0) sw.Select(kit);
                yield return Simulate(2f);
                cam.Select(CameraFollow.View.Driver);
                yield return null;
                SaveHudScreenshot($"{shot++}_{names[kit]}_driver_view.png");
                cam.Select(CameraFollow.View.Front);
                yield return null;
                SaveHudScreenshot($"{shot++}_{names[kit]}_front_view.png");
                cam.Select(CameraFollow.View.Chase);
                body.linearVelocity = Vector3.zero;
                yield return Simulate(0.5f);
            }
            sw.Select(0);
        }

        // ---------------------------------------------------------------- Round 2 step 2: pedestrians

        static Transform Part(Component root, string name) =>
            root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        [UnityTest]
        public IEnumerator Zebra_pedestrian_is_a_walking_person_whose_feet_stay_planted()
        {
            var ped = Object.FindFirstObjectByType<Pedestrian>();
            Assert.IsNotNull(ped, "Pedestrian");
            Assert.IsFalse(ped.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh != null && f.sharedMesh.name.StartsWith("Capsule")),
                           "no capsule: a real person");
            Assert.IsNotNull(ped.GetComponent<Collider>(), "the collider the car hits");
            Assert.GreaterOrEqual(ped.GetComponentsInChildren<MeshRenderer>().Length, 11, "body, thighs, shins, feet, arms, forearms");
            var animator = ped.GetComponent<Animator>();
            Assert.IsNotNull(animator, "Animator");
            Assert.IsNotNull(ped.GetComponent<CivilianAnimator>(), "CivilianAnimator");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;     // headless: nothing is on screen

            Transform thigh = Part(ped, "Leg_L"), shin = Part(ped, "Shin_L"), foot = Part(ped, "Foot_L"), forearm = Part(ped, "Forearm_L");
            Assert.AreEqual(thigh, shin.parent, "knee joint under the hip joint");
            Assert.AreEqual(shin, foot.parent, "ankle joint under the knee joint");
            Assert.AreEqual(-0.425f, shin.localPosition.y, 0.01f, "knee 0.425 m below the hip");

            float guard = 0f;
            while (!ped.IsWalking && guard < 20f) { guard += Time.deltaTime; yield return null; }
            Assert.IsTrue(ped.IsWalking, "starts crossing");
            for (float t = 0f; t < 0.6f; t += Time.deltaTime) yield return null;

            float minKnee = 999f, maxKnee = -999f, minElbow = 999f, maxElbow = -999f, minSole = 999f, planted = 0f, total = 0f;
            Vector3 SolePoint() => foot.TransformPoint(new Vector3(0f, -0.085f, 0.03f));
            Vector3 prev = SolePoint();
            Vector3 start = ped.transform.position;
            for (float t = 0f; t < 3f; t += Time.deltaTime)
            {
                yield return null;
                float k = Mathf.DeltaAngle(0f, shin.localEulerAngles.x);
                minKnee = Mathf.Min(minKnee, k);
                maxKnee = Mathf.Max(maxKnee, k);
                float e = Mathf.DeltaAngle(0f, forearm.localEulerAngles.x);
                minElbow = Mathf.Min(minElbow, e);
                maxElbow = Mathf.Max(maxElbow, e);
                Vector3 sole = SolePoint();
                minSole = Mathf.Min(minSole, sole.y);
                Vector3 d = sole - prev;
                d.y = 0f;
                if (Time.deltaTime > 0f)
                {
                    total += Time.deltaTime;
                    if (d.magnitude / Time.deltaTime < 0.3f && sole.y < 0.04f) planted += Time.deltaTime;
                }
                prev = sole;
            }
            float moved = Vector3.Distance(start, ped.transform.position);
            Debug.Log($"[Test] zebra pedestrian: moved {moved:0.0} m in 3 s, knee {minKnee:0} .. {maxKnee:0} deg, elbow {minElbow:0} .. {maxElbow:0} deg, " +
                      $"left foot planted {100f * planted / total:0} % of the time, lowest sole {minSole:0.000} m");
            Assert.Greater(moved, 3.5f, "walks across");
            Assert.Greater(maxKnee - minKnee, 35f, "the knee bends in the swing");
            Assert.Greater(minKnee, -2f, "the knee never bends backwards");
            Assert.Less(minElbow, -12f, "the elbow bends");
            Assert.Greater(planted / total, 0.3f, "the stance foot stays planted (no sliding)");
            Assert.Greater(minSole, -0.04f, "the feet do not sink into the road");
        }

        [UnityTest]
        public IEnumerator Pedestrian_screenshots()
        {
            yield return Place(new Vector3(2f, 0.7f, -72f), 0f);
            var ped = Object.FindFirstObjectByType<Pedestrian>();
            ped.GetComponent<Animator>().cullingMode = AnimatorCullingMode.AlwaysAnimate;
            float guard = 0f;
            while ((!ped.IsWalking || ped.transform.position.x < -1.5f) && guard < 30f) { guard += Time.deltaTime; yield return null; }
            SaveHudScreenshot("39_zebra_pedestrian_from_the_car.png");
            Vector3 p = ped.transform.position;
            SaveCameraShot(p + new Vector3(0.6f, 1.0f, 4.2f), p + new Vector3(0f, 0.85f, 0f), "40_zebra_pedestrian_walking.png");

            // all eight looks in a row on the avenue, each caught at a different moment of the stride
            var spawner = Object.FindFirstObjectByType<CivilianSpawner>();
            var holder = new GameObject("Line-up holder");
            holder.SetActive(false);
            var people = new List<GameObject>();
            for (int i = 0; i < spawner.Prefabs.Length; i++)
            {
                GameObject go = Object.Instantiate(spawner.Prefabs[i], holder.transform);
                Object.DestroyImmediate(go.GetComponent<Civilian>());
                Object.DestroyImmediate(go.GetComponent<CivilianAnimator>());
                Object.DestroyImmediate(go.GetComponent<UnityEngine.AI.NavMeshAgent>());
                go.transform.SetParent(null, false);
                go.transform.SetPositionAndRotation(new Vector3(-4.2f + 1.2f * i, 0f, -84f), Quaternion.Euler(0f, 200f - 6f * i, 0f));
                people.Add(go);
            }
            yield return null;
            for (int i = 0; i < people.Count; i++)
            {
                var a = people[i].GetComponent<Animator>();
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.SetFloat("Speed", i % 4 == 3 ? 0f : 1.4f);
                a.SetFloat("AnimRate", 1f);
                a.Play("Locomotion", 0, i * 0.37f % 1f);
                a.Update(0f);
                a.speed = 0f;                                  // freeze the pose for the picture
            }
            yield return null;
            SaveCameraShot(new Vector3(0.8f, 1.5f, -91.5f), new Vector3(0f, 0.9f, -84f), "41_civilians_line_up.png");
            foreach (GameObject go in people) Object.Destroy(go);
            Object.Destroy(holder);
        }

        // ---------------------------------------------------------------- Round 2 step 3: text, HUD layout, signs

        /// <summary>A rule the test can make raise any fault (to fill the report).</summary>
        // ---------------------------------------------------------------- Round 2 step 4: truck engine and brake sounds

        T ActiveFor<T>(VehicleDrive drive, System.Func<T, VehicleDrive> owner) where T : Object =>
            Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single(c => owner(c) == drive);

        IEnumerator Accelerate(Keyboard kb, float kmh, float maxSeconds = 20f)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
            for (float t = 0f; t < maxSeconds && car.SpeedKmh < kmh; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
            Assert.GreaterOrEqual(car.SpeedKmh, kmh - 1f, $"reached {kmh} km/h");
        }

        IEnumerator BrakeToStop(Keyboard kb, System.Action perStep = null)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
            for (float t = 0f; t < 15f && car.SpeedKmh > 0.6f; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                perStep?.Invoke();
            }
            InputSystem.QueueStateEvent(kb, new KeyboardState());       // let go before it reverses
            for (int i = 0; i < 10; i++)
            {
                yield return new WaitForFixedUpdate();
                perStep?.Invoke();
            }
        }

        [UnityTest]
        public IEnumerator Truck_engine_crossfades_two_recordings_and_whistles_under_load()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(1, new Vector3(3000f, 0.9f, 2500f));
                VehicleDrive truck = Switcher().Drive;
                CarAudio engine = ActiveFor<CarAudio>(truck, a => a.Drive);
                AudioSource[] loops = engine.GetComponents<AudioSource>()
                    .Where(a => a.clip != null && a.clip.name.StartsWith("truck_") && a.clip.name != "truck_turbo").ToArray();
                Assert.AreEqual(4, loops.Length, "two pairs: 800 and 1600 rpm");
                Assert.IsTrue(loops.All(a => a.isPlaying), "all four loops run (volume does the mixing)");
                Assert.Less(engine.HighMix, 0.1f, "idling: the 800 rpm pair");
                Assert.Less(engine.Boost, 0.05f, "no boost at idle");

                float maxMix = 0f, maxBoost = 0f, minPitch = 9f, maxPitch = 0f, maxRpm = 0f;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
                for (float t = 0f; t < 14f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    maxMix = Mathf.Max(maxMix, engine.HighMix);
                    maxBoost = Mathf.Max(maxBoost, engine.Boost);
                    maxRpm = Mathf.Max(maxRpm, engine.Rpm);
                    AudioSource loudest = loops.OrderByDescending(a => a.volume).First();
                    if (loudest.volume > 0.01f)
                    {
                        minPitch = Mathf.Min(minPitch, loudest.pitch);
                        maxPitch = Mathf.Max(maxPitch, loudest.pitch);
                    }
                }
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                Debug.Log($"[Test] truck engine: max rpm {maxRpm:0}, high-pair share up to {maxMix:0.00}, boost up to {maxBoost:0.00}, " +
                          $"loudest loop pitched {minPitch:0.00}..{maxPitch:0.00}");
                Assert.Greater(maxMix, 0.6f, "near the shift point the 1600 rpm pair takes over");
                Assert.Greater(maxBoost, 0.3f, "the turbo spools up when pulling");
                Assert.That(minPitch, Is.GreaterThan(0.68f), "never pitched far down");
                Assert.That(maxPitch, Is.LessThan(1.45f), "never pitched far up (the old truck went to 2.1x)");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Truck_air_brakes_hiss_on_release_and_blast_when_parked()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(1, new Vector3(3000f, 0.9f, 2500f));
                VehicleDrive truck = Switcher().Drive;
                BrakeAudio brakes = ActiveFor<BrakeAudio>(truck, b => b.Drive);
                Assert.AreEqual("abs_air", brakes.GetComponents<AudioSource>().First(a => a.clip != null && a.clip.name.StartsWith("abs")).clip.name);

                yield return Accelerate(kb, 35f);
                int before = brakes.OneShotsPlayed;
                yield return BrakeToStop(kb);
                yield return Simulate(0.2f);
                Assert.Greater(brakes.OneShotsPlayed, before, "brake valve exhausts when the brake comes off");
                Assert.AreEqual("air_release", brakes.LastOneShot.name);

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Space));
                yield return Simulate(0.2f);
                Assert.AreEqual("air_park", brakes.LastOneShot.name, "parking brake set: the big blast");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Simulate(0.2f);
                Assert.AreEqual("air_unpark", brakes.LastOneShot.name, "parking brake off: spring brakes charge");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Car_brakes_squeal_at_the_end_of_a_stop_and_buzz_with_abs()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(0, new Vector3(3000f, 0.9f, 2500f));
                controller.enabled = true;
                BrakeAudio brakes = ActiveFor<BrakeAudio>(controller, b => b.Drive);
                Assert.AreEqual("handbrake_ratchet", Get<AudioClip>(brakes, "parkSet").name);

                // a few ordinary stops from 30 km/h: some squeal, and only at the very end
                int squealing = 0;
                float squealAboveTen = 0f, peakAll = 0f;
                for (int stop = 0; stop < 5 && squealing < 1; stop++)
                {
                    yield return Accelerate(kb, 30f);
                    float peak = 0f;
                    yield return BrakeToStop(kb, () =>
                    {
                        peak = Mathf.Max(peak, brakes.Squeal);
                        if (car.SpeedKmh > 10f) squealAboveTen = Mathf.Max(squealAboveTen, brakes.Squeal);
                    });
                    peakAll = Mathf.Max(peakAll, peak);
                    if (peak > 0.25f) squealing++;
                }
                Debug.Log($"[Test] car squeal: peak {peakAll:0.00}, above 10 km/h {squealAboveTen:0.000}");
                Assert.GreaterOrEqual(squealing, 1, "brakes squeal on some stops");
                Assert.Less(squealAboveTen, 0.02f, "never at speed");

                // handbrake pulled while stopped: ratchet
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Space));
                yield return Simulate(0.2f);
                Assert.AreEqual("handbrake_ratchet", brakes.LastOneShot.name);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Simulate(0.2f);

                // emergency stop from 70: the ABS modulator buzzes
                yield return Accelerate(kb, 70f, 30f);
                float absPeak = 0f;
                yield return BrakeToStop(kb, () => absPeak = Mathf.Max(absPeak, brakes.Abs));
                Debug.Log($"[Test] car ABS sound peak {absPeak:0.00}, pulses {controller.AbsPulses}");
                Assert.Greater(absPeak, 0.5f, "ABS is heard while it works");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        static T Get<T>(Object target, string field) where T : Object =>
            (T)target.GetType().GetField(field, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(target);

        // ---------------------------------------------------------------- Round 2 step 5: the motorcycle rides like a bike

        [UnityTest]
        public IEnumerator Motorcycle_leans_first_turns_from_the_lean_and_dives_under_braking()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(2, new Vector3(3000f, 0.9f, 2500f));
                var bike = (BikeController)Switcher().Drive;
                Camera cam = Camera.main;
                yield return Accelerate(kb, 45f);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Simulate(0.3f);

                // right turn: bars push left first, the bike rolls, then the heading changes
                float minBar = 0f, tLean15 = -1f, tYaw = -1f, maxCamRoll = 0f;
                var radii = new List<float>();
                for (float t = 0f; t < 3f; t += Time.fixedDeltaTime)
                {
                    InputSystem.QueueStateEvent(kb, car.SpeedKmh < 40f ? new KeyboardState(Key.W, Key.D) : new KeyboardState(Key.D));
                    yield return new WaitForFixedUpdate();
                    if (t < 0.3f) minBar = Mathf.Min(minBar, bike.BarAngle);
                    if (tLean15 < 0f && bike.LeanDegrees > 15f) tLean15 = t;
                    float yawRate = body.angularVelocity.y;                      // rad/s
                    if (tYaw < 0f && yawRate * Mathf.Rad2Deg > 10f) tYaw = t;
                    if (t > 2f && yawRate > 0.05f)
                    {
                        float v = car.SpeedKmh / 3.6f;
                        radii.Add(v / yawRate);
                        float balanced = v * v / (9.81f * Mathf.Tan(bike.LeanDegrees * Mathf.Deg2Rad));
                        radii.Add(balanced);
                    }
                    maxCamRoll = Mathf.Max(maxCamRoll, Mathf.Abs(Mathf.DeltaAngle(0f, cam.transform.eulerAngles.z)));
                }
                SaveHudScreenshot("48_motorcycle_leaning_chase.png");
                float driven = 0f, balancedR = 0f;
                for (int i = 0; i < radii.Count; i += 2) { driven += radii[i]; balancedR += radii[i + 1]; }
                driven /= radii.Count / 2;
                balancedR /= radii.Count / 2;

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W));
                for (float t = 0f; t < 6f && car.SpeedKmh < 70f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                float speedBeforeBrake = car.SpeedKmh;
                float maxDive = 0f;
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                for (float t = 0f; t < 1.2f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    maxDive = Mathf.Max(maxDive, bike.PitchDegrees);
                }
                InputSystem.QueueStateEvent(kb, new KeyboardState());

                Debug.Log($"[Test] motorcycle: countersteer {minBar:0.0} deg, lean 15 deg at {tLean15:0.00} s, yaw 10 deg/s at {tYaw:0.00} s, " +
                          $"radius driven {driven:0.0} m vs balanced {balancedR:0.0} m, chase cam roll {maxCamRoll:0.0} deg, " +
                          $"dive {maxDive:0.0} deg braking from {speedBeforeBrake:0} km/h");
                Assert.Less(minBar, -1f, "countersteer: bars push left to start a right lean");
                Assert.Greater(tLean15, 0f, "leans over");
                Assert.Greater(tYaw, 0f, "turns");
                Assert.LessOrEqual(tLean15, tYaw + 0.1f, "the lean leads the turn");
                Assert.AreEqual(balancedR, driven, balancedR * 0.35f, "the path matches the lean (balanced turn)");
                Assert.Greater(maxCamRoll, 3f, "chase view leans part of the way with the bike");
                Assert.Greater(maxDive, 2f, "the fork dives under braking");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        sealed class ScriptedRule : IRule
        {
            public string Name => "Scripted";
            public event System.Action<Fault> FaultRaised;
            public void Check(in DrivingSnapshot car) { }
            public void Emit(Fault f) => FaultRaised?.Invoke(f);
        }

        static Canvas HudCanvas() => Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).First(c => c.isRootCanvas);

        /// <summary>Lays the HUD out as on a w x h screen (canvas drawn by a camera into a w x h texture).</summary>
        static IEnumerator LayOutAt(int w, int h, System.Action<Canvas> check)
        {
            Canvas canvas = HudCanvas();
            Camera cam = Camera.main;
            RenderMode mode = canvas.renderMode;
            Camera oldCam = canvas.worldCamera;
            var rt = new RenderTexture(w, h, 24);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            cam.targetTexture = rt;
            yield return null;                 // the canvas scaler and the cards (LateUpdate) follow the new size
            yield return null;
            Canvas.ForceUpdateCanvases();
            try { check(canvas); }
            finally
            {
                cam.targetTexture = null;
                canvas.renderMode = mode;
                canvas.worldCamera = oldCam;
                rt.Release();
            }
        }

        static Rect CanvasRect(RectTransform r, Canvas canvas)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);
            Vector3 a = canvas.transform.InverseTransformPoint(c[0]), b = canvas.transform.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        /// <summary>The visible HUD panels (active, background shown), by name, in canvas units.</summary>
        static List<(string name, Rect rect)> VisiblePanels(Canvas canvas, params string[] names)
        {
            var list = new List<(string, Rect)>();
            foreach (string n in names)
            {
                Transform t = canvas.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == n);
                if (t == null) continue;
                var img = t.GetComponent<UnityEngine.UI.Graphic>();
                if (img != null && !img.enabled) continue;
                list.Add((n, CanvasRect((RectTransform)t, canvas)));
            }
            return list;
        }

        static void AssertNoOverlap(List<(string name, Rect rect)> panels, Rect screen, string where)
        {
            for (int i = 0; i < panels.Count; i++)
            {
                Rect a = panels[i].rect;
                Assert.IsTrue(a.xMin >= screen.xMin - 1f && a.yMin >= screen.yMin - 1f && a.xMax <= screen.xMax + 1f && a.yMax <= screen.yMax + 1f,
                              $"{where}: '{panels[i].name}' {a} is off the screen {screen}");
                for (int j = i + 1; j < panels.Count; j++)
                {
                    Rect b = panels[j].rect;
                    bool overlap = a.xMin < b.xMax - 1f && b.xMin < a.xMax - 1f && a.yMin < b.yMax - 1f && b.yMin < a.yMax - 1f;
                    Assert.IsFalse(overlap, $"{where}: '{panels[i].name}' {a} overlaps '{panels[j].name}' {b}");
                }
            }
        }

        static readonly string[] HudPanels =
        {
            "Exam status card", "Controls", "Controls (folded) card", "Fault toast card", "Debug readouts card",
            "Indicators", "Vehicle name card", "Speed", "Minimap", "Satnav",
        };

        static TMPro.TextMeshProUGUI HudLabel(string name) =>
            HudCanvas().GetComponentsInChildren<TMPro.TextMeshProUGUI>(true).First(t => t.name == name);

        [UnityTest]
        public IEnumerator Hud_panels_never_overlap_on_wide_or_square_screens()
        {
            yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
            // the longest messages the HUD shows: a serious fault and a vehicle switch
            TMPro.TextMeshProUGUI toast = HudLabel("Fault toast");
            toast.color = new Color(1f, 0.3f, 0.3f);
            toast.text = "SERIOUS FAULT - Pedestrian\n<size=70%>Drove onto the zebra crossing while a pedestrian was on it</size>";
            // the card clears itself 2.5 s after the last switch: freeze it so slow frames cannot hide it mid-test
            Object.FindFirstObjectByType<VehicleNameDisplay>().enabled = false;
            HudLabel("Vehicle name").text = "Now driving: MOTORCYCLE   <size=70%>(V to change)</size>";
            Assert.IsTrue(HudLabel("Help").text.Contains("F10"), "the controls card tells how to fold it");

            var sizes = new[] { (1920, 1080), (1280, 720), (1024, 768), (2560, 1080), (1366, 768) };
            foreach (var (w, h) in sizes)
                yield return LayOutAt(w, h, canvas =>
                {
                    var panels = VisiblePanels(canvas, HudPanels);
                    Debug.Log($"[Test] HUD at {w}x{h} (canvas {((RectTransform)canvas.transform).rect.size}): " +
                              string.Join(", ", panels.Select(p => $"{p.name} {p.rect.width:0}x{p.rect.height:0}")));
                    Assert.GreaterOrEqual(panels.Count, 9, "all panels visible");
                    AssertNoOverlap(panels, ((RectTransform)canvas.transform).rect, $"{w}x{h}, controls open");
                });

            var help = Object.FindFirstObjectByType<HelpPanel>();
            Assert.IsNotNull(help, "HelpPanel");
            Assert.IsTrue(help.IsOpen, "the controls card is open at the start");
            help.Toggle();
            Assert.IsFalse(help.IsOpen, "F10 folds it");
            yield return LayOutAt(1024, 768, canvas =>
            {
                var panels = VisiblePanels(canvas, HudPanels);
                Assert.IsTrue(panels.Any(p => p.name == "Controls (folded) card"), "folded tab shown");
                Assert.IsFalse(panels.Any(p => p.name == "Controls"), "full card hidden");
                AssertNoOverlap(panels, ((RectTransform)canvas.transform).rect, "1024x768, controls folded");
            });
            // shots at 1920x1080, after the cards have fitted themselves to that size
            yield return LayOutAt(1920, 1080, _ => SaveHudScreenshot("43_hud_layout_controls_folded.png"));
            help.Toggle();
            yield return LayOutAt(1920, 1080, _ => SaveHudScreenshot("42_hud_layout.png"));

            // all HUD text is Barlow
            foreach (TMPro.TextMeshProUGUI t in HudCanvas().GetComponentsInChildren<TMPro.TextMeshProUGUI>(true))
                StringAssert.StartsWith("Barlow", t.font.name, $"'{t.name}' font");
        }

        [UnityTest]
        public IEnumerator Help_card_folds_away_once_the_car_drives_off()
        {
            var help = Object.FindFirstObjectByType<HelpPanel>();
            Assert.IsTrue(help.IsOpen);
            yield return Place(new Vector3(2f, 0.7f, -140f), 0f);
            yield return Drive(40f, 4f);
            Assert.IsFalse(help.IsOpen, "folded when driving off");
        }

        [UnityTest]
        public IEnumerator Result_screen_fits_a_long_fault_list_without_overlaps()
        {
            yield return Place(new Vector3(2f, 0.7f, -140f), 0f);
            var rule = new ScriptedRule();
            runner.Register(rule);
            string[] what =
            {
                "62 km/h in a 50 zone for 3.1 s", "Did not stop at the STOP line (rolled over at 7 km/h)",
                "Right turn without indicating", "Indicator left on 12 s after the turn",
                "Crossed the line on red", "Drove onto the zebra crossing while a pedestrian was on it",
            };
            for (int i = 0; i < 14; i++)
                rule.Emit(new Fault(i % 5 == 4 ? "Red light" : "Speed limit", i % 5 == 4 ? Severity.Serious : Severity.Minor,
                                    12f + i * 17.3f, new Vector3(-150f + i * 21f, 0f, -110f + i * 15f), what[i % what.Length]));
            runner.Finish();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.IsTrue(GameObject.Find("Report panel") != null, "report shown");
            var widgets = HudCanvas().GetComponentsInChildren<CanvasGroup>(true).First(g => g.name == "Widgets");
            Assert.AreEqual(0f, widgets.alpha, "the driving HUD is hidden under the report");

            TMPro.TextMeshProUGUI faults = HudLabel("Faults"), saved = HudLabel("Saved");
            Assert.IsTrue(faults.text.Contains("14"), "all 14 faults listed");
            StringAssert.Contains("Reports/report_", saved.text, "where the report was saved");
            foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (1024, 768) })
                yield return LayOutAt(w, h, canvas =>
                {
                    faults.ForceMeshUpdate();
                    Assert.IsFalse(faults.isTextOverflowing, $"{w}x{h}: the fault list fits (font {faults.fontSize:0.0})");
                    var parts = VisiblePanels(canvas, "Kicker", "Verdict", "Reason", "Time tile", "Minor tile", "Serious tile",
                                              "Faults title", "Faults", "Restart key", "Saved", "Fault map frame");
                    Debug.Log($"[Test] report at {w}x{h}: fault list font {faults.fontSize:0.0}, lines {faults.textInfo.lineCount}");
                    Assert.AreEqual(11, parts.Count, "all report parts present");
                    AssertNoOverlap(parts, ((RectTransform)canvas.transform).rect, $"report {w}x{h}");
                });
            SaveHudScreenshot("44_result_screen.png");
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator Road_signs_are_real_signs_not_words()
        {
            Assert.IsFalse(Object.FindObjectsByType<TMPro.TextMeshPro>(FindObjectsSortMode.None).Any(t => t.text == "ZEBRA" || t.text == "ROUNDABOUT"),
                           "no sign spells out ZEBRA or ROUNDABOUT");
            var crossingSigns = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Pedestrian crossing sign").ToList();
            Assert.AreEqual(ZebraCrossing.All.Count * 2, crossingSigns.Count, "a crossing sign each way at every zebra");
            foreach (Transform s in crossingSigns)
            {
                ZebraCrossing z = ZebraCrossing.All.OrderBy(c => Vector3.Distance(c.Center, s.position)).First();
                Assert.Less(Vector3.Distance(z.Center, s.position), 7f, "the sign stands at the crossing");
                StringAssert.Contains("crossing", s.Find("Face").GetComponent<MeshRenderer>().sharedMaterial.name);
            }
            Assert.IsTrue(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "STOP sign")
                                .All(t => t.Find("Face") != null), "STOP signs are octagons");
            yield return null;
            SaveCameraShot(new Vector3(3.6f, 2.1f, -68.5f), new Vector3(5.5f, 2.4f, -62.4f), "45_pedestrian_crossing_sign.png");
            SaveCameraShot(new Vector3(-12f, 2.0f, -103.8f), new Vector3(-6.5f, 2.4f, -105.5f), "46_stop_sign.png");
            SaveCameraShot(new Vector3(3.2f, 2.0f, 78.5f), new Vector3(5.5f, 2.4f, 84f), "47_roundabout_sign.png");
        }

        // ---------------------------------------------------------------- Round 2 step 6: graphics tiers

        /// <summary>Renders the main camera (with its post-processing) from a fixed pose; returns the mean ms per frame.</summary>
        static float MainCameraShot(Vector3 from, Vector3 lookAt, string file, int timedFrames)
        {
            Camera cam = Camera.main;
            Vector3 oldPos = cam.transform.position;
            Quaternion oldRot = cam.transform.rotation;
            var rt = new RenderTexture(1920, 1080, 24);
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                cam.transform.position = from;
                cam.transform.LookAt(lookAt);
                cam.targetTexture = rt;
                RenderTexture.active = rt;
                for (int i = 0; i < 5; i++)                          // warm up (shader variants compile)
                {
                    cam.Render();
                    tex.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                }
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < timedFrames; i++)
                {
                    cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);       // waits for the GPU
                }
                float ms = timedFrames > 0 ? (float)watch.Elapsed.TotalMilliseconds / timedFrames : 0f;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                string dir = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Screenshots"));
                if (System.IO.Directory.Exists(dir)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, file), tex.EncodeToPNG());
                return ms;
            }
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                cam.transform.SetPositionAndRotation(oldPos, oldRot);
                Object.Destroy(tex);
                rt.Release();
            }
        }

        [UnityTest]
        public IEnumerator Graphics_tiers_trade_looks_for_speed_and_auto_follows_the_frame_rate()
        {
            var gfx = Object.FindFirstObjectByType<GraphicsQuality>();
            Assert.IsNotNull(gfx, "GraphicsQuality");
            Assert.AreEqual(GraphicsTier.High, gfx.Tier, "batch mode (tests, screenshots) starts on High");
            Assert.IsFalse(gfx.Auto);
            Debug.Log($"[Test] graphics: this machine ({SystemInfo.graphicsDeviceName}) detects {gfx.Detected}: {gfx.DetectedReason}");

            Camera cam = Camera.main;
            var camData = cam.GetUniversalAdditionalCameraData();
            Light sun = GameObject.Find("Directional Light").GetComponent<Light>();
            string[] names = { "Low", "Medium", "High" };
            int startLevel = QualitySettings.GetQualityLevel();
            var ms = new float[3];
            var urp = new UniversalRenderPipelineAsset[3];
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    gfx.Set((GraphicsTier)i);
                    yield return null;
                    yield return null;
                    Assert.AreEqual(names[i], QualitySettings.names[QualitySettings.GetQualityLevel()], "quality level follows the tier");
                    urp[i] = UniversalRenderPipeline.asset;
                    Assert.AreSame(QualitySettings.renderPipeline, urp[i], "the tier's URP asset is the active one");
                    ms[i] = MainCameraShot(new Vector3(9f, 3.4f, -140f), new Vector3(-1f, 1f, -104f), $"{49 + i}_graphics_{names[i].ToLowerInvariant()}.png", 30);
                    Debug.Log($"[Test] graphics {names[i]}: scale {urp[i].renderScale:0.00}, HDR {urp[i].supportsHDR}, shadows {urp[i].shadowDistance:0} m x{urp[i].shadowCascadeCount}, " +
                              $"AA {camData.antialiasing}, post {camData.renderPostProcessing}, sun {sun.shadows}, far {cam.farClipPlane:0} m, {ms[i]:0.0} ms/frame at 1920x1080");
                }

                Assert.Less(urp[0].renderScale, 1f, "Low renders fewer pixels");
                Assert.IsFalse(urp[0].supportsHDR, "Low: no HDR buffer");
                Assert.AreEqual(1, urp[0].shadowCascadeCount);
                Assert.AreEqual(2, urp[1].shadowCascadeCount);
                Assert.AreEqual(4, urp[2].shadowCascadeCount);
                Assert.Less(urp[0].shadowDistance, urp[1].shadowDistance);
                Assert.Less(urp[1].shadowDistance, urp[2].shadowDistance);
                Assert.AreEqual(AntialiasingMode.SubpixelMorphologicalAntiAliasing, camData.antialiasing, "High: SMAA");
                Assert.IsTrue(camData.renderPostProcessing, "High: bloom and tonemapping");
                Assert.AreEqual(LightShadows.Soft, sun.shadows);
                gfx.Set(GraphicsTier.Medium);
                Assert.AreEqual(AntialiasingMode.FastApproximateAntialiasing, camData.antialiasing, "Medium: FXAA");
                gfx.Set(GraphicsTier.Low);
                Assert.IsFalse(camData.renderPostProcessing, "Low: no post-processing");
                Assert.AreEqual(AntialiasingMode.None, camData.antialiasing);
                Assert.AreEqual(LightShadows.Hard, sun.shadows, "Low: hard shadows, but still shadows");
                Assert.IsTrue(RenderSettings.fog, "fog on every tier (it hides the shorter view distance)");
                Assert.Less(cam.farClipPlane, 400f);

                // Auto: lots of headroom climbs a tier at a time; slowness steps down; a tier that was too slow is never tried again.
                gfx.SetAuto();
                Assert.IsTrue(gfx.Auto);
                Assert.AreEqual(gfx.Detected, gfx.Tier, "auto starts from the hardware's tier");
                var changes = new List<string>();
                System.Action<GraphicsTier> log = t => changes.Add($"{t} ({gfx.Reason})");
                gfx.Changed += log;
                gfx.SimulatedFrameSeconds = 1f / 200f;
                for (int f = 0; f < 12000 && gfx.Tier != GraphicsTier.High; f++) yield return null;
                Assert.AreEqual(GraphicsTier.High, gfx.Tier, "200 fps for long enough: up to High");
                gfx.SimulatedFrameSeconds = 1f / 25f;
                for (int f = 0; f < 2000 && gfx.Tier != GraphicsTier.Low; f++) yield return null;
                Assert.AreEqual(GraphicsTier.Low, gfx.Tier, "25 fps: down to Low, a tier at a time");
                gfx.SimulatedFrameSeconds = 1f / 200f;
                for (int f = 0; f < 6000; f++) yield return null;      // 30 s of fast frames
                Assert.AreEqual(GraphicsTier.Low, gfx.Tier, "Medium was too slow: auto does not go back up to it");
                gfx.Changed -= log;
                Debug.Log("[Test] graphics auto: " + string.Join(" -> ", changes));

                // F9 cycles AUTO, LOW, MEDIUM, HIGH, AUTO.
                gfx.Cycle();
                Assert.IsFalse(gfx.Auto);
                Assert.AreEqual(GraphicsTier.Low, gfx.Tier);
                gfx.Cycle();
                Assert.AreEqual(GraphicsTier.Medium, gfx.Tier);
                gfx.Cycle();
                Assert.AreEqual(GraphicsTier.High, gfx.Tier);
                gfx.Cycle();
                Assert.IsTrue(gfx.Auto);
                Assert.AreEqual(gfx.Detected, gfx.Tier);
            }
            finally
            {
                gfx.SimulatedFrameSeconds = 0f;
                QualitySettings.SetQualityLevel(startLevel, true);
            }
        }
    
        // ---------------------------------------------------------------- Round 3: camera, rear views, bike feel

        static IEnumerator Frames(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        [UnityTest]
        public IEnumerator Free_look_turns_the_view_and_drifts_back_to_the_front()
        {
            yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
            var follow = Camera.main.GetComponent<CameraFollow>();
            follow.Select(CameraFollow.View.Chase);
            follow.SetLook(90f, 0f);
            yield return Frames(0.6f);
            Vector3 side = Camera.main.transform.position - car.transform.position;
            float sideways = Vector3.Dot(side, car.transform.right);
            Debug.Log($"[Test] free look: chase camera {sideways:0.0} m to the side while looking 90 deg");
            Assert.Greater(Mathf.Abs(sideways), 4f, "the chase camera swings round the car");
            yield return Frames(3.5f);
            Assert.Less(follow.Look.magnitude, 6f, "no input: back to the front");

            follow.Select(CameraFollow.View.Driver);
            follow.SetLook(300f, -90f);
            Assert.AreEqual(120f, follow.Look.x, 0.01f, "cockpit: head turns at most 120 deg");
            Assert.AreEqual(-60f, follow.Look.y, 0.01f, "cockpit: looks down at most 60 deg");
            yield return Frames(0.2f);
            float yawToCar = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up),
                                                 Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up), Vector3.up);
            Assert.Greater(yawToCar, 90f, "the driver looks out of the right window");
            follow.SetLook(0f, 0f);
            follow.Select(CameraFollow.View.Chase);
        }

        [UnityTest]
        public IEnumerator Reverse_camera_and_mirror_show_behind_without_covering_the_hud()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            GameObject wall = null;
            try
            {
                yield return OnPadIn(0, new Vector3(3000f, 0.9f, 2500f));
                controller.enabled = true;      // Place() took the wheel away
                var views = Object.FindFirstObjectByType<RearViews>();
                Assert.IsNotNull(views, "RearViews on the HUD");
                Assert.IsFalse(views.ReverseShown, "not while stopped or going forward");
                // a wall behind the car
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "Test wall";
                wall.transform.localScale = new Vector3(6f, 2f, 0.3f);
                wall.transform.position = car.transform.position - car.transform.forward * 4.2f + Vector3.up * 0.5f;
                wall.transform.rotation = car.transform.rotation;
                yield return Simulate(0.2f);
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                float first = -1f, last = -1f;
                for (float t = 0f; t < 6f; t += Time.fixedDeltaTime)
                {
                    yield return new WaitForFixedUpdate();
                    if (views.RearDistance > 0f)
                    {
                        if (first < 0f) first = views.RearDistance;
                        last = views.RearDistance;
                        if (last < 0.6f) break;
                    }
                }
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Space));
                yield return Simulate(0.3f);
                Debug.Log($"[Test] reverse camera: sensor first {first:0.00} m, last {last:0.00} m");
                Assert.IsTrue(views.ReverseShown, "reversing: the rear camera is on screen");
                Assert.Greater(first, 0.8f, "the sensor sees the wall from far");
                Assert.Less(last, first, "and counts down as the car backs up");
                views.ForceReverse = true;
                yield return Frames(0.2f);
                var chasePanels = HudPanels.Concat(new[] { "Rear camera" }).ToArray();
                foreach (var (w, h) in new[] { (1920, 1080), (1024, 768), (2560, 1080) })
                    yield return LayOutAt(w, h, canvas =>
                    {
                        var panels = VisiblePanels(canvas, chasePanels);
                        Assert.IsTrue(panels.Any(p => p.name == "Rear camera"), "rear camera shown in the chase view");
                        Rect r = panels.First(p => p.name == "Rear camera").rect;
                        Assert.Greater(r.center.y, 0f, "chase view: the picture sits in the upper half, off the car");
                        AssertNoOverlap(panels, ((RectTransform)canvas.transform).rect, $"{w}x{h}, chase view + reverse camera");
                    });
                SaveHudScreenshot("60_reverse_camera.png");

                var follow = Camera.main.GetComponent<CameraFollow>();
                follow.Select(CameraFollow.View.Driver);
                views.ForceReverse = true;
                yield return Frames(0.3f);
                Assert.IsTrue(views.MirrorShown, "in the seat: mirror on screen");
                TMPro.TextMeshProUGUI toast = HudLabel("Fault toast");
                toast.color = new Color(1f, 0.3f, 0.3f);
                toast.text = "SERIOUS FAULT - Pedestrian\n<size=70%>Drove onto the zebra crossing while a pedestrian was on it</size>";
                Object.FindFirstObjectByType<VehicleNameDisplay>().enabled = false;
                HudLabel("Vehicle name").text = "Now driving: MOTORCYCLE   <size=70%>(V to change)</size>";
                var all = HudPanels.Concat(new[] { "Rear camera", "Mirror" }).ToArray();
                foreach (var (w, h) in new[] { (1920, 1080), (1280, 720), (1024, 768), (2560, 1080) })
                    yield return LayOutAt(w, h, canvas =>
                    {
                        var panels = VisiblePanels(canvas, all);
                        Assert.IsTrue(panels.Any(p => p.name == "Rear camera") && panels.Any(p => p.name == "Mirror"), "both rear views shown");
                        AssertNoOverlap(panels, ((RectTransform)canvas.transform).rect, $"{w}x{h}, reverse camera + mirror");
                    });
                SaveHudScreenshot("61_mirror_and_reverse_driver_view.png");
                views.ForceReverse = false;
                toast.text = "";
                follow.Select(CameraFollow.View.Chase);
                yield return Frames(2f);
                Assert.IsFalse(views.MirrorShown, "chase view: no mirror");
                Assert.IsFalse(views.ReverseShown, "stopped reversing: the rear camera goes away");
            }
            finally
            {
                if (wall != null) Object.Destroy(wall);
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        [UnityTest]
        public IEnumerator Motorcycle_turns_tight_at_walking_pace_switches_lean_quickly_and_holds_its_line()
        {
            Keyboard kb = VirtualKeyboard(out InputSettings previous);
            try
            {
                yield return OnPadIn(2, new Vector3(3000f, 0.9f, 2500f));
                var bike = (BikeController)Switcher().Drive;

                // walking-pace U-turn: full right bar, throttle feathered to about 6 km/h
                var radii = new List<float>();
                for (float t = 0f; t < 8f; t += Time.fixedDeltaTime)
                {
                    bool gas = car.SpeedKmh < 6f;
                    InputSystem.QueueStateEvent(kb, gas ? new KeyboardState(Key.W, Key.D) : new KeyboardState(Key.D));
                    yield return new WaitForFixedUpdate();
                    float yaw = body.angularVelocity.y;
                    if (t > 3f && yaw > 0.05f && car.SpeedKmh > 3f) radii.Add(car.SpeedKmh / 3.6f / yaw);
                }
                float uTurn = radii.Count > 0 ? radii.Average() : 99f;

                // slalom at 40 km/h: full right, then full left; time from +20 deg lean to -20 deg
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                yield return Simulate(1f);
                yield return Accelerate(kb, 40f);
                float maxSlip = 0f, tRight = -1f, tSwitch = -1f;
                for (float t = 0f; t < 4f; t += Time.fixedDeltaTime)
                {
                    bool right = t < 1.6f;
                    Key steer = right ? Key.D : Key.A;
                    InputSystem.QueueStateEvent(kb, car.SpeedKmh < 40f ? new KeyboardState(Key.W, steer) : new KeyboardState(steer));
                    yield return new WaitForFixedUpdate();
                    maxSlip = Mathf.Max(maxSlip, Mathf.Abs(bike.SideSlip));
                    if (!right && tRight < 0f && bike.LeanDegrees < 20f) tRight = t;
                    if (tRight > 0f && tSwitch < 0f && bike.LeanDegrees < -20f) tSwitch = t - tRight;
                }
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                Debug.Log($"[Test] motorcycle feel: U-turn radius {uTurn:0.0} m at walking pace, lean switch +20 to -20 deg in {tSwitch:0.00} s, " +
                          $"max side slip {maxSlip:0.00} m/s");
                Assert.Less(uTurn, 4.5f, "turns round in a narrow street");
                Assert.Greater(tSwitch, 0f, "switches from right to left lean");
                Assert.Less(tSwitch, 1.0f, "and quickly");
                Assert.Less(maxSlip, 0.8f, "the tyres hold the line (no sideways slide)");
            }
            finally
            {
                InputSystem.RemoveDevice(kb);
                if (previous != null) InputSystem.settings = previous;
            }
        }

        // ---------------------------------------------------------------- Round 3: modes, menu, weather, radio, voice

        /// <summary>Reload the town in a game mode (batch mode normally forces the exam).</summary>
        IEnumerator LoadIn(GameSession.Mode mode, int mission = 0)
        {
            GameSession.Current = mode;
            GameSession.MissionIndex = mission;
            ModeDirector.forceModeInBatch = true;
            SceneManager.LoadScene("Town");
            yield return null;
            yield return null;
            runner = Object.FindFirstObjectByType<ExamRunner>();
            car = Object.FindFirstObjectByType<CarState>();
            controller = Object.FindFirstObjectByType<CarController>();
            parking = Object.FindFirstObjectByType<ParkingChecker>();
            body = car.GetComponent<Rigidbody>();
            foreach (Civilian c in Object.FindObjectsByType<Civilian>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
            var tr = Object.FindFirstObjectByType<TrafficSpawner>();
            if (tr != null) { tr.enabled = false; foreach (AICar c in tr.Cars) Object.Destroy(c.gameObject); }
            yield return Simulate(1f);
        }

        static void BackToExam()
        {
            GameSession.Current = GameSession.Mode.Exam;
            GameSession.MissionIndex = 0;
            ModeDirector.forceModeInBatch = false;
        }

        [UnityTest]
        public IEnumerator Free_drive_has_no_route_burns_fuel_and_fills_up_at_the_station()
        {
            try
            {
                yield return LoadIn(GameSession.Mode.FreeDrive);
                var director = ModeDirector.Instance;
                Assert.AreEqual(GameSession.Mode.FreeDrive, director.Mode);
                var nav = Object.FindFirstObjectByType<RouteNavigator>();
                Assert.IsFalse(nav.enabled, "no route in free drive");
                var fuel = Object.FindFirstObjectByType<FuelSystem>();
                Assert.IsTrue(fuel.enabled, "fuel counts in free drive");
                StringAssert.Contains("FREE DRIVE", HudLabel("Exam status").text);

                fuel.SetLevel(0f);
                yield return Simulate(0.2f);
                Assert.AreEqual(0f, CarInput.ThrottleScale, "empty tank: no power");

                // stop at the pump
                Collider area = GameObject.Find("Pump area").GetComponent<Collider>();
                Vector3 at = area.bounds.center + new Vector3(0f, -0.3f, -3f);
                yield return Place(new Vector3(at.x, 0.7f, at.z), 90f);
                controller.enabled = true;
                float before = fuel.Percent;
                yield return Simulate(3f);
                Debug.Log($"[Test] fuel: {before:0}% -> {fuel.Percent:0}% after 3 s at the pump (refuelling {fuel.Refuelling})");
                Assert.IsTrue(fuel.Refuelling, "stopped in the pump area: filling up");
                Assert.Greater(fuel.Percent, before + 10f, "the tank fills");
                Assert.AreEqual(1f, CarInput.ThrottleScale, "fuel again: power again");

                runner.Finish();
                yield return null;
                StringAssert.Contains("FREE DRIVE", HudLabel("Verdict").text);
            }
            finally { BackToExam(); }
        }

        [UnityTest]
        public IEnumerator Delivery_mission_starts_in_the_truck_and_ends_with_stars_at_the_target()
        {
            try
            {
                yield return LoadIn(GameSession.Mode.Mission, 1);
                var director = ModeDirector.Instance;
                Assert.AreEqual(GameSession.Mode.Mission, director.Mode);
                Assert.AreEqual(1, Switcher().Index, "the delivery is done with the truck");
                Missions.Mission m = director.Mission;
                Assert.Less(Vector3.Distance(Flat(car.transform.position), Flat(m.Start)), 3f, "starts at the mission start");
                Assert.IsTrue(GameObject.Find("Mission marker") != null, "the destination beam shows");
                SaveHudScreenshot("62_mission_delivery_start.png");

                // a quick hop to the destination (the route itself is the player's job)
                // teleport by hand: Place() waits for physics steps, and the finish stops time
                Autopilot();
                body.linearVelocity = Vector3.zero;
                body.position = new Vector3(m.Target.x, 1f, m.Target.z - 3f);
                body.transform.position = body.position;
                // the report screen stops time, so wait by frames (physics ticks stop with it)
                for (int f = 0; f < 600 && !runner.IsFinished; f++) yield return null;
                Assert.IsTrue(runner.IsFinished, "reached the target: mission over");
                Assert.IsTrue(director.MissionDone);
                int stars = director.Stars(runner.Report);
                Debug.Log($"[Test] mission: done in {director.MissionSeconds:0.0} s, {stars} stars");
                Assert.AreEqual(3, stars, "fast and clean: three stars");
                StringAssert.Contains("MISSION DONE", HudLabel("Verdict").text);
                SaveHudScreenshot("63_mission_done.png");
            }
            finally { BackToExam(); }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        [UnityTest]
        public IEnumerator Rain_wets_the_road_greys_the_sky_and_cuts_the_grip()
        {
            var weather = Object.FindFirstObjectByType<WeatherSystem>();
            Assert.IsNotNull(weather, "WeatherSystem");
            Assert.IsFalse(weather.Raining, "clear in tests by default");
            WheelCollider w = ActiveWheels()[0];
            float dryGrip = w.sidewaysFriction.stiffness;
            var day = Object.FindFirstObjectByType<DayNightCycle>();
            Light sun = RenderSettings.sun;
            float drySun = sun.intensity;
            weather.ApplyNow(true);
            yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
            yield return Frames(7f);
            Debug.Log($"[Test] rain: wetness {weather.Wetness:0.00}, grip {dryGrip:0.00} -> {w.sidewaysFriction.stiffness:0.00}, sun {drySun:0.00} -> {sun.intensity:0.00}");
            Assert.Greater(weather.Wetness, 0.9f, "soaked after a few seconds");
            Assert.Less(w.sidewaysFriction.stiffness, dryGrip * 0.8f, "wet tyres grip less");
            Assert.Less(sun.intensity, drySun * 0.6f, "grey sky, weaker sun");
            Assert.IsTrue(weather.GetComponentInChildren<ParticleSystem>().isPlaying, "drops falling");
            SaveHudScreenshot("64_rain.png");
            Camera.main.GetComponent<CameraFollow>().Select(CameraFollow.View.Driver);
            yield return Frames(0.5f);
            SaveHudScreenshot("65_rain_driver_view.png");
            Camera.main.GetComponent<CameraFollow>().Select(CameraFollow.View.Chase);
            weather.ApplyNow(false);
            yield return Frames(1f);
            Assert.IsFalse(weather.Raining);
        }

        [UnityTest]
        public IEnumerator Menu_freezes_the_game_blocks_the_keys_and_speaks_french()
        {
            var menu = Object.FindFirstObjectByType<GameMenu>();
            Assert.IsNotNull(menu, "GameMenu");
            Assert.IsFalse(menu.IsOpen, "no menu in batch mode");
            bool french = GameSession.French;
            try
            {
                menu.ShowMain(false);
                yield return null;
                Assert.IsTrue(menu.IsOpen);
                Assert.AreEqual(0f, Time.timeScale, "the game is frozen");
                Assert.IsTrue(SessionInput.Blocked, "driving keys ignored");
                SaveHudScreenshot("66_menu.png");
                GameSession.French = true;
                menu.ShowMain(false);
                yield return null;
                Assert.AreEqual("PERMIS DE CONDUIRE", menu.Title);
                SaveHudScreenshot("67_menu_french.png");
                GameSession.French = false;
                menu.CloseMenu();
                yield return null;
                Assert.IsFalse(menu.IsOpen);
                Assert.AreEqual(1f, Time.timeScale, "unfrozen");
                Assert.IsFalse(SessionInput.Blocked);
            }
            finally
            {
                GameSession.French = french;
                if (menu.IsOpen) menu.CloseMenu();
            }
        }

        [UnityTest]
        public IEnumerator Radio_plays_two_stations_and_the_examiner_has_his_lines()
        {
            var radio = Object.FindFirstObjectByType<RadioPlayer>();
            Assert.IsNotNull(radio, "RadioPlayer");
            int saved = GameSession.RadioStation;
            try
            {
                while (radio.Station != -1) radio.Next();
                radio.Next();
                yield return null;
                Assert.AreEqual(0, radio.Station);
                Assert.IsTrue(radio.GetComponent<AudioSource>().isPlaying, "music on");
                radio.Next();
                Assert.AreEqual("Chill Wave", radio.StationName);
                radio.Next();
                Assert.AreEqual(-1, radio.Station, "then off");
                Assert.IsFalse(radio.GetComponent<AudioSource>().isPlaying);

                var voice = Object.FindFirstObjectByType<ExaminerVoice>();
                Assert.IsNotNull(voice, "ExaminerVoice");
                voice.Say("serious");
                yield return null;
                Assert.IsTrue(voice.Speaking, "the examiner speaks");
                StringAssert.Contains("serious", voice.Playing);
            }
            finally { GameSession.RadioStation = saved; }
        }

        [UnityTest]
        public IEnumerator Bus_drives_with_the_traffic_and_stops_now_and_then()
        {
            AICar busPrefab = null;
            foreach (AICar p in traffic.Prefabs) if (p.IsBus) busPrefab = p;
            Assert.IsNotNull(busPrefab, "the traffic has a bus");
            Assert.Greater(busPrefab.HalfLength, 4.5f, "a bus is long");

            yield return Place(new Vector3(-150f, 0.7f, 60f), 0f);      // out of the way
            int lane = LaneThrough(new Vector2(-100f, -2f), Vector2.right);
            AICar bus = Object.Instantiate(busPrefab);
            bus.Init(network, lane, 4f, 7, 8f);
            Time.timeScale = 4f;
            float stoppedFor = 0f, longest = 0f, movedAfter = 0f, topSpeed = 0f;
            bool shot = false;
            for (float t = 0f; t < 90f; t += Time.fixedDeltaTime)
            {
                if (bus.AtStopSeconds > 0f) { stoppedFor = bus.AtStopSeconds; longest = Mathf.Max(longest, stoppedFor); }
                else if (longest > 0f && bus.Speed > 2f) movedAfter = Mathf.Max(movedAfter, bus.Speed);
                topSpeed = Mathf.Max(topSpeed, bus.Speed);
                if (!shot && longest > 1f)
                {
                    shot = true;
                    Time.timeScale = 1f;
                    yield return Place(bus.transform.position - bus.transform.forward * 16f + bus.transform.right * 3f, Quaternion.LookRotation(bus.transform.forward).eulerAngles.y);
                    controller.enabled = false;
                    body.isKinematic = true;
                    yield return Frames(0.5f);
                    SaveHudScreenshot("68_bus_at_a_stop.png");
                    body.isKinematic = false;
                    yield return Place(new Vector3(-150f, 0.7f, 60f), 0f);
                    Time.timeScale = 4f;
                }
                if (movedAfter > 0f) break;
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Debug.Log($"[Test] bus: stopped {longest:0.0} s, top speed {topSpeed * 3.6f:0} km/h, then {movedAfter * 3.6f:0} km/h");
            Assert.GreaterOrEqual(longest, 5f, "waited at the stop");
            Assert.Greater(movedAfter, 0f, "drove on after the stop");
            Assert.Less(topSpeed * 3.6f, 55f, "a bus is not a racing car");
            Object.Destroy(bus.gameObject);
        }

        [UnityTest]
        public IEnumerator Ambulance_comes_with_its_siren_and_goes_round_the_stopped_player()
        {
            var dispatch = Object.FindFirstObjectByType<AmbulanceDispatcher>();
            Assert.IsNotNull(dispatch, "AmbulanceDispatcher");
            AmbulanceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);     // Boulevard eastbound, waiting
                Vector3 playerStart = car.Position;
                Assert.IsTrue(dispatch.SpawnNow(), "found a lane behind the player");
                AICar amb = dispatch.Current;
                Assert.IsTrue(amb.IsEmergency);
                Assert.IsNotNull(amb.GetComponent<EmergencyVehicle>(), "lights and siren");
                Assert.IsTrue(amb.GetComponent<AudioSource>().isPlaying, "siren on");
                float startBehind = Vector3.Dot(amb.transform.position - car.Position, Vector3.right);
                Assert.Less(startBehind, -30f, "comes from behind");

                bool wasClose = false, shot = false;
                float minLateral = 0f;
                for (float t = 0f; t < 40f; t += Time.fixedDeltaTime)
                {
                    wasClose |= dispatch.CloseBehind;
                    minLateral = Mathf.Min(minLateral, amb.Lateral);
                    float along = Vector3.Dot(amb.transform.position - car.Position, Vector3.right);
                    if (!shot && along > 5f && amb.Lateral < -1.5f)   // just past: in view ahead
                    {
                        shot = true;
                        SaveHudScreenshot("69_ambulance_passing.png");
                    }
                    if (along > 12f) break;
                    yield return new WaitForFixedUpdate();
                }
                float past = Vector3.Dot(amb.transform.position - car.Position, Vector3.right);
                Debug.Log($"[Test] ambulance: ended {past:0.0} m ahead, moved over {minLateral:0.0} m, close behind {wasClose}");
                Assert.IsTrue(wasClose, "it came right up behind the player");
                Assert.Less(minLateral, -1.8f, "it moved out to go round");
                Assert.Greater(past, 12f, "it got past");
                Assert.AreEqual(0, Count(CollisionRule.RuleName), "no crash");
                Assert.AreEqual(0, Count(EmergencyRule.RuleName), "waiting for it is right: no fault");
                Assert.Less(Vector3.Distance(playerStart, car.Position), 0.5f, "the player was not pushed");
            }
            finally { AmbulanceDispatcher.AllowInTests = false; }
        }

        // ================================================================ round 4

        /// <summary>Controller on, input from the script (throttle, brake).</summary>
        void Script(float throttle, float brake)
        {
            controller.enabled = true;
            CarInput.Scripted = true;
            CarInput.ScriptThrottle = throttle;
            CarInput.ScriptBrake = brake;
            CarInput.ScriptSteer = 0f;
        }

        IEnumerator PlaceOnHill(float along)
        {
            Autopilot();
            float angle = Mathf.Atan2(1.2f, 12f) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(-angle, 90f, 0f);
            var pos = new Vector3(-30f + along, along / 12f * 1.2f + 0.75f, -186f);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = pos;
            body.rotation = rot;
            body.transform.SetPositionAndRotation(pos, rot);
            yield return Simulate(0.3f);
        }

        [UnityTest]
        public IEnumerator Hill_start_rolls_back_without_a_brake_and_the_rule_sees_it()
        {
            var ground = Object.FindFirstObjectByType<TestGround>();
            Assert.IsNotNull(ground, "TestGround");
            try
            {
                // 1) drive up, brake to a stop and keep the foot on the brake: it stays
                yield return PlaceOnHill(1.5f);
                Script(0.6f, 0f);
                for (float t = 0f; t < 6f && car.SpeedKmh < 9f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Script(0f, 1f);
                for (float t = 0f; t < 6f && !car.IsStopped; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                yield return Simulate(0.6f);
                float x0 = car.Position.x;
                yield return Simulate(1.5f);
                Assert.Less(Mathf.Abs(car.Position.x - x0), 0.35f, "held on the brake it does not roll");
                Assert.IsTrue(ground.OnSlope, "on the hill zone");

                // 2) let go of everything: gravity wins, it rolls back
                Script(0f, 0f);
                yield return Simulate(1.5f);
                float back = x0 - car.Position.x;
                Debug.Log($"[Test] hill: rolled back {back:0.00} m in 1.5 s with no input");
                Assert.Greater(back, 0.6f, "no hold on a hill: the car rolls back");
                SaveHudScreenshot("70_hill_rolling_back.png");

                // 3) drive up and away: the rule judges the roll back
                Script(0.8f, 0f);
                for (float t = 0f; t < 8f && ground.Hill.Tracking; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsFalse(ground.Hill.Tracking, "the hill start was judged");
                Assert.AreEqual(1, Count(HillStartRule.RuleName), "rolling back is a fault");
            }
            finally { CarInput.Scripted = false; }
        }

        [UnityTest]
        public IEnumerator Parallel_park_in_the_gap_passes_crooked_fails()
        {
            var ground = Object.FindFirstObjectByType<TestGround>();
            Assert.IsNotNull(ground, "TestGround");
            yield return Place(new Vector3(17.2f, 0.7f, -206.2f), 90f);
            yield return Simulate(0.5f);
            ParkingResult good = ground.JudgeParallel();
            Assert.IsTrue(good.Passed, good.Summary);
            yield return Place(new Vector3(17.2f, 0.7f, -205.6f), 70f);
            yield return Simulate(0.5f);
            ParkingResult bad = ground.JudgeParallel();
            Assert.IsFalse(bad.Passed, "20 degrees off");
            yield return Place(new Vector3(17.2f, 0.7f, -206.2f), 90f);
            var cam = Camera.main.GetComponent<CameraFollow>();
            cam.Select(CameraFollow.View.Chase);
            yield return Frames(0.6f);
            SaveHudScreenshot("71_parallel_park.png");
        }

        [UnityTest]
        public IEnumerator Flat_tyre_stop_with_hazards_gets_repaired_without_a_fault()
        {
            var breakdowns = Object.FindFirstObjectByType<Breakdowns>();
            var signals = Object.FindFirstObjectByType<TurnSignals>();
            Assert.IsNotNull(breakdowns, "Breakdowns");
            Breakdowns.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
                Script(0.6f, 0f);
                for (float t = 0f; t < 10f && car.SpeedKmh < 35f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsTrue(breakdowns.StartFlat(), "tyre went flat");
                Assert.IsTrue(breakdowns.IsFlat);
                Script(0f, 0.6f);
                signals.SetHazards(true);
                for (float t = 0f; t < 6f && !car.IsStopped; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsTrue(car.IsStopped, "stopped");
                SaveHudScreenshot("72_flat_tyre_hazards.png");
                for (float t = 0f; t < 10f && breakdowns.IsFlat; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsFalse(breakdowns.IsFlat, "roadside help changed the wheel");
                Assert.AreEqual(1, breakdowns.Repairs);
                Assert.AreEqual(0, Count(BreakdownRule.RuleName), "stopped with hazards: no fault");
            }
            finally { Breakdowns.AllowInTests = false; CarInput.Scripted = false; signals.SetHazards(false); }
        }

        [UnityTest]
        public IEnumerator Speed_camera_flashes_only_when_too_fast()
        {
            SpeedCamera cam = Object.FindObjectsByType<SpeedCamera>(FindObjectsSortMode.None)
                                    .OrderBy(c => Vector3.Distance(c.transform.position, new Vector3(-70f, 3f, 6.6f))).First();
            yield return Place(new Vector3(-95f, 0.7f, 2f), 90f);
            yield return Drive(40f, 3f);                               // 40 in the 50 zone, past the camera
            Assert.AreEqual(0, cam.Flashes, "legal speed: no flash");
            yield return Place(new Vector3(-95f, 0.7f, 2f), 90f);
            yield return Drive(80f, 2f);
            Assert.AreEqual(1, cam.Flashes, "too fast: flash");
            SaveHudScreenshot("73_speed_camera_flash.png");
        }

        [UnityTest]
        public IEnumerator Police_comes_and_fines_a_driver_who_pulls_over()
        {
            var police = Object.FindFirstObjectByType<PoliceDispatcher>();
            Assert.IsNotNull(police, "PoliceDispatcher");
            PoliceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
                Assert.IsTrue(police.Call(78f, 50f), "found a lane behind");
                Assert.IsNotNull(police.Current);
                bool shot = false;
                for (float t = 0f; t < 25f && police.Fine == 0; t += Time.fixedDeltaTime)
                {
                    if (!shot && police.CloseBehind) { shot = true; SaveHudScreenshot("74_police_behind.png"); }
                    yield return new WaitForFixedUpdate();
                }
                Assert.AreEqual(400, police.Fine, "28 km/h over, stopped: 400 DH");
            }
            finally { PoliceDispatcher.AllowInTests = false; }
        }

        [UnityTest]
        public IEnumerator Child_runs_out_far_enough_ahead_to_stop()
        {
            var dash = Object.FindFirstObjectByType<ChildDash>();
            Assert.IsNotNull(dash, "ChildDash");
            ChildDash.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-112f, 0.7f, -2f), 90f);
                yield return Drive(40f, 0.5f);
                Assert.IsTrue(dash.TrySpawn(), "a straight road ahead");
                Assert.GreaterOrEqual(dash.SpawnAhead, 32f, "far enough to stop");
                float speed = 40f;
                bool sawInLane = false, shot = false;
                for (float t = 0f; t < 12f; t += Time.fixedDeltaTime)
                {
                    if (dash.Child == null) break;
                    float ahead = Vector3.Dot(dash.Child.transform.position - car.Position, Vector3.right);
                    if (ahead < 34f) speed = Mathf.Max(0f, speed - 6f * 3.6f * Time.fixedDeltaTime);   // brake at 6 m/s²
                    Hold(speed);
                    sawInLane |= dash.ChildInLane;
                    if (!shot && dash.ChildInLane) { shot = true; SaveHudScreenshot("75_child_runs_out.png"); }
                    if (dash.Stops > 0 && !dash.ChildInLane) break;
                    yield return new WaitForFixedUpdate();
                }
                Debug.Log($"[Test] child: spawned {dash.SpawnAhead:0} m ahead, stops {dash.Stops}");
                Assert.IsTrue(sawInLane, "the child ran into the lane");
                Assert.AreEqual(1, dash.Stops, "the driver stopped for the child");
                Assert.AreEqual(0, Count(CollisionRule.RuleName), "nobody was hit");
            }
            finally { ChildDash.AllowInTests = false; }
        }

        [UnityTest]
        public IEnumerator A_crash_dents_the_car_and_costs_power_until_repaired()
        {
            var damage = Object.FindFirstObjectByType<CarDamage>();
            Assert.IsNotNull(damage, "CarDamage");
            yield return Place(new Vector3(0f, 0.7f, -206.3f), 90f);
            yield return Drive(35f, 1.6f);                              // into the first parked car (x 9.4)
            yield return Simulate(0.5f);
            Debug.Log($"[Test] damage {damage.Damage01:0.00}, dents {damage.Dents}, power {CarInput.DamageScale:0.00}");
            Assert.Greater(damage.Damage01, 0.1f, "damaged");
            Assert.Less(CarInput.DamageScale, 1f, "less power");
            Assert.GreaterOrEqual(damage.Dents, 1, "the body is dented");
            var cam = Camera.main.GetComponent<CameraFollow>();
            cam.Select(CameraFollow.View.Chase);
            cam.SetLook(150f, -10f);
            yield return Frames(0.4f);
            SaveHudScreenshot("76_crash_damage.png");
            damage.Repair();
            Assert.AreEqual(0f, damage.Damage01);
            Assert.AreEqual(1f, CarInput.DamageScale);
        }
    
        [UnityTest]
        public IEnumerator Manual_gears_pull_away_with_the_clutch_and_stall_without_it()
        {
            GameSession.ForceManualInTests = true;
            try
            {
                yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
                ManualGearbox box = controller.Gearbox;
                Assert.IsNotNull(box, "manual mode has a gearbox");
                box.SetGear(ManualGearbox.Neutral);
                Script(0f, 0f);
                CarInput.ScriptClutch = 0f;
                Object.FindFirstObjectByType<CarInput>().PressGearUp();
                Assert.AreEqual(ManualGearbox.Neutral, box.Gear, "no clutch: the gear does not go in");
                CarInput.ScriptClutch = 1f;
                Object.FindFirstObjectByType<CarInput>().PressGearUp();
                Assert.AreEqual(1, box.Gear, "clutch down: first gear");
                // pull away: some gas, let the clutch up slowly
                for (float t = 0f; t < 3f; t += Time.fixedDeltaTime)
                {
                    CarInput.ScriptThrottle = 0.45f;
                    CarInput.ScriptClutch = Mathf.Clamp01(1f - t / 1.5f);
                    yield return new WaitForFixedUpdate();
                }
                Debug.Log($"[Test] manual: {car.SpeedKmh:0} km/h, {box.Rpm:0} rpm, running {box.Running}");
                Assert.IsTrue(box.Running, "a smooth clutch does not stall");
                Assert.Greater(car.SpeedKmh, 5f, "moving in first");
                SaveHudScreenshot("77_manual_first_gear.png");
                // brake hard to a stop without the clutch: stall
                CarInput.ScriptThrottle = 0f;
                CarInput.ScriptBrake = 1f;
                CarInput.ScriptClutch = 0f;
                for (float t = 0f; t < 5f && box.Running; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsFalse(box.Running, "stopped in gear without the clutch: stalled");
                yield return Frames(0.2f);
                StringAssert.Contains("STALLED", DriverHud.Instance != null ? HudPanelText() : "STALLED");
            }
            finally { GameSession.ForceManualInTests = false; CarInput.Scripted = false; CarInput.ScriptClutch = 0f; }
        }

        static string HudPanelText()
        {
            var t = DriverHud.Instance.transform.root.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true)
                    .FirstOrDefault(x => x.name == "Driver panel");
            return t != null ? t.text : "";
        }

        [UnityTest]
        public IEnumerator Wipers_clear_the_rain_off_the_windscreen()
        {
            var wipers = Object.FindFirstObjectByType<Wipers>();
            var weather = Object.FindFirstObjectByType<WeatherSystem>();
            Assert.IsNotNull(wipers, "Wipers");
            yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
            var cam = Camera.main.GetComponent<CameraFollow>();
            cam.Select(CameraFollow.View.Driver);
            weather.ApplyNow(true);
            try
            {
                yield return Frames(4f);
                Assert.Greater(wipers.Drops, 0.3f, "rain builds up on the glass");
                SaveHudScreenshot("78_rain_no_wipers.png");
                wipers.Toggle();
                yield return Frames(1.6f);
                Assert.Less(wipers.Drops, 0.2f, "the wipers clear it");
                Assert.IsTrue(wipers.On);
                yield return Frames(0.25f);
                SaveHudScreenshot("79_wipers_on.png");
            }
            finally { if (wipers.On) wipers.Toggle(); weather.ApplyNow(false); cam.Select(CameraFollow.View.Chase); }
        }

        [UnityTest]
        public IEnumerator Clicking_a_fault_dot_replays_that_moment()
        {
            var replay = Object.FindFirstObjectByType<FaultReplay>();
            var map = Object.FindFirstObjectByType<FaultMapView>();
            Assert.IsNotNull(replay, "FaultReplay");
            yield return Place(new Vector3(2f, 0.7f, -130f), 0f);
            yield return Drive(40f, 4f);
            var rule = new ScriptedRule();
            runner.Register(rule);
            Vector3 at = car.Position;
            rule.Emit(new Fault("Speed limit", Severity.Minor, runner.Elapsed, at, "test fault for the replay"));
            yield return Drive(40f, 2.5f);
            runner.Finish();
            for (int i = 0; i < 3; i++) yield return null;
            Assert.Greater(replay.Samples, 40, "the path was recorded");
            Assert.AreEqual(1, map.MarkerCount);
            // a real click reaches the dot: raycast the UI at the dot's place on screen
            var dot = map.GetComponentsInChildren<RectTransform>(true).First(r => r.name == "Fault 1");
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, dot.TransformPoint(dot.rect.center));
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            UnityEngine.EventSystems.EventSystem.current.RaycastAll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { position = screen }, hits);
            Assert.IsTrue(hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(dot), $"the mouse hits the dot (top hit: {(hits.Count > 0 ? hits[0].gameObject.name : "none")})");
            map.ClickMarker(0);
            Assert.IsTrue(replay.Playing, "click: the replay plays");
            // the ghost is the car you see, not the switched-off box body and wheels inside it
            Transform ghost = GameObject.Find("Replay ghost").transform;
            int visible = car.GetComponentsInChildren<MeshRenderer>(false).Count(r => r.enabled);
            Assert.AreEqual(visible, ghost.childCount, "the ghost copies exactly the parts that are visible");
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 5.1f) yield return null;      // to the fault moment (5 s before it)
            Debug.Log($"[Test] replay: ghost {Vector3.Distance(replay.GhostPosition, at):0.0} m from the fault");
            Assert.Less(Vector3.Distance(replay.GhostPosition, at), 6f, "the ghost is where the fault happened");
            SaveHudScreenshot("80_fault_replay.png");
            map.ClickMarker(0);
            Assert.IsFalse(replay.Playing, "click again: back to the map");
        }

        [UnityTest]
        public IEnumerator Left_door_mirror_shows_in_the_drivers_seat()
        {
            var views = Object.FindFirstObjectByType<RearViews>();
            yield return Place(new Vector3(2f, 0.7f, -100f), 0f);
            var cam = Camera.main.GetComponent<CameraFollow>();
            cam.Select(CameraFollow.View.Chase);
            yield return Frames(0.3f);
            Assert.IsFalse(views.LeftMirrorShown, "not in the chase view");
            cam.Select(CameraFollow.View.Driver);
            yield return Frames(0.5f);
            try
            {
                Assert.IsTrue(views.LeftMirrorShown, "driver's seat: door mirror");
                Assert.IsNotNull(views.LeftMirrorCamera.targetTexture);
                SaveHudScreenshot("81_left_door_mirror.png");
            }
            finally { cam.Select(CameraFollow.View.Chase); }
        }

        [UnityTest]
        public IEnumerator Night_rain_headlights_light_the_wet_road()
        {
            var cycle = Object.FindFirstObjectByType<DayNightCycle>();
            var weather = Object.FindFirstObjectByType<WeatherSystem>();
            var lamps = Object.FindFirstObjectByType<Headlights>();
            yield return Place(new Vector3(2f, 0.9f, -110f), 0f);
            cycle.Skip(11f);                                     // 11:00 -> 22:00
            weather.ApplyNow(true);
            if (!lamps.IsOn) lamps.Toggle();
            yield return Frames(8f);                             // the road gets soaked
            try
            {
                Assert.IsTrue(cycle.IsNight, "night");
                Assert.Greater(weather.Wetness, 0.9f, "wet road");
                Assert.IsTrue(lamps.IsOn, "headlights on");
                SaveHudScreenshot("82_night_rain_headlights.png");
                Camera.main.GetComponent<CameraFollow>().Select(CameraFollow.View.Driver);
                yield return Frames(0.5f);
                SaveHudScreenshot("83_night_rain_driver_view.png");
            }
            finally
            {
                Camera.main.GetComponent<CameraFollow>().Select(CameraFollow.View.Chase);
                weather.ApplyNow(false);
                cycle.Skip(10f);
            }
        }
        [UnityTest]
        public IEnumerator Ambulance_is_solid_the_player_cannot_drive_through_it()
        {
            var dispatch = Object.FindFirstObjectByType<AmbulanceDispatcher>();
            AmbulanceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
                Assert.IsTrue(dispatch.SpawnNow());
                Collider[] mine = dispatch.Current.GetComponentsInChildren<Collider>();
                Assert.Greater(mine.Length, 0, "the ambulance has colliders");
                int pairs = 0;
                foreach (Collider theirs in car.GetComponentsInChildren<Collider>(true))
                    foreach (Collider c in mine)
                    {
                        if (c.isTrigger || theirs.isTrigger) continue;
                        pairs++;
                        Assert.IsFalse(Physics.GetIgnoreCollision(c, theirs), "collision with the player is on");
                    }
                Assert.Greater(pairs, 0);
            }
            finally { AmbulanceDispatcher.AllowInTests = false; }
        }

        [UnityTest]
        public IEnumerator Police_chase_grows_to_three_stars_then_busts_and_holds_the_car()
        {
            var police = Object.FindFirstObjectByType<PoliceDispatcher>();
            PoliceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-150f, 0.7f, -2f), 90f);
                Assert.IsTrue(police.Pursue("ran a red light", 2, 800), "chase starts");
                Assert.AreEqual(2, police.Level);
                Assert.GreaterOrEqual(police.CarCount, 2, "two cars at two stars");
                for (float t = 0f; t < 25f && police.Level < 3; t += Time.fixedDeltaTime)
                {
                    Hold(30f);
                    yield return new WaitForFixedUpdate();
                }
                Assert.AreEqual(3, police.Level, "ran: three stars");
                Assert.GreaterOrEqual(police.CarCount, 3, "a roadblock joins");
                SaveHudScreenshot("84_police_chase.png");
                for (float t = 0f; t < 30f && !police.Busted; t += Time.fixedDeltaTime)
                {
                    Hold(0f);
                    yield return new WaitForFixedUpdate();
                }
                Assert.IsTrue(police.Busted, "stopped near the police: busted");
                Assert.AreEqual(1600, police.Fine, "800 DH doubled for running");
                Assert.IsTrue(CarInput.Locked, "the car is held still");
                SaveHudScreenshot("85_police_busted.png");
            }
            finally { PoliceDispatcher.AllowInTests = false; CarInput.LockedUntil = 0f; }
        }
        [UnityTest]
        public IEnumerator North_district_has_roads_lanes_and_buildings()
        {
            yield return null;
            bool[] found = new bool[4];
            Vector2[] spots = { new Vector2(80f, 150f), new Vector2(-125f, 150f), new Vector2(0f, 190f), new Vector2(160f, 150f) };
            for (int lane = 0; lane < network.LaneCount; lane++)
            {
                float len = network.Path(lane).Length;
                for (float d = 0f; d < len; d += 4f)
                {
                    Vector3 p = network.PointOn(lane, d, out _);
                    for (int i = 0; i < spots.Length; i++)
                        if (Vector2.Distance(new Vector2(p.x, p.z), spots[i]) < 3.5f) found[i] = true;
                }
            }
            string[] names = { "Market Street north", "Mill Street north", "North Road", "East Street north" };
            for (int i = 0; i < found.Length; i++) Assert.IsTrue(found[i], names[i] + " has a traffic lane");
            int farNorth = 0, middleNorth = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (t.name != "Building") continue;
                if (t.position.z > 198f) farNorth++;
                if (t.position.z > 115f && t.position.z < 185f) middleNorth++;
            }
            Assert.GreaterOrEqual(farNorth, 6, "buildings beyond the North Road");
            Assert.GreaterOrEqual(middleNorth, 6, "buildings between Rue and the North Road");
            // a car can drive the whole of Market Street north: no building in the lane
            foreach (float z in new[] { 40f, 80f, 130f, 170f })
                Assert.IsFalse(Physics.CheckBox(new Vector3(80f, 1.5f, z), new Vector3(2f, 1f, 2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore),
                               "Market Street is clear at z=" + z);
            Debug.Log($"[Test] north district: {farNorth} far-north and {middleNorth} middle buildings");
        }
        [UnityTest]
        public IEnumerator Town_life_umbrellas_in_rain_and_a_jump_at_a_fast_car()
        {
            var spawner = Object.FindFirstObjectByType<CivilianSpawner>();
            var weather = Object.FindFirstObjectByType<WeatherSystem>();
            Assert.IsNotNull(car.GetComponent<SkidMarks>(), "skid marks on the player's car");
            yield return Place(new Vector3(8f, 0.7f, -150f), 0f);
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(5.5f, 0f, -140f), out UnityEngine.AI.NavMeshHit hit, 30f, UnityEngine.AI.NavMesh.AllAreas));
            GameObject go = Object.Instantiate(spawner.Prefabs[1], hit.position, Quaternion.identity);
            var civ = go.GetComponent<Civilian>();
            civ.Init(car, 5);
            try
            {
                weather.ApplyNow(true);
                yield return Frames(1.2f);
                Assert.IsTrue(civ.UmbrellaUp, "umbrella up in the rain");
                weather.ApplyNow(false);
                yield return Frames(1.2f);
                Assert.IsFalse(civ.UmbrellaUp, "umbrella down when it stops");

                Vector3 pos = go.transform.position;
                body.position = pos + new Vector3(-4f, 0.7f, -12f);
                body.transform.position = body.position;
                body.rotation = Quaternion.LookRotation(new Vector3(4f, 0f, 12f).normalized);
                for (float t = 0f; t < 1.0f && !civ.Startled; t += Time.fixedDeltaTime)
                {
                    Hold(70f);
                    yield return new WaitForFixedUpdate();
                }
                Assert.IsTrue(civ.Startled, "the pedestrian jumps away from a car doing 70 km/h at 5 m");
            }
            finally { weather.ApplyNow(false); Object.Destroy(go); }
        }

        [UnityTest]
        public IEnumerator Traffic_honks_at_a_player_who_blocks_the_road()
        {
            yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);      // stopped on the Boulevard, eastbound lane
            int lane = LaneThrough(new Vector2(-100f, -2f), Vector2.right);
            AICar ai = SpawnAI(lane, 20f, 30f);
            bool honked = false;
            for (float t = 0f; t < 25f && !honked; t += Time.fixedDeltaTime)
            {
                foreach (var a in ai.GetComponents<AudioSource>()) honked |= a.isPlaying && a.clip != null && a.clip.name == "AI horn";
                yield return new WaitForFixedUpdate();
            }
            Object.Destroy(ai.gameObject);
            Assert.IsTrue(honked, "the car behind honks after waiting");
        }
        [UnityTest]
        public IEnumerator Park_has_a_pond_trees_and_walking_paths()
        {
            yield return null;
            GameObject park = GameObject.Find("Park");
            Assert.IsNotNull(park, "the park group");
            Assert.IsNotNull(park.transform.Find("Pond water"), "a pond");
            int trees = 0;
            foreach (Transform t in park.transform) if (t.name == "Tree") trees++;
            Assert.GreaterOrEqual(trees, 25, "trees");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(0f, 0f, 150f), out UnityEngine.AI.NavMeshHit hit, 1.5f, UnityEngine.AI.NavMesh.AllAreas),
                          "the park path is walkable for civilians");
        }

        [UnityTest]
        public IEnumerator Bus_stops_have_shelters_and_waiting_queues()
        {
            yield return null;
            int shelters = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name == "bus_shelter") shelters++;
            Assert.GreaterOrEqual(shelters, 8, "bus shelters");
            Assert.GreaterOrEqual(Object.FindObjectsByType<BusStop>(FindObjectsSortMode.None).Length, 8, "queue spots");
            Assert.GreaterOrEqual(standingCivilians, 16, "people waiting at the stops");
        }

        [UnityTest]
        public IEnumerator Crash_darkens_the_body_breaks_a_headlamp_and_a_hit_car_stops_with_hazards()
        {
            var damage = Object.FindFirstObjectByType<CarDamage>();
            var lights = Object.FindFirstObjectByType<Headlights>();
            Assert.IsNotNull(damage, "CarDamage");
            Assert.IsNotNull(lights, "Headlights");
            damage.Repair();
            damage.Apply(0.6f, car.Position + car.Forward * 2f);
            yield return null;
            Assert.AreEqual(1, lights.Broken, "one headlamp smashed past half damage");
            damage.Apply(0.3f, car.Position + car.Forward * 2f);
            Assert.AreEqual(2, lights.Broken, "both smashed when nearly wrecked");
            damage.Repair();
            Assert.AreEqual(0, lights.Broken, "the garage fixes the lamps");

            yield return Place(new Vector3(-40f, 0.7f, -2f), 90f);
            int lane = LaneThrough(new Vector2(-100f, 2f), Vector2.left);
            AICar ai = SpawnAI(lane, 60f, 30f);
            yield return Simulate(0.5f);
            ai.StopAfterHit(7f);
            yield return Simulate(4.5f);
            Vector3 p1 = ai.transform.position;
            yield return Simulate(0.6f);
            Assert.IsTrue(ai.HazardsOn, "hazards while it waits");
            Assert.Less(Vector3.Distance(p1, ai.transform.position), 0.8f, "it has stopped (it was doing 30 km/h)");
            yield return Simulate(3f);
            Assert.IsFalse(ai.HazardsOn, "hazards off, it drives on");
            Object.Destroy(ai.gameObject);
        }

        [UnityTest]
        public IEnumerator Market_street_crossing_has_its_own_traffic_lights()
        {
            yield return null;
            var near = Object.FindObjectsByType<TrafficLightLine>(FindObjectsSortMode.None)
                             .Where(l => Vector3.Distance(l.transform.position, new Vector3(80f, 0f, 110f)) < 12f).ToArray();
            Assert.AreEqual(4, near.Length, "four approaches with a light each");
            Assert.AreEqual(4, near.Select(l => l.Light).Distinct().Count(), "one light per approach");
        }

        [UnityTest]
        public IEnumerator Police_catch_up_with_a_fast_car_and_stop_right_behind_it_when_it_stops()
        {
            var police = Object.FindFirstObjectByType<PoliceDispatcher>();
            PoliceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-150f, 0.7f, -2f), 90f);
                Assert.IsTrue(police.Pursue("test", 1, 500), "chase starts");
                float closest = 999f;
                for (float t = 0f; t < 16f; t += Time.fixedDeltaTime)        // 60 km/h: they must close the 60 m
                {
                    Hold(60f);
                    if (police.Current != null) closest = Mathf.Min(closest, Vector3.Distance(police.Current.transform.position, car.Position));
                    yield return new WaitForFixedUpdate();
                }
                Assert.Less(closest, 20f, "the police car caught up");
                for (float t = 0f; t < 15f && !police.Busted; t += Time.fixedDeltaTime)
                {
                    Hold(0f);
                    yield return new WaitForFixedUpdate();
                }
                Assert.IsTrue(police.Busted, "they stopped next to the stopped car");
                float d = Vector3.Distance(police.Current.transform.position, car.Position);
                Assert.Less(d, 16f, "close to the car, not driving past");
                yield return Simulate(1f);
                Assert.Less(police.Current.Speed, 0.3f, "and they stay there (held still)");
            }
            finally { PoliceDispatcher.AllowInTests = false; CarInput.LockedUntil = 0f; }
        }

        [UnityTest]
        public IEnumerator Losing_the_police_shows_a_countdown_then_ends_the_chase()
        {
            var police = Object.FindFirstObjectByType<PoliceDispatcher>();
            PoliceDispatcher.AllowInTests = true;
            try
            {
                yield return Place(new Vector3(-150f, 0.7f, -2f), 90f);
                Assert.IsTrue(police.Pursue("test", 1, 500), "chase starts");
                yield return Place(new Vector3(280f, 0.7f, 150f), 0f);        // far away on the highway ring
                yield return Simulate(2.5f);
                Assert.GreaterOrEqual(police.EvadeLeft, 0f, "the countdown runs while they are out of reach");
                Assert.Less(police.EvadeLeft, 10f);
                for (float t = 0f; t < 14f && police.Active; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                Assert.IsFalse(police.Active, "you lost them");
                Assert.IsTrue(police.Escaped);
            }
            finally { PoliceDispatcher.AllowInTests = false; CarInput.LockedUntil = 0f; }
        }
}
}
