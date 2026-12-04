using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Reads the "Driving" action map (keyboard, gamepad, steering wheel) and exposes it.
/// Axes are read on demand (safe from FixedUpdate). Buttons are forwarded as events,
/// because "was pressed this frame" is unreliable inside FixedUpdate.
/// </summary>
public class CarInput : MonoBehaviour
{
    [SerializeField] InputActionAsset actions;
    [SerializeField] string mapName = "Driving";

    InputActionMap map;
    InputAction throttle, brake, steer, handbrake, horn, lights, indicatorLeft, indicatorRight;
    InputAction belt, hazards, wipers, gearUp, gearDown, clutch;

    /// <summary>1 normally; 0 with an empty fuel tank (FuelSystem, free drive).</summary>
    public static float ThrottleScale = 1f;
    /// <summary>1 normally; less with a damaged engine (CarDamage).</summary>
    public static float DamageScale = 1f;

    /// <summary>The -autoplay self-test drives through these instead of the keys.</summary>
    public static bool Scripted;
    public static float ScriptThrottle, ScriptBrake, ScriptSteer, ScriptClutch;
    /// <summary>Scripted handbrake and horn (demo video autopilot).</summary>
    public static bool ScriptHandbrake, ScriptHorn;

    /// <summary>Extra pedal input from a calibrated wheel (PedalSetup), 0..1 each; -1 = none.</summary>
    public static float PedalThrottle = -1f, PedalBrake = -1f, PedalClutch = -1f;

    /// <summary>The police have stopped the car: no throttle, full brake and handbrake until this time (Time.time).</summary>
    public static float LockedUntil;
    public static bool Locked => Time.time < LockedUntil;

    public float Throttle => Locked ? 0f : (Scripted ? ScriptThrottle : Mathf.Max(throttle.ReadValue<float>(), PedalThrottle)) * ThrottleScale * DamageScale;   // 0..1
    public float Brake => Locked ? 1f : Scripted ? ScriptBrake : Mathf.Max(brake.ReadValue<float>(), PedalBrake);    // 0..1 (brake, then reverse when stopped)
    /// <summary>Clutch pedal, 0 = up, 1 = fully down (keyboard: Left Shift).</summary>
    public float Clutch => Scripted ? ScriptClutch : Mathf.Max(clutch != null ? clutch.ReadValue<float>() : 0f, PedalClutch);
    public float Steer => Scripted ? ScriptSteer : steer.ReadValue<float>();    // -1..1
    public bool Handbrake => Locked || (Scripted && ScriptHandbrake) || handbrake.IsPressed();
    public bool HornHeld => ScriptHorn || horn.IsPressed();

    public event Action HornPressed;
    public event Action HornReleased;
    public event Action LightsToggled;
    public event Action IndicatorLeftPressed;
    public event Action IndicatorRightPressed;
    public event Action BeltPressed, HazardsPressed, WipersPressed, GearUpPressed, GearDownPressed;

    void Awake()
    {
        if (!Guard.Assigned(this, actions, nameof(actions))) return;

        map = actions.FindActionMap(mapName, throwIfNotFound: false);
        if (map == null)
        {
            Debug.LogError($"[CarInput] on '{name}': action map '{mapName}' not found in '{actions.name}'.", this);
            enabled = false;
            return;
        }

        throttle = Require("Throttle");
        brake = Require("Brake");
        steer = Require("Steer");
        handbrake = Require("Handbrake");
        horn = Require("Horn");
        lights = Require("Lights");
        indicatorLeft = Require("IndicatorLeft");
        indicatorRight = Require("IndicatorRight");
        belt = map.FindAction("Belt");            // newer actions: optional (old assets still work)
        hazards = map.FindAction("Hazards");
        wipers = map.FindAction("Wipers");
        gearUp = map.FindAction("GearUp");
        gearDown = map.FindAction("GearDown");
        clutch = map.FindAction("Clutch");
    }

    InputAction Require(string actionName)
    {
        InputAction a = map.FindAction(actionName, throwIfNotFound: false);
        if (a == null)
        {
            Debug.LogError($"[CarInput] on '{name}': action '{actionName}' missing in map '{mapName}'.", this);
            enabled = false;
        }
        return a;
    }

    void OnEnable()
    {
        if (map == null) return;
        horn.started += OnHornStarted;
        horn.canceled += OnHornCanceled;
        lights.performed += OnLights;
        indicatorLeft.performed += OnIndicatorLeft;
        indicatorRight.performed += OnIndicatorRight;
        if (belt != null) belt.performed += OnBelt;
        if (hazards != null) hazards.performed += OnHazards;
        if (wipers != null) wipers.performed += OnWipers;
        if (gearUp != null) gearUp.performed += OnGearUp;
        if (gearDown != null) gearDown.performed += OnGearDown;
        map.Enable();
    }

    void OnDisable()
    {
        if (map == null) return;
        map.Disable();
        horn.started -= OnHornStarted;
        horn.canceled -= OnHornCanceled;
        lights.performed -= OnLights;
        indicatorLeft.performed -= OnIndicatorLeft;
        indicatorRight.performed -= OnIndicatorRight;
        if (belt != null) belt.performed -= OnBelt;
        if (hazards != null) hazards.performed -= OnHazards;
        if (wipers != null) wipers.performed -= OnWipers;
        if (gearUp != null) gearUp.performed -= OnGearUp;
        if (gearDown != null) gearDown.performed -= OnGearDown;
    }

    void OnHornStarted(InputAction.CallbackContext _) => HornPressed?.Invoke();
    void OnHornCanceled(InputAction.CallbackContext _) => HornReleased?.Invoke();
    void OnLights(InputAction.CallbackContext _) => LightsToggled?.Invoke();
    void OnIndicatorLeft(InputAction.CallbackContext _) => IndicatorLeftPressed?.Invoke();
    void OnIndicatorRight(InputAction.CallbackContext _) => IndicatorRightPressed?.Invoke();
    void OnBelt(InputAction.CallbackContext _) => BeltPressed?.Invoke();
    void OnHazards(InputAction.CallbackContext _) => HazardsPressed?.Invoke();
    void OnWipers(InputAction.CallbackContext _) => WipersPressed?.Invoke();
    void OnGearUp(InputAction.CallbackContext _) => GearUpPressed?.Invoke();
    void OnGearDown(InputAction.CallbackContext _) => GearDownPressed?.Invoke();

    /// <summary>Tests and the self-test tour press the new buttons through these.</summary>
    public void PressBelt() => BeltPressed?.Invoke();
    public void PressHazards() => HazardsPressed?.Invoke();
    public void PressGearUp() => GearUpPressed?.Invoke();
    public void PressGearDown() => GearDownPressed?.Invoke();
    public void PressLights() => LightsToggled?.Invoke();
    public void PressIndicatorLeft() => IndicatorLeftPressed?.Invoke();
    public void PressIndicatorRight() => IndicatorRightPressed?.Invoke();
    public void PressWipers() => WipersPressed?.Invoke();
    public void SetHorn(bool on)
    {
        if (on == ScriptHorn) return;
        ScriptHorn = on;
        if (on) HornPressed?.Invoke(); else HornReleased?.Invoke();
    }
}
