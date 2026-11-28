using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Round 4: driver habits and road events.
///   * seatbelt, start check, shoulder check, headlights after dark (DriverChecks);
///   * the driver panel and hint line (DriverHud).
/// </summary>
public static partial class TownBuilder
{
    static void BuildRound4(GameObject gameGo, RectTransform canvasRt, CarRig car, ExamRig exam, WorldRig world)
    {
        var hudPanel = gameGo.AddComponent<DriverHud>();
        Set(hudPanel, "canvasRoot", canvasRt);
        Set(hudPanel, "font", HudStyle.SemiBold);
        Set(hudPanel, "panelSprite", HudStyle.PanelSprite);

        var checks = gameGo.AddComponent<DriverChecks>();
        Set(checks, "runner", exam.Runner);
        Set(checks, "input", car.Input);
        Set(checks, "car", car.State);
        Set(checks, "sensor", car.Sensor);
        Set(checks, "headlights", car.Lights);
        Set(checks, "signals", car.Signals);
        Set(checks, "dayNight", world.DayNight);
        Set(checks, "cameraFollow", Camera.main.GetComponent<CameraFollow>());
    }
}
