using System;
using UnityEngine;

/// <summary>
/// Lets the player drive the car, the truck or the motorcycle (key V, only when stopped).
/// All three share ONE player object: its Rigidbody, input, CarState, road sensor, collision
/// reporter, indicators, headlight switch and horn. So the exam, the HUD, the camera, the minimap
/// and the AI traffic keep working whatever you drive. Each vehicle is a "kit": the objects and
/// components that only make sense for it (wheels, model, controller, lamps, sounds), switched on
/// and off together, plus its mass and camera distance.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class VehicleSwitcher : MonoBehaviour
{
    [Serializable]
    public class Kit
    {
        public string name = "Car";
        [Tooltip("Objects active only while this vehicle is driven (wheel colliders, model, colliders...).")]
        public GameObject[] objects;
        [Tooltip("Components enabled only while this vehicle is driven (when they live on the shared root).")]
        public Behaviour[] behaviours;
        public VehicleDrive drive;
        [Tooltip("Optional: roll read-out for the debug HUD.")]
        public VehicleStability stability;
        [Tooltip("Optional: tyre sound read-out for the debug HUD.")]
        public TyreAudio tyres;
        public float mass = 1200f;
        public Light[] headlamps;
        public GameObject[] headlampLenses;
        public Vector3 cameraOffset = new Vector3(0f, 3.5f, -7f);
        public float cameraLookHeight = 1f;
        [Tooltip("Driver's eye (first-person view). Empty = no driver view.")]
        public Transform driverEye;
        [Tooltip("Bonnet / nose camera (front view). Empty = no front view.")]
        public Transform frontEye;
        [Tooltip("1 = the first-person view rolls with the body; less keeps the horizon level (motorcycle).")]
        [Range(0f, 1f)] public float driverRoll = 1f;
        [Tooltip("Vertical field of view in the driver's seat, degrees.")]
        public float driverFov = 68f;
        [Tooltip("Hidden in the driver's view (the motorcycle rider, whose helmet the camera sits in).")]
        public GameObject[] hideInDriverView;
        [Tooltip("Interior shown only in the driver's view (dashboard, steering wheel, needle...).")]
        public GameObject[] cockpit;
    }

    [SerializeField] Kit[] kits;
    [SerializeField] int startKit;
    [SerializeField] SessionInput session;
    [SerializeField] CarState car;
    [SerializeField] Headlights headlights;
    [SerializeField] CameraFollow cameraFollow;
    [Tooltip("Only switch below this speed.")]
    [SerializeField] float maxSwitchKmh = 3f;
    [Tooltip("Lift the body this much when switching, so new wheels never start inside the road.")]
    [SerializeField] float switchLift = 0.25f;

    Rigidbody body;
    int current = -1;

    public int Index => current;
    public int Count => kits.Length;
    public Kit Current => current >= 0 ? kits[current] : null;
    public VehicleDrive Drive => Current?.drive;
    public string VehicleName => Current?.name ?? "";
    /// <summary>Raised after a switch with the new vehicle's name.</summary>
    public event Action<string> Switched;
    /// <summary>Raised when the player asks to switch but is moving.</summary>
    public event Action<string> Refused;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        bool ok = Guard.Assigned(this, car, nameof(car)) & Guard.Assigned(this, headlights, nameof(headlights));
        if (kits == null || kits.Length == 0)
        {
            Debug.LogError($"[VehicleSwitcher] on '{name}': field 'kits' is empty in the Inspector.", this);
            ok = false;
        }
        else
            for (int i = 0; i < kits.Length; i++) ok &= Guard.Assigned(this, kits[i].drive, $"kits[{i}].drive");
        if (!ok) { enabled = false; return; }
        Apply(Mathf.Clamp(startKit, 0, kits.Length - 1), lift: false);
    }

    void OnEnable()
    {
        if (session != null) session.VehiclePressed += Next;
        if (cameraFollow != null) cameraFollow.ViewChanged += OnViewChanged;
    }

    void OnDisable()
    {
        if (session != null) session.VehiclePressed -= Next;
        if (cameraFollow != null) cameraFollow.ViewChanged -= OnViewChanged;
    }

    // The interior is hidden from outside anyway (the windows are opaque); switching it off
    // in the chase and front views saves its draw calls.
    void OnViewChanged(CameraFollow.View view) => ShowCockpit(Current, view == CameraFollow.View.Driver);

    static void ShowCockpit(Kit k, bool on)
    {
        if (k == null) return;
        if (k.cockpit != null) foreach (GameObject g in k.cockpit) if (g != null && g.activeSelf != on) g.SetActive(on);
        if (k.hideInDriverView != null) foreach (GameObject g in k.hideInDriverView) if (g != null && g.activeSelf == on) g.SetActive(!on);
    }

    /// <summary>Switch to the next vehicle (V). Refused while moving.</summary>
    public void Next() => Select((current + 1) % kits.Length);

    public bool Select(int index)
    {
        if (!enabled || index == current || index < 0 || index >= kits.Length) return false;
        if (car.SpeedKmh > maxSwitchKmh)
        {
            Refused?.Invoke($"Stop to change vehicle ({kits[index].name})");
            return false;
        }
        Apply(index, lift: true);
        return true;
    }

    void Apply(int index, bool lift)
    {
        // Everything off first, then the chosen kit on: no frame with two sets of wheels.
        for (int i = 0; i < kits.Length; i++) if (i != index) { SetKit(kits[i], false); ShowCockpit(kits[i], false); }
        SetKit(kits[index], true);
        current = index;
        Kit k = kits[index];

        body.mass = k.mass;
        body.ResetInertiaTensor();
        // The kit's VehicleStability / BikeController set the centre of mass in their OnEnable.
        if (lift)
        {
            Vector3 p = body.position + Vector3.up * switchLift;
            Quaternion upright = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = p;
            body.rotation = upright;
            transform.SetPositionAndRotation(p, upright);
        }
        headlights.SetLamps(k.headlamps, k.headlampLenses);
        if (cameraFollow != null)
        {
            cameraFollow.SetView(k.cameraOffset, k.cameraLookHeight);
            cameraFollow.SetAnchors(k.driverEye, k.frontEye, k.driverRoll, k.driverFov);
            cameraFollow.SetVehicle(k.drive);
            ShowCockpit(k, cameraFollow.Current == CameraFollow.View.Driver);   // also right at Awake
        }
        else ShowCockpit(k, false);
        Switched?.Invoke(k.name);
    }

    static void SetKit(Kit k, bool on)
    {
        if (k.objects != null) foreach (GameObject g in k.objects) if (g != null && g.activeSelf != on) g.SetActive(on);
        if (k.behaviours != null) foreach (Behaviour b in k.behaviours) if (b != null) b.enabled = on;
    }
}
