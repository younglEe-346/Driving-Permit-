using System;

/// <summary>
/// Demo video mode: the Editor is started with <c>-demoChapter &lt;name&gt;</c> (see
/// Editor/DemoRecording) and <see cref="DemoDirector"/> plays that chapter of the demo video while
/// Unity Recorder films it. Without the argument this does nothing (normal game, tests, builds).
/// </summary>
public static class DemoMode
{
    static string chapter;

    /// <summary>The chapter being filmed, or "" when not filming.</summary>
    public static string Chapter => chapter ??= Arg("-demoChapter") ?? "";

    public static bool On => Chapter.Length > 0;

    /// <summary>Set by the director when the chapter is over: the recorder stops and the Editor quits.</summary>
    public static bool Finished;

    /// <summary>Folder for the takes and the timeline files.</summary>
    public static string OutDir => Arg("-demoOut") ?? "DemoTakes";

    // Settings while filming: the player's saved settings are neither read nor changed.
    public static bool French, Rain, Manual, RoadEvents, Emergency;
    /// <summary>The testing-point chapters: only the classic exam rules (no belt, start or shoulder checks).</summary>
    public static bool Classic;
    public static int Graphics = 3, Radio = -1;

    public static string Arg(string name)
    {
        string[] a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }
}
