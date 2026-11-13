using UnityEngine;

/// <summary>
/// Syllabus test helper: locks the frame rate to 30 or 144 fps (F1 / F2) or frees it (F3)
/// with Application.targetFrameRate, to prove the game is frame-rate proof.
/// </summary>
public class FrameRateSwitcher : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [Tooltip("Frame rate applied at start; 0 = leave the default.")]
    [SerializeField] int startFrameRate;

    public int TargetFrameRate => Application.targetFrameRate;

    void Awake()
    {
        Guard.Assigned(this, session, nameof(session));
        if (startFrameRate > 0) Apply(startFrameRate);
    }

    void OnEnable() => session.FrameRateRequested += Apply;
    void OnDisable() { if (session != null) session.FrameRateRequested -= Apply; }

    public void Apply(int fps)
    {
        QualitySettings.vSyncCount = 0; // vSync would override targetFrameRate
        Application.targetFrameRate = fps > 0 ? fps : -1;
        Debug.Log(fps > 0 ? $"[FrameRate] locked to {fps} fps" : "[FrameRate] unlimited");
    }
}
