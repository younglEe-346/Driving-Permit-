using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// A small top-down camera that follows the car and turns with it (heading-up, like a satnav),
/// rendered into a 256 px texture shown in the HUD. It zooms out a little with speed.
/// Cheap: low resolution, no shadows, no post-processing, and it can render every other frame
/// (<see cref="renderEveryOtherFrame"/>, on in Low graphics).
/// </summary>
public class Minimap : MonoBehaviour
{
    [SerializeField] Camera mapCamera;
    [SerializeField] CarState car;
    [SerializeField] RawImage image;
    [Tooltip("Optional: when graphics are Low the map renders every other frame.")]
    [SerializeField] GraphicsQuality graphics;
    [SerializeField] int textureSize = 256;
    [SerializeField] float height = 120f;
    [Tooltip("Half the map height in metres when stopped, and at 90 km/h.")]
    [SerializeField] Vector2 zoomMetres = new Vector2(40f, 70f);
    [Tooltip("Turn the map with the car (true) or keep north up (false).")]
    [SerializeField] bool headingUp = true;
    [Tooltip("Show the car this far below the centre (0..1 of the half-height) so you see more ahead.")]
    [SerializeField, Range(0f, 0.6f)] float lookAhead = 0.35f;
    [SerializeField] bool renderEveryOtherFrame;

    RenderTexture texture;
    float size;

    void Awake()
    {
        bool ok = Guard.Assigned(this, mapCamera, nameof(mapCamera))
                & Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, image, nameof(image));
        if (!ok) { enabled = false; return; }

        texture = new RenderTexture(textureSize, textureSize, 16) { name = "Minimap", antiAliasing = 1 };
        mapCamera.targetTexture = texture;
        mapCamera.orthographic = true;
        image.texture = texture;
        if (mapCamera.TryGetComponent(out UniversalAdditionalCameraData data))
        {
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }
        size = zoomMetres.x;
    }

    void OnDestroy()
    {
        if (mapCamera != null) mapCamera.targetTexture = null;
        if (texture != null) texture.Release();
    }

    void LateUpdate()
    {
        float kmh = car.SpeedKmh;
        float target = Mathf.Lerp(zoomMetres.x, zoomMetres.y, Mathf.Clamp01(kmh / 90f));
        size = Mathf.Lerp(size, target, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
        mapCamera.orthographicSize = size;

        Vector3 fwd = car.Forward;
        fwd.y = 0f;
        float yaw = headingUp && fwd.sqrMagnitude > 0.01f ? Quaternion.LookRotation(fwd).eulerAngles.y : 0f;
        Quaternion rot = Quaternion.Euler(90f, yaw, 0f);
        Vector3 ahead = rot * Vector3.up * (size * lookAhead);   // screen "up" on the map, in the world
        Vector3 p = car.Position + new Vector3(ahead.x, 0f, ahead.z);
        mapCamera.transform.SetPositionAndRotation(new Vector3(p.x, height, p.z), rot);

        bool skip = (renderEveryOtherFrame || (graphics != null && graphics.Tier == DrivingPermit.Rules.GraphicsTier.Low)) && (Time.frameCount & 1) == 1;
        mapCamera.enabled = !skip;
    }
}
