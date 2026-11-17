using System.Collections;
using System.Linq;
using DrivingPermit.Rules;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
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
            foreach (Civilian c in Object.FindObjectsByType<Civilian>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
            yield return Simulate(1f);
        }

        int spawnedCivilians;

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
                         .First(l => Vector3.Dot(l.transform.forward, Vector3.forward) > 0.9f).Light;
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
                canvas.planeDistance = 1f;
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
            float guard = 0f;
            while (!crossing.IsOccupied && guard < 40f) { guard += Time.fixedDeltaTime; yield return new WaitForFixedUpdate(); }
            Assert.IsTrue(crossing.IsOccupied);
            yield return Drive(20f, 2.5f);
            Assert.GreaterOrEqual(Count(PedestrianRule.RuleName), 1);
            Assert.AreEqual(Severity.Serious, First(PedestrianRule.RuleName).Severity);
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
    }
}
