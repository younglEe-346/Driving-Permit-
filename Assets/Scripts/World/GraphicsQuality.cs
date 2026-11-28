using System;
using DrivingPermit.Rules;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using GraphicsTier = DrivingPermit.Rules.GraphicsTier;

/// <summary>
/// Low / Medium / High graphics, picked automatically so the game runs on any computer.
/// <list type="bullet">
/// <item>At start the hardware picks a tier (<see cref="GraphicsTierPicker"/>).</item>
/// <item>While playing, real frame times move it down (or, with lots of headroom, up) one tier at a
/// time (<see cref="FrameRateGovernor"/>). Once a tier was too slow, auto never goes back to it.</item>
/// <item>Each tier is a quality level in Project Settings with its own URP asset (render scale, shadows,
/// HDR, lights, ambient occlusion). This script adds what lives on the scene: anti-aliasing,
/// post-processing, sun shadow type, bloom quality, fog and view distance.</item>
/// <item>F9 cycles AUTO, LOW, MEDIUM, HIGH. The command line <c>-graphics low|medium|high|auto</c> forces one.</item>
/// </list>
/// Batch mode (tests, screenshots) has no real frame rate: it starts on High, auto off.
/// </summary>
public class GraphicsQuality : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] Camera mainCamera;
    [SerializeField] Light sun;
    [Tooltip("The global post-processing volume (bloom quality follows the tier).")]
    [SerializeField] Volume volume;
    [Tooltip("Quality level names in Project Settings > Quality, for Low, Medium, High.")]
    [SerializeField] string[] levelNames = { "Low", "Medium", "High" };
    [Tooltip("Fog end per tier (m); the fog starts at a quarter of it.")]
    [SerializeField] float[] fogEnd = { 320f, 480f, 560f };
    [Tooltip("Camera far plane per tier (m): just past the fog end, nothing hidden is drawn.")]
    [SerializeField] float[] farClip = { 360f, 520f, 620f };
    [SerializeField] float downFps = 40f;
    [SerializeField] float upFps = 100f;

    public GraphicsTier Tier { get; private set; } = GraphicsTier.High;
    public bool Auto { get; private set; }
    /// <summary>What the hardware check picked, and why.</summary>
    public GraphicsTier Detected { get; private set; }
    public string DetectedReason { get; private set; } = "";
    /// <summary>Why the current tier was chosen.</summary>
    public string Reason { get; private set; } = "";
    public float AverageFps => governor != null ? governor.AverageFps : 0f;
    /// <summary>Test hook: when above 0, the governor sees this frame time instead of the real one.</summary>
    public float SimulatedFrameSeconds { get; set; }
    public event Action<GraphicsTier> Changed;

    FrameRateGovernor governor;
    GraphicsTier autoCeiling = GraphicsTier.High;
    UniversalAdditionalCameraData cameraData;
    Bloom bloom;
    bool started;

    void Awake()
    {
        bool ok = Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, mainCamera, nameof(mainCamera))
                & Guard.Assigned(this, sun, nameof(sun));
        if (!ok) { enabled = false; return; }
        cameraData = mainCamera.GetUniversalAdditionalCameraData();
        if (volume != null && volume.profile != null) volume.profile.TryGet(out bloom);
        governor = new FrameRateGovernor(downFps, upFps);
    }

    void OnEnable() { if (session != null) session.GraphicsTogglePressed += Cycle; }
    void OnDisable() { if (session != null) session.GraphicsTogglePressed -= Cycle; }

    void Start()
    {
        if (started) return;
        started = true;
        Detected = GraphicsTierPicker.Pick(Probe(), out string why);
        DetectedReason = why;
        Debug.Log($"[Graphics] {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, " +
                  $"{SystemInfo.processorCount} threads, {SystemInfo.systemMemorySize} MB RAM: {Detected} ({why})");

        if (TryCommandLine(out GraphicsTier forced, out bool auto) && !auto) Set(forced, "command line");
        else if (Application.isBatchMode && !auto) Set(GraphicsTier.High, "batch mode");
        else SetAuto();
    }

    /// <summary>F9: AUTO, LOW, MEDIUM, HIGH, AUTO...</summary>
    /// <summary>Menu setting: 0 auto, 1 low, 2 medium, 3 high.</summary>
    public void Choose(int choice)
    {
        if (choice <= 0) SetAuto();
        else Set(choice == 1 ? GraphicsTier.Low : choice == 2 ? GraphicsTier.Medium : GraphicsTier.High, "menu");
    }

    public void Cycle()
    {
        if (Auto) Set(GraphicsTier.Low, "F9");
        else if (Tier == GraphicsTier.High) SetAuto();
        else Set(Tier + 1, "F9");
    }

    /// <summary>A fixed tier; the frame rate no longer changes it.</summary>
    public void Set(GraphicsTier tier, string why = "manual")
    {
        Auto = false;
        Apply(tier, why);
    }

    /// <summary>Back to automatic: the hardware's tier, then the frame rate decides.</summary>
    public void SetAuto()
    {
        Auto = true;
        autoCeiling = GraphicsTier.High;
        Apply(Detected, DetectedReason);
    }

    void Update()
    {
        float dt = SimulatedFrameSeconds > 0f ? SimulatedFrameSeconds : Time.unscaledDeltaTime;
        int step = governor.Step(dt, Application.targetFrameRate);
        if (!Auto || step == 0) return;
        if (step < 0 && Tier > GraphicsTier.Low)
        {
            autoCeiling = Tier - 1;
            Apply(Tier - 1, $"{governor.AverageFps:0} fps was too slow");
        }
        else if (step > 0 && Tier < autoCeiling)
        {
            Apply(Tier + 1, $"{governor.AverageFps:0} fps leaves room");
        }
    }

    void Apply(GraphicsTier tier, string why)
    {
        Tier = tier;
        Reason = why;
        int i = (int)tier;

        int level = Array.IndexOf(QualitySettings.names, levelNames[i]);
        if (level >= 0 && QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);

        if (cameraData != null)
        {
            cameraData.renderPostProcessing = tier != GraphicsTier.Low;
            cameraData.antialiasing = tier == GraphicsTier.Low ? AntialiasingMode.None
                                    : tier == GraphicsTier.Medium ? AntialiasingMode.FastApproximateAntialiasing
                                    : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            cameraData.antialiasingQuality = AntialiasingQuality.High;
        }
        sun.shadows = tier == GraphicsTier.Low ? LightShadows.Hard : LightShadows.Soft;
        if (bloom != null)
        {
            bloom.highQualityFiltering.Override(tier == GraphicsTier.High);
            bloom.downscale.Override(tier == GraphicsTier.High ? BloomDownscaleMode.Half : BloomDownscaleMode.Quarter);
        }
        RenderSettings.fog = true;
        RenderSettings.fogEndDistance = fogEnd[i];
        RenderSettings.fogStartDistance = fogEnd[i] * 0.25f;
        mainCamera.farClipPlane = farClip[i];

        governor.Changed();
        Changed?.Invoke(tier);
        Debug.Log($"[Graphics] {tier.ToString().ToUpperInvariant()}{(Auto ? " (auto)" : "")}: {why}");
    }

    static HardwareInfo Probe() => new HardwareInfo
    {
        GpuName = SystemInfo.graphicsDeviceName,
        VramMB = SystemInfo.graphicsMemorySize,
        RamMB = SystemInfo.systemMemorySize,
        Cores = SystemInfo.processorCount,
        ShaderLevel = SystemInfo.graphicsShaderLevel,
        ScreenWidth = Screen.currentResolution.width,
        ScreenHeight = Screen.currentResolution.height,
        NoGpu = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null,
    };

    static bool TryCommandLine(out GraphicsTier tier, out bool auto)
    {
        tier = GraphicsTier.High;
        auto = false;
        string[] args = Environment.GetCommandLineArgs();
        for (int a = 0; a + 1 < args.Length; a++)
        {
            if (!string.Equals(args[a], "-graphics", StringComparison.OrdinalIgnoreCase)) continue;
            string v = args[a + 1].ToLowerInvariant();
            if (v == "auto") { auto = true; return true; }
            if (Enum.TryParse(v, true, out tier) && Enum.IsDefined(typeof(GraphicsTier), tier)) return true;
        }
        return false;
    }
}
