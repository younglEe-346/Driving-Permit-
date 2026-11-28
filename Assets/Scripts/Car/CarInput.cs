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

    /// <summary>1 normally; 0 with an empty fuel tank (FuelSystem, free drive).</summary>
    public static float ThrottleScale = 1f;

    /// <summary>The -autoplay self-test drives through these instead of the keys.</summary>
    public static bool Scripted;
    public static float ScriptThrottle, ScriptBrake, ScriptSteer;

    public float Throttle => (Scripted ? ScriptThrottle : throttle.ReadValue<float>()) * ThrottleScale;   // 0..1
    public float Brake => Scripted ? ScriptBrake : brake.ReadValue<float>();    // 0..1 (brake, then reverse when stopped)
    public float Steer => Scripted ? ScriptSteer : steer.ReadValue<float>();    // -1..1
    public bool Handbrake => handbrake.IsPressed();
    public bool HornHeld => horn.IsPressed();

    public event Action HornPressed;
    public event Action HornReleased;
    public event Action LightsToggled;
    public event Action IndicatorLeftPressed;
    public event Action IndicatorRightPressed;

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
    }

    void OnHornStarted(InputAction.CallbackContext _) => HornPressed?.Invoke();
    void OnHornCanceled(InputAction.CallbackContext _) => HornReleased?.Invoke();
    void OnLights(InputAction.CallbackContext _) => LightsToggled?.Invoke();
    void OnIndicatorLeft(InputAction.CallbackContext _) => IndicatorLeftPressed?.Invoke();
    void OnIndicatorRight(InputAction.CallbackContext _) => IndicatorRightPressed?.Invoke();
}
