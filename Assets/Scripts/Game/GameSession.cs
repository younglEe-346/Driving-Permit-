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
        get => PlayerPrefs.GetInt("dp.lang", 0) == 1;
        set { PlayerPrefs.SetInt("dp.lang", value ? 1 : 0); Changed(); }
    }

    /// <summary>0..1</summary>
    public static float Volume
    {
        get => PlayerPrefs.GetFloat("dp.volume", 0.8f);
        set { PlayerPrefs.SetFloat("dp.volume", Mathf.Clamp01(value)); AudioListener.volume = Volume; Changed(); }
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
        get => PlayerPrefs.GetInt("dp.gfx", 0);
        set { PlayerPrefs.SetInt("dp.gfx", value); Changed(); }
    }

    /// <summary>-1 = off, else a station index.</summary>
    public static int RadioStation
    {
        get => PlayerPrefs.GetInt("dp.radio", -1);
        set { PlayerPrefs.SetInt("dp.radio", value); Changed(); }
    }

    public static bool Rain
    {
        get => !Application.isBatchMode && !Autoplay && PlayerPrefs.GetInt("dp.rain", 0) == 1;
        set { PlayerPrefs.SetInt("dp.rain", value ? 1 : 0); Changed(); }
    }

    /// <summary>Manual gearbox with a clutch (car and truck). Off in automated tests unless forced.</summary>
    public static bool ManualGears
    {
        get => (ForceManualInTests || (!Application.isBatchMode && !Autoplay)) && PlayerPrefs.GetInt("dp.manual", 0) == 1 || ForceManualInTests;
        set { PlayerPrefs.SetInt("dp.manual", value ? 1 : 0); Changed(); }
    }
    public static bool ForceManualInTests;

    /// <summary>Surprise road events: flat tyres, a child running out, the police (on by default).</summary>
    public static bool RoadEvents
    {
        get => PlayerPrefs.GetInt("dp.events", 1) == 1;
        set { PlayerPrefs.SetInt("dp.events", value ? 1 : 0); Changed(); }
    }

    /// <summary>Police and ambulance in free drive. Off by default so free drive is calm (the exam keeps its ambulance).</summary>
    public static bool FreeDriveEmergency
    {
        get => Autoplay || PlayerPrefs.GetInt("dp.freeems", 0) == 1;
        set { PlayerPrefs.SetInt("dp.freeems", value ? 1 : 0); Changed(); }
    }

    public static bool Voice
    {
        get => PlayerPrefs.GetInt("dp.voice", 1) == 1;
        set { PlayerPrefs.SetInt("dp.voice", value ? 1 : 0); Changed(); }
    }

    static void Changed()
    {
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    /// <summary>English or French text, by the language setting.</summary>
    public static string T(string en, string fr) => French ? fr : en;
}
