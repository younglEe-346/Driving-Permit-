using System;
using UnityEngine;

/// <summary>
/// The player's camera, with three views (Tab cycles them):
///   Chase  - third person behind the vehicle (yaw only, smoothed);
///   Driver - first person from the driver's eye, inside the cockpit;
///   Front  - on the bonnet / nose, looking ahead.
/// Driver and Front are rigidly attached to anchors the current vehicle provides, so the cockpit
/// never shakes against the camera; only the horizon is softened (pitch and roll are damped).
/// Free look: hold the right mouse button and move the mouse (or push the gamepad right stick)
/// to look around; the view drifts back to the front after a short idle time.
/// The chase view widens a little with speed, so going fast feels fast.
/// All smoothing is exponential, which gives the same result at 30 and 144 fps.
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    public enum View { Chase, Driver, Front }

    [SerializeField] Transform target;
    [SerializeField] SessionInput session;
    [Header("Chase")]
    [SerializeField] Vector3 offset = new Vector3(0f, 3.5f, -7f);
    [SerializeField] float lookHeight = 1f;
    [SerializeField] float positionSmooth = 6f;
    [SerializeField] float rotationSmooth = 4f;
    [SerializeField] float chaseFov = 60f;
    [Tooltip("Chase view rolls with a leaning vehicle by this share of its lean (motorcycle).")]
    [SerializeField, Range(0f, 1f)] float chaseLeanFollow = 0.3f;
    [Header("Driver / Front")]
    [SerializeField] float driverFov = 68f;
    [SerializeField] float frontFov = 64f;
    [Tooltip("Near clip inside the cockpit: the steering wheel is 0.4 m from the eye.")]
    [SerializeField] float cockpitNear = 0.04f;
    [Tooltip("How fast the view follows the body's pitch and roll (bumps, braking dive).")]
    [SerializeField] float horizonSmooth = 10f;
    [Tooltip("The driver glances into the turn: degrees of head yaw per degree/second of turning.")]
    [SerializeField] float lookIntoTurn = 0.12f;
    [SerializeField] float maxLookIntoTurn = 12f;
    [Header("Free look")]
    [Tooltip("Degrees per pixel of mouse movement (right button held).")]
    [SerializeField] float mouseSensitivity = 0.18f;
    [Tooltip("Degrees per second at full right-stick deflection.")]
    [SerializeField] float stickRate = 140f;
    [SerializeField] float cockpitMaxYaw = 120f;
    [SerializeField] float cockpitMaxPitch = 60f;
    [Tooltip("Chase view: how far the camera may swing up (look down) and down (look up).")]
    [SerializeField] float chaseMaxDown = 35f, chaseMaxUp = 12f;
    [Tooltip("Seconds without look input before the view drifts back to the front.")]
    [SerializeField] float lookReturnDelay = 1.5f;
    [SerializeField] float lookReturnRate = 3f;
    [Header("Speed feel (chase view)")]
    [SerializeField] float speedFovFrom = 30f, speedFovTo = 120f;
    [SerializeField] float speedFovExtra = 10f;

    Camera cam;
    Rigidbody targetBody;
    Transform driverAnchor, frontAnchor;
    float rollFollow = 1f;
    float chaseNear;
    View view = View.Chase;
    Quaternion smoothedTilt = Quaternion.identity;
    Quaternion chaseLook = Quaternion.identity;
    float headYaw, chaseRoll;
    float lookYaw, lookPitch, lookIdle, fovNow;
    bool cursorLocked;
    VehicleDrive leaner;

    public View Current => view;
    /// <summary>Free-look angles now (degrees; pitch positive = looking up).</summary>
    public Vector2 Look => new Vector2(lookYaw, lookPitch);
    /// <summary>Set the free look directly (tests and the self-test tour).</summary>
    public void SetLook(float yaw, float pitch) { lookYaw = yaw; lookPitch = pitch; lookIdle = 0f; ClampLook(); }
    public Camera Camera => cam;
    /// <summary>Raised after the view changes (also when a new vehicle brings new anchors).</summary>
    public event Action<View> ViewChanged;

    void Awake()
    {
        Init();
        if (!Guard.Assigned(this, target, nameof(target))) { enabled = false; return; }
    }

    // Also called from SetAnchors: the VehicleSwitcher's Awake may run before this one.
    void Init()
    {
        if (cam != null) return;
        cam = GetComponent<Camera>();
        chaseNear = cam.nearClipPlane;
        if (target != null) targetBody = target.GetComponent<Rigidbody>();
    }

    void OnEnable() { if (session != null) session.CameraPressed += NextView; }
    void OnDisable() { if (session != null) session.CameraPressed -= NextView; }

    /// <summary>The vehicle now driven (the chase view rolls with its lean).</summary>
    public void SetVehicle(VehicleDrive drive) => leaner = drive;

    /// <summary>A bigger or smaller vehicle: move the chase camera further back / closer.</summary>
    public void SetView(Vector3 newOffset, float newLookHeight)
    {
        offset = newOffset;
        lookHeight = newLookHeight;
    }

    /// <summary>The current vehicle's eye points. rollFollow: 1 = the view rolls with the body
    /// (car, truck), less = keeps the horizon level (a leaning motorcycle).</summary>
    public void SetAnchors(Transform driver, Transform front, float roll, float fov = 68f)
    {
        driverFov = fov;
        driverAnchor = driver;
        frontAnchor = front;
        rollFollow = Mathf.Clamp01(roll);
        Apply(view, snap: true);
    }

    public void NextView() => Select((View)(((int)view + 1) % 3));

    public void Select(View v)
    {
        if (v != View.Chase && AnchorFor(v) == null) v = View.Chase;   // a vehicle without that view
        Apply(v, snap: true);
    }

    Transform AnchorFor(View v) => v == View.Driver ? driverAnchor : v == View.Front ? frontAnchor : null;

    void Apply(View v, bool snap)
    {
        Init();
        if (v != View.Chase && AnchorFor(v) == null) v = View.Chase;
        view = v;
        cam.fieldOfView = v == View.Driver ? driverFov : v == View.Front ? frontFov : chaseFov;
        fovNow = cam.fieldOfView;
        if (snap) { lookYaw = 0f; lookPitch = 0f; lookIdle = 0f; }
        cam.nearClipPlane = v == View.Chase ? chaseNear : cockpitNear;
        if (snap && v != View.Chase)
        {
            smoothedTilt = Quaternion.identity;
            headYaw = 0f;
        }
        if (snap && v == View.Chase && target != null)
        {
            Quaternion yaw = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
            transform.position = target.position + yaw * offset;
            transform.rotation = Quaternion.LookRotation(target.position + Vector3.up * lookHeight - transform.position);
            chaseLook = transform.rotation;
            chaseRoll = 0f;
        }
        if (enabled && target != null) LateUpdate();
        ViewChanged?.Invoke(v);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        FreeLook(dt);
        if (view == View.Chase) Chase(dt);
        else Mounted(AnchorFor(view), dt);
    }

    void FreeLook(float dt)
    {
        Vector2 d = Vector2.zero;
        // hide and lock the pointer while looking, so it never stops at the screen edge
        bool held = session != null && session.LookHeld;
        if (held != cursorLocked)
        {
            cursorLocked = held;
            Cursor.lockState = held ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !held;
        }
        if (session != null)
            d = (session.MouseLook * mouseSensitivity + session.StickLook * (stickRate * dt)) * GameSession.LookSpeed;
        if (d.sqrMagnitude > 1e-6f)
        {
            lookYaw += d.x;
            lookPitch += d.y;
            lookIdle = 0f;
        }
        else
        {
            lookIdle += dt;
            if (lookIdle > lookReturnDelay)
            {
                float k = Mathf.Exp(-lookReturnRate * dt);
                lookYaw *= k;
                lookPitch *= k;
            }
        }
        ClampLook();
    }

    void ClampLook()
    {
        if (view == View.Chase)
        {
            lookYaw = Mathf.Repeat(lookYaw + 180f, 360f) - 180f;
            lookPitch = Mathf.Clamp(lookPitch, -chaseMaxDown, chaseMaxUp);
        }
        else
        {
            lookYaw = Mathf.Clamp(lookYaw, -cockpitMaxYaw, cockpitMaxYaw);
            lookPitch = Mathf.Clamp(lookPitch, -cockpitMaxPitch, cockpitMaxPitch);
        }
    }

    void Chase(float dt)
    {
        float posT = 1f - Mathf.Exp(-positionSmooth * dt);
        float rotT = 1f - Mathf.Exp(-rotationSmooth * dt);

        // free look orbits the camera around the vehicle (looking down = camera higher)
        Quaternion yaw = Quaternion.Euler(0f, target.eulerAngles.y + lookYaw, 0f);
        Vector3 wantedPos = target.position + yaw * (Quaternion.Euler(-lookPitch, 0f, 0f) * offset);
        bool looking = lookIdle < lookReturnDelay && (Mathf.Abs(lookYaw) > 1f || Mathf.Abs(lookPitch) > 1f);
        transform.position = Vector3.Lerp(transform.position, wantedPos, looking ? 1f - Mathf.Exp(-14f * dt) : posT);

        // speed feel: a slightly wider view when going fast
        float kmh = targetBody != null ? targetBody.linearVelocity.magnitude * 3.6f : 0f;
        float wantedFov = chaseFov + speedFovExtra * Mathf.Clamp01((kmh - speedFovFrom) / (speedFovTo - speedFovFrom));
        fovNow = Mathf.Lerp(fovNow, wantedFov, 1f - Mathf.Exp(-2f * dt));
        cam.fieldOfView = fovNow;

        Vector3 lookAt = target.position + Vector3.up * lookHeight;
        Quaternion wantedRot = Quaternion.LookRotation(lookAt - transform.position);
        chaseLook = Quaternion.Slerp(chaseLook, wantedRot, looking ? 1f - Mathf.Exp(-14f * dt) : rotT);
        // a leaning motorcycle: the view leans part of the way with it
        float wantedRoll = leaner != null ? leaner.LeanDegrees * chaseLeanFollow : 0f;
        chaseRoll = Mathf.Lerp(chaseRoll, wantedRoll, rotT);
        transform.rotation = chaseLook * Quaternion.Euler(0f, 0f, -chaseRoll);
    }

    void Mounted(Transform anchor, float dt)
    {
        // Split the anchor's rotation into heading (followed exactly) and tilt (pitch + roll, damped,
        // roll scaled by rollFollow): the cockpit stays locked to the eye, the horizon stays calm.
        Quaternion rot = anchor.rotation;
        Vector3 fwd = rot * Vector3.forward;
        Vector3 flatFwd = Vector3.ProjectOnPlane(fwd, Vector3.up);
        if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = transform.forward;
        Quaternion heading = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);
        Quaternion tilt = Quaternion.Inverse(heading) * rot;
        Vector3 e = tilt.eulerAngles;
        float pitch = Mathf.DeltaAngle(0f, e.x), roll = Mathf.DeltaAngle(0f, e.z) * rollFollow;
        Quaternion wantedTilt = Quaternion.Euler(pitch, 0f, roll);
        float t = 1f - Mathf.Exp(-horizonSmooth * dt);
        smoothedTilt = Quaternion.Slerp(smoothedTilt, wantedTilt, t);

        float wantedYaw = 0f;
        if (view == View.Driver && targetBody != null)
            wantedYaw = Mathf.Clamp(targetBody.angularVelocity.y * Mathf.Rad2Deg * lookIntoTurn, -maxLookIntoTurn, maxLookIntoTurn);
        headYaw = Mathf.Lerp(headYaw, wantedYaw, 1f - Mathf.Exp(-3f * dt));

        transform.SetPositionAndRotation(anchor.position, heading * smoothedTilt
            * Quaternion.Euler(0f, headYaw + lookYaw, 0f) * Quaternion.Euler(-lookPitch, 0f, 0f));
    }
}
