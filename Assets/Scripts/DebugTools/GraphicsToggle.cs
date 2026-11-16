using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// F9: switches between HIGH graphics (bloom and tonemapping, soft sun shadows, fog) and LOW
/// graphics for weak PCs (no post-processing, no shadows, no fog). Starts on HIGH.
/// </summary>
public class GraphicsToggle : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] Camera mainCamera;
    [SerializeField] Light sun;
    [SerializeField] bool startHigh = true;

    UniversalAdditionalCameraData cameraData;

    public bool IsHigh { get; private set; }
    public event Action<bool> Changed;

    void Awake()
    {
        bool ok = Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, mainCamera, nameof(mainCamera))
                & Guard.Assigned(this, sun, nameof(sun));
        if (!ok) return;
        cameraData = mainCamera.GetUniversalAdditionalCameraData();
    }

    void OnEnable() { if (session != null) session.GraphicsTogglePressed += Toggle; }
    void OnDisable() { if (session != null) session.GraphicsTogglePressed -= Toggle; }
    void Start() => Set(startHigh);

    public void Toggle() => Set(!IsHigh);

    public void Set(bool high)
    {
        IsHigh = high;
        if (cameraData != null) cameraData.renderPostProcessing = high;
        sun.shadows = high ? LightShadows.Soft : LightShadows.None;
        RenderSettings.fog = high;
        Changed?.Invoke(high);
        Debug.Log("[Graphics] " + (high ? "HIGH (bloom, shadows, fog)" : "LOW (fast)"));
    }
}
