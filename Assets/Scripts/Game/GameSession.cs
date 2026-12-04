using System;
using UnityEngine;

/// <summary>
/// What the player chose in the menu, kept across scene reloads (static), and the saved settings
/// (PlayerPrefs). The Town scene reads it when it starts.
/// </summary>
public static class GameSession
{
    public enum Mode { Exam, FreeDrive, Mission }

    public static Mode Current = Mode.Exam;
    public static int MissionIndex;
    /// <summary>Show the main menu when the scene starts (true on the very first start).</summary>
    public static bool ShowMainMenu = true;

    /// <summary>Started with -autoplay: the self-test tour drives, no menu, clear weather.</summary>
    public static bool Autoplay => autoplay ??= Array.IndexOf(Environment.GetCommandLineArgs(), "-autoplay") >= 0;
    static bool? autoplay;

    /// <summary>No menu in batch mode (tests) or during the self-test tour.</summary>
    public static bool MenuAllowed => !Application.isBatchMode && !Autoplay;

    // ---- settings (saved)
    public static event Action SettingsChanged;

    public static bool French
    {
        get => DemoMode.On ? DemoMode.French : PlayerPrefs.GetInt("dp.lang", 0) == 1;
        set { if (DemoMode.On) DemoMode.French = value; else PlayerPrefs.SetInt("dp.lang", value ? 1 : 0); Changed(); }
    }

    /// <summary>0..1</summary>
    public static float Volume
    {
        get => DemoMode.On ? 1f : PlayerPrefs.GetFloat("dp.volume", 0.8f);
        set { if (!DemoMode.On) PlayerPrefs.SetFloat("dp.volume", Mathf.Clamp01(value)); AudioListener.volume = Volume; Changed(); }
    }

    /// <summary>Free-look speed multiplier: 0.6, 1 or 1.6.</summary>
    public static float LookSpeed
    {
        get => PlayerPrefs.GetFloat("dp.look", 1f);
        set { PlayerPrefs.SetFloat("dp.look", value); Changed(); }
    }

    /// <summary>0 = auto, 1 low, 2 medium, 3 high.</summary>
    public static int GraphicsChoice
    {
        get => DemoMode.On ? DemoMode.Graphics : PlayerPrefs.GetInt("dp.gfx", 0);
        set { if (DemoMode.On) DemoMode.Graphics = value; else PlayerPrefs.SetInt("dp.gfx", value); Changed(); }
    }

    /// <summary>-1 = off, else a station index.</summary>
    public static int RadioStation
    {
        get => DemoMode.On ? DemoMode.Radio : PlayerPrefs.GetInt("dp.radio", -1);
        set { if (DemoMode.On) DemoMode.Radio = value; else PlayerPrefs.SetInt("dp.radio", value); Changed(); }
    }

    public static bool Rain
    {
        get => DemoMode.On ? DemoMode.Rain : !Application.isBatchMode && !Autoplay && PlayerPrefs.GetInt("dp.rain", 0) == 1;
        set { if (DemoMode.On) DemoMode.Rain = value; else PlayerPrefs.SetInt("dp.rain", value ? 1 : 0); Changed(); }
    }

    /// <summary>Manual gearbox with a clutch (car and truck). Off in automated tests unless forced.</summary>
    public static bool ManualGears
    {
        get => DemoMode.On ? DemoMode.Manual : (ForceManualInTests || (!Application.isBatchMode && !Autoplay)) && PlayerPrefs.GetInt("dp.manual", 0) == 1 || ForceManualInTests;
        set { if (DemoMode.On) DemoMode.Manual = value; else PlayerPrefs.SetInt("dp.manual", value ? 1 : 0); Changed(); }
    }
    public static bool ForceManualInTests;

    /// <summary>Surprise road events: flat tyres, a child running out, the police (on by default).</summary>
    public static bool RoadEvents
    {
        get => DemoMode.On ? DemoMode.RoadEvents : PlayerPrefs.GetInt("dp.events", 1) == 1;
        set { if (DemoMode.On) DemoMode.RoadEvents = value; else PlayerPrefs.SetInt("dp.events", value ? 1 : 0); Changed(); }
    }

    /// <summary>Police and ambulance in free drive. Off by default so free drive is calm (the exam keeps its ambulance).</summary>
    public static bool FreeDriveEmergency
    {
        get => DemoMode.On ? DemoMode.Emergency : Autoplay || PlayerPrefs.GetInt("dp.freeems", 0) == 1;
        set { if (DemoMode.On) DemoMode.Emergency = value; else PlayerPrefs.SetInt("dp.freeems", value ? 1 : 0); Changed(); }
    }

    public static bool Voice
    {
        get => DemoMode.On || PlayerPrefs.GetInt("dp.voice", 1) == 1;
        set { if (!DemoMode.On) PlayerPrefs.SetInt("dp.voice", value ? 1 : 0); Changed(); }
    }

    static void Changed()
    {
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    /// <summary>English or French text, by the language setting.</summary>
    public static string T(string en, string fr) => French ? fr : en;
}
