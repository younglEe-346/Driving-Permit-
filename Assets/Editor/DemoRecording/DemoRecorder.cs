#if DP_RECORDER
using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Films one chapter of the demo video with Unity Recorder (only compiled when the
/// com.unity.recorder package is installed). Start a normal (windowed) Editor with
/// <c>-executeMethod DemoRecorder.Run -demoChapter &lt;name&gt; -demoOut &lt;folder&gt;</c>:
/// it opens the Town, enters Play, records 1920x1080 at a constant 60 fps with the game audio,
/// stops when <see cref="DemoMode.Finished"/> is set, and quits.
/// </summary>
[InitializeOnLoad]
static class DemoRecorder
{
    const string Flag = "dp.demo.recording";
    const float MaxMinutes = 12f;
    static RecorderController controller;
    static double startedAt;

    static DemoRecorder()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        if (!DemoMode.On) { Debug.LogError("[DemoRecorder] no -demoChapter"); EditorApplication.Exit(2); return; }
        EditorSceneManager.OpenScene("Assets/Scenes/Town.unity");
        SessionState.SetBool(Flag, true);
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (!SessionState.GetBool(Flag, false)) return;
        if (state == PlayModeStateChange.EnteredPlayMode) Begin();
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            SessionState.EraseBool(Flag);
            EditorApplication.Exit(0);
        }
    }

    static void Begin()
    {
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movie.name = "Demo " + DemoMode.Chapter;
        movie.Enabled = true;
        movie.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
        };
        movie.CaptureAlpha = false;
        movie.CaptureAudio = true;
        movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
        Directory.CreateDirectory(DemoMode.OutDir);
        movie.OutputFile = Path.GetFullPath(Path.Combine(DemoMode.OutDir, DemoMode.Chapter)).Replace('\\', '/');
        settings.AddRecorderSettings(movie);
        settings.SetRecordModeToManual();
        settings.FrameRatePlayback = FrameRatePlayback.Constant;
        // testing point 8 is filmed twice, at 30 and at 144 fps (chapters fps30 / fps144)
        float fps = 60f;
        if (DemoMode.Chapter.StartsWith("fps") && float.TryParse(DemoMode.Chapter.Substring(3), out float f) && f > 0f) fps = f;
        settings.FrameRate = fps;
        settings.CapFrameRate = false;
        controller = new RecorderController(settings);
        controller.PrepareRecording();
        controller.StartRecording();
        startedAt = EditorApplication.timeSinceStartup;
        Debug.Log("[DemoRecorder] recording " + movie.OutputFile);
    }

    static void Tick()
    {
        if (controller == null || !EditorApplication.isPlaying) return;
        bool timeUp = EditorApplication.timeSinceStartup - startedAt > MaxMinutes * 60f;
        if (!DemoMode.Finished && !timeUp) return;
        if (timeUp) Debug.LogError("[DemoRecorder] time limit reached");
        controller.StopRecording();
        controller = null;
        Debug.Log("[DemoRecorder] stopped");
        EditorApplication.ExitPlaymode();
    }
}
#endif
