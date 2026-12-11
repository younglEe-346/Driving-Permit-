using System.Collections;
using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Demo chapters: the opening and a full exam driven cleanly to a PASS.</summary>
public partial class DemoDirector
{
    // the car park: the driveway from the Boulevard, the aisle, and the coned test bay (TownBuilder.ParkingLot)
    static readonly Vector3[] IntoCarPark =
    {
        new Vector3(-70f, 0f, 2f), new Vector3(-76f, 0f, 1f), new Vector3(-79.3f, 0f, -2.5f), new Vector3(-80f, 0f, -7f),
        new Vector3(-80f, 0f, -14f), new Vector3(-79.5f, 0f, -20f), new Vector3(-77f, 0f, -24.5f), new Vector3(-72f, 0f, -26.5f),
        new Vector3(-66f, 0f, -26.5f),
    };
    static readonly Vector3[] ReverseIntoBay =
    {
        new Vector3(-71f, 0f, -26.6f), new Vector3(-75.5f, 0f, -27.6f), new Vector3(-78.6f, 0f, -30f), new Vector3(-79.8f, 0f, -33.5f),
        new Vector3(-80f, 0f, -36.5f), new Vector3(-80f, 0f, -39.3f),
    };

    IEnumerator Intro()
    {
        overlay.Hud(false);
        Vector3 town = new Vector3(0f, 0f, -20f);
        SkipTo(17.2f);                                          // late afternoon: the sun is on the side we look at
        IslandView(62f, 38f, 10.5f);
        yield return Wait(1f);
        yield return Say("intro_1");
        yield return Card("ENSAM  ·  Master's Project 14", "Driving Permit", "A driving-exam simulator built in Unity 6", 5f, 0.35f);
        yield return Wait(4.5f);
        SkipTo(11f);
        film.Orbit(town, null, 230f, 110f, 7f, 225f, 45f);
        yield return Wait(9f);
        Vector3 c = car.Position;
        film.Glide(c - car.Forward * 120f + Vector3.up * 100f, c + car.Forward * 10f, c - car.Forward * 45f + Vector3.up * 38f, c + car.Forward * 4f, 5f, 55f);
        yield return Quiet();
        yield return Say("intro_2");
        yield return Wait(4.6f);
        overlay.Hud(true);
        Cue("segment\tchase");
        View(CameraFollow.View.Chase);
        yield return Wait(1.5f);
    }

