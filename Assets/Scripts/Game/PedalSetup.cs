using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Steering-wheel pedals. Wheels show up as a generic joystick whose pedal axes differ from one
/// model to the next, so the player teaches the game once (Settings > Wheel pedals): press the
/// throttle, then the brake, then the clutch (or wait to skip it). The axis that moved most is
/// saved with its rest and pressed values, and read every frame into
/// <see cref="CarInput.PedalThrottle"/>, <see cref="CarInput.PedalBrake"/> and
/// <see cref="CarInput.PedalClutch"/>. Not tested on a real wheel (none here).
/// </summary>
public class PedalSetup : MonoBehaviour
{
    public static PedalSetup Instance { get; private set; }

    static readonly string[] Names = { "throttle", "brake", "clutch" };
    readonly string[] paths = new string[3];
    readonly float[] rest = new float[3], full = new float[3];
    readonly AxisControl[] controls = new AxisControl[3];

    int step = -1;
    float stepTime, heldFor;
    float[] baseline;
    AxisControl[] axes;

    public bool Calibrating => step >= 0;
    public static bool Configured => PlayerPrefs.HasKey("dp.pedal.throttle.path");

    void Awake()
    {
        Instance = this;
        for (int i = 0; i < 3; i++)
        {
            paths[i] = PlayerPrefs.GetString($"dp.pedal.{Names[i]}.path", "");
            rest[i] = PlayerPrefs.GetFloat($"dp.pedal.{Names[i]}.rest", 0f);
            full[i] = PlayerPrefs.GetFloat($"dp.pedal.{Names[i]}.full", 1f);
        }
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        CarInput.PedalThrottle = CarInput.PedalBrake = CarInput.PedalClutch = -1f;
    }

    public void Calibrate()
    {
        Joystick j = Joystick.current;
        if (j == null)
        {
            DriverHud.Hint(GameSession.T("No steering wheel found. Plug it in, then try again", "Aucun volant trouvé. Branchez-le puis réessayez"), 4f);
            return;
        }
        var list = new System.Collections.Generic.List<AxisControl>();
        foreach (InputControl c in j.allControls)
            if (c is AxisControl a && !(c is ButtonControl) && !c.synthetic) list.Add(a);
        axes = list.ToArray();
        StartStep(0);
    }

    void StartStep(int s)
    {
        step = s;
        stepTime = 0f;
        heldFor = 0f;
        baseline = new float[axes.Length];
        for (int i = 0; i < axes.Length; i++) baseline[i] = axes[i].ReadValue();
        string what = s == 0 ? GameSession.T("THROTTLE", "ACCÉLÉRATEUR") : s == 1 ? GameSession.T("BRAKE", "FREIN") : GameSession.T("CLUTCH (or wait to skip)", "EMBRAYAGE (ou attendez pour passer)");
        DriverHud.Hint(GameSession.T("Wheel pedals: press the ", "Pédalier : appuyez à fond sur ") + what + GameSession.T(" fully and hold", ""), 10f);
    }

    void Update()
    {
        if (step >= 0) { Calibration(); return; }
        Joystick j = Joystick.current;
        CarInput.PedalThrottle = Read(j, 0);
        CarInput.PedalBrake = Read(j, 1);
        CarInput.PedalClutch = Read(j, 2);
    }

    float Read(Joystick j, int i)
    {
        if (j == null || string.IsNullOrEmpty(paths[i])) return -1f;
        if (controls[i] == null || controls[i].device != j) controls[i] = j.TryGetChildControl<AxisControl>(paths[i]);
        if (controls[i] == null || Mathf.Approximately(rest[i], full[i])) return -1f;
        return Mathf.Clamp01(Mathf.InverseLerp(rest[i], full[i], controls[i].ReadValue()));
    }

    void Calibration()
    {
        stepTime += Time.unscaledDeltaTime;
        int best = -1;
        float bestMove = 0f;
        for (int i = 0; i < axes.Length; i++)
        {
            float move = Mathf.Abs(axes[i].ReadValue() - baseline[i]);
            if (move > bestMove) { bestMove = move; best = i; }
        }
        heldFor = bestMove > 0.5f ? heldFor + Time.unscaledDeltaTime : 0f;
        if (heldFor > 0.5f && best >= 0)
        {
            string path = axes[best].path.Substring(axes[best].device.path.Length + 1);
            Save(step, path, baseline[best], axes[best].ReadValue());
            Next();
        }
        else if (stepTime > 10f) { if (step == 2) Save(2, "", 0f, 1f); Next(); }
    }

    void Save(int i, string path, float r, float f)
    {
        paths[i] = path; rest[i] = r; full[i] = f; controls[i] = null;
        PlayerPrefs.SetString($"dp.pedal.{Names[i]}.path", path);
        PlayerPrefs.SetFloat($"dp.pedal.{Names[i]}.rest", r);
        PlayerPrefs.SetFloat($"dp.pedal.{Names[i]}.full", f);
        PlayerPrefs.Save();
    }

    void Next()
    {
        if (step < 2) { StartStep(step + 1); return; }
        step = -1;
        DriverHud.Hint(GameSession.T("Pedals ready", "Pédalier prêt"), 3f);
    }

    public static void Clear()
    {
        foreach (string n in Names) { PlayerPrefs.DeleteKey($"dp.pedal.{n}.path"); PlayerPrefs.DeleteKey($"dp.pedal.{n}.rest"); PlayerPrefs.DeleteKey($"dp.pedal.{n}.full"); }
        PlayerPrefs.Save();
        if (Instance != null) for (int i = 0; i < 3; i++) Instance.paths[i] = "";
    }
}
