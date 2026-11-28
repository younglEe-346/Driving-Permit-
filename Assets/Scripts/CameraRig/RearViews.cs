using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Two small extra views of what is behind you:
///   Reverse camera - appears in the middle of the screen while you reverse (any view), with
///                    coloured guide lines and parking-sensor beeps that speed up as you get close;
///   Mirror         - a rear-view mirror strip at the top of the screen in the driver's seat.
/// Each one is a cheap camera (no shadows, no post-processing, small texture) that only renders
/// while its picture is on screen.
/// </summary>
public class RearViews : MonoBehaviour
{
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] Rigidbody body;
    [SerializeField] GraphicsQuality graphics;
    [Header("Reverse camera")]
    [SerializeField] GameObject reversePanel;
    [SerializeField] RawImage reverseImage;
    [SerializeField] TMPro.TextMeshProUGUI distanceLabel;
    [SerializeField] Graphic[] guideLines;
    [Tooltip("Keep the reverse picture this long after you stop reversing.")]
    [SerializeField] float reverseLinger = 1.5f;
    [Header("Mirror")]
    [SerializeField] GameObject mirrorPanel;
    [SerializeField] RawImage mirrorImage;
    [Tooltip("The fault message card: moved below the mirror while the mirror shows.")]
    [SerializeField] RectTransform toastCard;
    [Header("Parking sensor")]
    [SerializeField] AudioSource beeper;
    [SerializeField] float sensorRange = 2.5f;

    Camera reverseCam, mirrorCam;
    RenderTexture reverseRt, mirrorRt;
    float rearZ = -2.2f, halfWidth = 0.9f, roofY = 1.4f;
    float reverseTimer, beepTimer;
    Vector2 toastHome;
    bool toastMoved;
    VehicleSwitcher.Kit measuredFor;

    /// <summary>Distance to the nearest thing behind the vehicle (m), or -1 when clear.</summary>
    public float RearDistance { get; private set; } = -1f;
    public bool ReverseShown => reversePanel != null && reversePanel.activeSelf;
    public bool MirrorShown => mirrorPanel != null && mirrorPanel.activeSelf;
    /// <summary>Force the reverse camera on (tests and the self-test tour).</summary>
    public bool ForceReverse { get; set; }

    void Awake()
    {
        bool ok = Guard.Assigned(this, switcher, nameof(switcher)) & Guard.Assigned(this, cameraFollow, nameof(cameraFollow))
                & Guard.Assigned(this, body, nameof(body));
        if (!ok) { enabled = false; return; }
        reverseCam = MakeCamera("Reverse camera", 70f);
        mirrorCam = MakeCamera("Mirror camera", 38f);
        if (toastCard != null) toastHome = toastCard.anchoredPosition;
        if (beeper != null && beeper.clip == null) beeper.clip = MakeBeep();
        Show(reversePanel, false);
        Show(mirrorPanel, false);
    }

    void OnDestroy()
    {
        if (reverseRt != null) reverseRt.Release();
        if (mirrorRt != null) mirrorRt.Release();
    }

    static Camera MakeCamera(string camName, float fov)
    {
        var go = new GameObject(camName);
        go.tag = "Untagged";
        var c = go.AddComponent<Camera>();
        c.fieldOfView = fov;
        c.nearClipPlane = 0.05f;
        c.farClipPlane = 120f;
        c.enabled = false;
        c.depth = -10f;   // into its texture before the main view draws
        var data = go.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        data.renderShadows = false;
        data.antialiasing = AntialiasingMode.None;
        data.requiresDepthTexture = false;
        data.requiresColorTexture = false;
        return c;
    }

    static AudioClip MakeBeep()
    {
        const int rate = 44100;
        int n = rate * 70 / 1000;
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Min(1f, i / 200f) * Mathf.Min(1f, (n - i) / 600f);
            data[i] = 0.35f * env * Mathf.Sin(2f * Mathf.PI * 1850f * t);
        }
        var clip = AudioClip.Create("Parking beep", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Sizes from the vehicle's own colliders, in the body's space (car, truck and bike differ a lot).
    void Measure()
    {
        measuredFor = switcher.Current;
        if (measuredFor?.objects == null) return;
        float minZ = 0f, maxX = 0.3f, maxY = 0.8f;
        foreach (GameObject g in measuredFor.objects)
        {
            if (g == null) continue;
            foreach (Collider col in g.GetComponentsInChildren<Collider>())
            {
                if (col.isTrigger || col is WheelCollider) continue;
                Bounds b = col.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 l = body.transform.InverseTransformPoint(corner);
                    minZ = Mathf.Min(minZ, l.z);
                    maxX = Mathf.Max(maxX, Mathf.Abs(l.x));
                    maxY = Mathf.Max(maxY, l.y);
                }
            }
        }
        rearZ = minZ;
        halfWidth = maxX;
        roofY = maxY;
    }

    void LateUpdate()
    {
        if (switcher.Current != measuredFor) Measure();
        VehicleDrive drive = switcher.Drive;
        bool reversing = ForceReverse || (drive != null && drive.IsReversing);
        reverseTimer = reversing ? reverseLinger : reverseTimer - Time.deltaTime;
        bool showReverse = reverseTimer > 0f;
        bool showMirror = cameraFollow.Current == CameraFollow.View.Driver && switcher.Current?.driverEye != null;

        Show(reversePanel, showReverse);
        PlaceReverse(cameraFollow.Current != CameraFollow.View.Chase);
        Show(mirrorPanel, showMirror);
        MoveToast(showMirror);

        reverseCam.enabled = showReverse;
        mirrorCam.enabled = showMirror;
        int scale = graphics != null && graphics.Tier == DrivingPermit.Rules.GraphicsTier.Low ? 2 : 1;
        Transform t = body.transform;
        if (showReverse)
        {
            Prepare(reverseCam, ref reverseRt, reverseImage, 640 / scale, 360 / scale, false);
            Vector3 pos = t.TransformPoint(new Vector3(0f, Mathf.Min(roofY, 1.1f) * 0.75f, rearZ - 0.06f));   // on the tail, outside the body: it must not film its own boot
            reverseCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-t.forward, t.up) * Quaternion.Euler(28f, 0f, 0f));
        }
        if (showMirror)
        {
            Prepare(mirrorCam, ref mirrorRt, mirrorImage, 768 / scale, 192 / scale, true);
            // from just above the back of the roof: the road behind, not the back seats
            Transform eye = switcher.Current.driverEye;
            float h = Mathf.Max(roofY + 0.12f, t.InverseTransformPoint(eye.position).y);
            Vector3 pos = t.TransformPoint(new Vector3(0f, h, rearZ + 0.25f));
            mirrorCam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-t.forward, t.up) * Quaternion.Euler(3f, 0f, 0f));
        }
        Sensor(showReverse && reversing);
    }

    void Prepare(Camera c, ref RenderTexture rt, RawImage image, int w, int h, bool mirrored)
    {
        if (rt == null || rt.width != w)
        {
            if (rt != null) rt.Release();
            rt = new RenderTexture(w, h, 16) { name = c.name };
            c.targetTexture = rt;
            c.aspect = w / (float)h;
        }
        if (image != null)
        {
            image.texture = rt;
            // a mirror shows the world flipped left to right
            image.uvRect = mirrored ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
        }
    }

    void Sensor(bool active)
    {
        RearDistance = -1f;
        if (active)
        {
            Transform t = body.transform;
            Vector3 origin = t.TransformPoint(new Vector3(0f, 0.6f, rearZ + 0.3f));
            var half = new Vector3(halfWidth * 0.9f, 0.3f, 0.05f);
            float best = float.MaxValue;
            foreach (RaycastHit hit in Physics.BoxCastAll(origin, half, -t.forward, t.rotation, sensorRange + 0.3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody == body) continue;
                if (hit.distance <= 0f) continue;
                best = Mathf.Min(best, hit.distance - 0.3f);
            }
            if (best < float.MaxValue) RearDistance = Mathf.Max(0f, best);
        }
        if (distanceLabel != null)
        {
            distanceLabel.text = RearDistance < 0f ? "REAR CAMERA" : $"{RearDistance:0.0} m";
            distanceLabel.color = RearDistance < 0f ? Color.white : RearDistance < 0.5f ? new Color(1f, 0.3f, 0.25f)
                                : RearDistance < 1.2f ? new Color(1f, 0.82f, 0.2f) : new Color(0.4f, 1f, 0.5f);
        }
        if (beeper == null) return;
        if (RearDistance < 0f) { beepTimer = 0f; return; }
        // closer = faster beeps; under 30 cm a steady tone
        float gap = RearDistance < 0.3f ? 0.09f : Mathf.Lerp(0.12f, 0.7f, Mathf.InverseLerp(0.3f, sensorRange, RearDistance));
        beepTimer -= Time.deltaTime;
        if (beepTimer <= 0f)
        {
            beeper.PlayOneShot(beeper.clip);
            beepTimer = gap;
        }
    }

    // In the seat the picture sits low, like a dashboard screen; in the chase view the car is
    // there, so the picture moves up into the sky, under the fault message.
    void PlaceReverse(bool seated)
    {
        if (reversePanel == null) return;
        var rt = (RectTransform)reversePanel.transform;
        Vector2 anchor = seated ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 1f);
        Vector2 pos = seated ? new Vector2(0f, 236f) : new Vector2(0f, -136f);
        if (rt.anchorMin == anchor && rt.anchoredPosition == pos) return;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
    }

    void MoveToast(bool mirror)
    {
        if (toastCard == null || mirror == toastMoved) return;
        toastMoved = mirror;
        RectTransform m = mirrorPanel != null ? (RectTransform)mirrorPanel.transform : null;
        float drop = m != null ? m.sizeDelta.y + 12f : 0f;
        toastCard.anchoredPosition = mirror ? toastHome - new Vector2(0f, drop) : toastHome;
    }

    static void Show(GameObject g, bool on)
    {
        if (g != null && g.activeSelf != on) g.SetActive(on);
    }
}