    IEnumerator Exam()
    {
        var nav = FindFirstObjectByType<RouteNavigator>();
        var route = new List<Vector3>();
        foreach (var step in nav.Steps) route.Add(step.position);

        View(CameraFollow.View.Driver);
        yield return Wait(0.5f);
        yield return Card("Chapter 1", "The driving exam", "Start check · satnav · signs · lights · pedestrians · parking");

        // ---- start check: belt, left indicator, look over the left shoulder
        yield return Say("exam_1");
        Label("Start check", "Seatbelt · left indicator · look over the left shoulder");
        yield return Wait(1.6f);
        input.PressBelt();
        yield return Wait(1.4f);
        signals.Set(TurnSignal.Left);
        yield return Wait(1.2f);
        pilot.LookOver(-1, 2f);
        yield return Wait(2.6f);
        NoLabel();
        yield return Quiet();

        // ---- the route: the pacer car knows the roads, the satnav knows the way
        pilot.Signals = true;
        pilot.Follow(pilot.Along(route), 0.93f);
        yield return Wait(2.5f);
        signals.Set(TurnSignal.Off);
        View(CameraFollow.View.Chase);
        yield return Wait(1f);
        yield return Say("exam_2");
        Label("Satnav and minimap", "The exam route, the next instruction and its distance");

        var said = new HashSet<string>();
        float labelOff = Now + 6f, start = Now;
        bool viewsDone = false;
        while (Now - start < 420f)
        {
            if (Now > labelOff) { NoLabel(); labelOff = float.MaxValue; }
            // a second camera for a moment: from above at the roundabout
            if (angleUntil > 0f && Now > angleUntil) { angleUntil = 0f; View(CameraFollow.View.Chase); }

            // what the pacer is stopping for, once it is really slowing for it close by
            string waiting = pilot.Pacer != null && pilot.Pacer.Speed < 4f && pilot.Pacer.Gap < 25f ? pilot.Pacer.WaitingFor : "";
            if (waiting == "pedestrian on the crossing" && said.Add("zebra")) { Label("Zebra crossing", "Pedestrians first: wait until the crossing is clear"); labelOff = Now + 6f; SayLater("exam_zebra"); }
            if ((waiting == "red light" || waiting == "amber light") && said.Add("light")) { Label("Traffic light", "Stop before the line on red"); labelOff = Now + 6f; SayLater("exam_light"); }
            if (waiting == "STOP sign" && said.Add("stop")) { Label("STOP sign", "A full stop before the line"); labelOff = Now + 6f; SayLater("exam_stop"); }

            if (nav.Ready && !nav.Finished)
            {
                Maneuver m = nav.NextManeuver;
                float d = nav.DistanceToManeuver;
                if (m == Maneuver.Roundabout && d < 40f && said.Add("round")) { Label("Roundabout", "Give way, first exit, right indicator"); labelOff = Now + 7f; SayLater("exam_round"); }
                if ((m == Maneuver.Right || m == Maneuver.Left) && d < 45f && said.Add("turn")) { Label("Turning", "Indicator on, and a look over that shoulder"); labelOff = Now + 6f; SayLater("exam_turn"); }
            }
            // the roundabout (first exit): right indicator from the way in until just after the way out
            bool inRound = Mathf.Abs(car.Position.x) < 30f && Mathf.Abs(car.Position.z - 110f) < 30f;
            if (inRound && said.Add("round_in")) { pilot.Signals = false; signals.Set(TurnSignal.Right); Cue("roundabout: right indicator"); film.Drone(car.transform, 13f, 13f, 0f, 55f); angleUntil = Now + 6f; }
            if (!inRound && said.Contains("round_in") && said.Add("round_out")) { signals.Set(TurnSignal.Off); pilot.Signals = true; Cue("roundabout: indicator off"); }

            // the three views, once, on the straight after the STOP (so the two do not share a camera)
            if (!viewsDone && said.Contains("stop") && labelOff == float.MaxValue && car.SpeedKmh > 30f && !Speaking)
            {
                viewsDone = true;
                StartCoroutine(Views());
            }
            if (said.Contains("turn") && said.Add("limits")) SayLater("exam_limits");

            // the car park entrance is off the lane network: drive it by points
            if (car.Position.x < -60f && Mathf.Abs(car.Position.z - 2f) < 5f && car.Forward.x < -0.7f) break;
            yield return null;
        }
        View(CameraFollow.View.Chase);

        // ---- into the car park and reverse into the coned bay
        signals.Set(TurnSignal.Left);
        pilot.LookOver(-1, 1.4f);
        pilot.DriveThrough(IntoCarPark, 13f);
        yield return Until(() => car.Position.z < -6f, 20f);
        signals.Set(TurnSignal.Off);
        yield return Until(() => pilot.Arrived && car.IsStopped, 25f);
        Cue("in the aisle");
        yield return Say("exam_park");
        Label("Reverse parking", "Into the coned bay: guide lines and parking beeps");
        pilot.LookOver(1, 1.2f);
        yield return Wait(1.2f);
        pilot.ReverseThrough(ReverseIntoBay, 5f);
        yield return Wait(4f);
        View(CameraFollow.View.Driver);           // the reversing camera and the mirror
        yield return Until(() => pilot.Arrived, 35f);
        pilot.Stop();
        yield return Until(() => car.IsStopped, 5f);
        NoLabel();
        CarInput.ScriptHandbrake = true;
        Cue("handbrake");
        yield return Until(() => runner.IsFinished, 12f);
        pilot.Off();
        Cue(runner.IsFinished ? $"RESULT\t{(runner.Report != null && runner.Report.Decision.Passed ? "PASSED" : "FAILED")} minor {runner.MinorCount} serious {runner.SeriousCount}" : "RESULT\tnot finished");
        yield return Say("exam_pass");
        yield return Wait(9f);
    }

    float angleUntil;

    IEnumerator Views()
    {
        yield return Say("exam_views");
        Label("Camera views", "Chase · driver's seat with mirrors · front");
        yield return Wait(3f);
        View(CameraFollow.View.Driver);
        yield return Wait(7f);
        View(CameraFollow.View.Front);
        yield return Wait(4f);
        View(CameraFollow.View.Chase);
        NoLabel();
    }
}
