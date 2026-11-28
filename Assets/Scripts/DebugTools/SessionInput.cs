using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Reads the "Session" action map: finish / restart the exam and the testing keys
/// (frame-rate switch, teleports, parking poses, trip reset). Forwards them as events.
/// </summary>
public class SessionInput : MonoBehaviour
{
    [SerializeField] InputActionAsset actions;
    [SerializeField] string mapName = "Session";

    InputActionMap map;
    InputAction timeSkip, graphics, vehicle, cameraView, help, finish, restart, fps30, fps144, fpsFree, resetTrip, teleport, parkPose,
        lookMouse, lookHold, lookStick, pause, radio, weather;

    /// <summary>True while a menu is open: every key here is ignored except Pause.</summary>
    public static bool Blocked;

    public event Action FinishPressed;
    public event Action RestartPressed;
    /// <summary>Target frame rate; 0 means unlimited.</summary>
    public event Action<int> FrameRateRequested;
    public event Action TripResetPressed;
    /// <summary>0-based teleport point index (keys 1..7).</summary>
    public event Action<int> TeleportRequested;
    /// <summary>0, 1, 2 = parking poses A, B, C (keys F5, F6, F7).</summary>
    public event Action<int> ParkingPoseRequested;
    /// <summary>F8: jump the time of day forward (day/night testing).</summary>
    public event Action TimeSkipPressed;
    /// <summary>F9: cycle the graphics: auto, low, medium, high.</summary>
    public event Action GraphicsTogglePressed;
    /// <summary>V: drive the next vehicle (car, truck, motorcycle).</summary>
    public event Action VehiclePressed;
    /// <summary>Tab: next camera view (chase, driver, front).</summary>
    public event Action CameraPressed;
    /// <summary>F10: open / fold the controls card.</summary>
    public event Action HelpPressed;
    /// <summary>Esc / P: open or close the pause menu.</summary>
    public event Action PausePressed;
    /// <summary>N: next radio station (or radio off).</summary>
    public event Action RadioPressed;
    /// <summary>F11: next weather (clear, rain).</summary>
    public event Action WeatherPressed;

    /// <summary>Mouse movement this frame while the right mouse button is held (pixels), else zero.</summary>
    public Vector2 MouseLook => lookHold != null && lookHold.IsPressed() && lookMouse != null ? lookMouse.ReadValue<Vector2>() : Vector2.zero;
    /// <summary>True while the right mouse button is held (free look).</summary>
    public bool LookHeld => lookHold != null && lookHold.IsPressed();
    /// <summary>Gamepad right stick (-1..1).</summary>
    public Vector2 StickLook => lookStick != null ? lookStick.ReadValue<Vector2>() : Vector2.zero;

    void Awake()
    {
        if (!Guard.Assigned(this, actions, nameof(actions))) return;
        map = actions.FindActionMap(mapName, throwIfNotFound: false);
        if (map == null)
        {
            Debug.LogError($"[SessionInput] on '{name}': action map '{mapName}' not found in '{actions.name}'.", this);
            enabled = false;
            return;
        }
        finish = Require("Finish");
        restart = Require("Restart");
        fps30 = Require("Fps30");
        fps144 = Require("Fps144");
        fpsFree = Require("FpsUnlimited");
        resetTrip = Require("ResetTrip");
        teleport = Require("Teleport");
        parkPose = Require("ParkPose");
        timeSkip = Require("TimeSkip");
        graphics = Require("Graphics");
        vehicle = Require("SwitchVehicle");
        cameraView = Require("CameraView");
        help = Require("Help");
        lookMouse = Require("LookMouse");
        lookHold = Require("LookHold");
        lookStick = Require("LookStick");
        pause = Require("Pause");
        radio = Require("Radio");
        weather = Require("Weather");
    }

    InputAction Require(string actionName)
    {
        InputAction a = map.FindAction(actionName, throwIfNotFound: false);
        if (a == null)
        {
            Debug.LogError($"[SessionInput] on '{name}': action '{actionName}' missing in map '{mapName}'.", this);
            enabled = false;
        }
        return a;
    }

    void OnEnable()
    {
        if (map == null) return;
        finish.performed += OnFinish;
        restart.performed += OnRestart;
        fps30.performed += On30;
        fps144.performed += On144;
        fpsFree.performed += OnFree;
        resetTrip.performed += OnTrip;
        teleport.performed += OnTeleport;
        parkPose.performed += OnParkPose;
        timeSkip.performed += OnTimeSkip;
        graphics.performed += OnGraphics;
        vehicle.performed += OnVehicle;
        cameraView.performed += OnCamera;
        help.performed += OnHelp;
        pause.performed += OnPause;
        radio.performed += OnRadio;
        weather.performed += OnWeather;
        map.Enable();
    }

    void OnDisable()
    {
        if (map == null) return;
        map.Disable();
        finish.performed -= OnFinish;
        restart.performed -= OnRestart;
        fps30.performed -= On30;
        fps144.performed -= On144;
        fpsFree.performed -= OnFree;
        resetTrip.performed -= OnTrip;
        teleport.performed -= OnTeleport;
        parkPose.performed -= OnParkPose;
        timeSkip.performed -= OnTimeSkip;
        graphics.performed -= OnGraphics;
        vehicle.performed -= OnVehicle;
        cameraView.performed -= OnCamera;
        help.performed -= OnHelp;
        pause.performed -= OnPause;
        radio.performed -= OnRadio;
        weather.performed -= OnWeather;
    }

    void OnFinish(InputAction.CallbackContext _) { if (!Blocked) FinishPressed?.Invoke(); }
    void OnRestart(InputAction.CallbackContext _) { if (!Blocked) RestartPressed?.Invoke(); }
    void On30(InputAction.CallbackContext _) { if (!Blocked) FrameRateRequested?.Invoke(30); }
    void On144(InputAction.CallbackContext _) { if (!Blocked) FrameRateRequested?.Invoke(144); }
    void OnFree(InputAction.CallbackContext _) { if (!Blocked) FrameRateRequested?.Invoke(0); }
    void OnTrip(InputAction.CallbackContext _) { if (!Blocked) TripResetPressed?.Invoke(); }
    void OnTimeSkip(InputAction.CallbackContext _) { if (!Blocked) TimeSkipPressed?.Invoke(); }
    void OnGraphics(InputAction.CallbackContext _) { if (!Blocked) GraphicsTogglePressed?.Invoke(); }
    void OnVehicle(InputAction.CallbackContext _) { if (!Blocked) VehiclePressed?.Invoke(); }
    void OnCamera(InputAction.CallbackContext _) { if (!Blocked) CameraPressed?.Invoke(); }
    void OnHelp(InputAction.CallbackContext _) { if (!Blocked) HelpPressed?.Invoke(); }
    void OnPause(InputAction.CallbackContext _) => PausePressed?.Invoke();
    void OnRadio(InputAction.CallbackContext _) { if (!Blocked) RadioPressed?.Invoke(); }
    void OnWeather(InputAction.CallbackContext _) { if (!Blocked) WeatherPressed?.Invoke(); }

    void OnTeleport(InputAction.CallbackContext ctx)
    {
        if (Blocked) return;
        // Bound to the digit keys 1..9: the control's name is the digit.
        if (int.TryParse(ctx.control.name, out int digit) && digit >= 1)
            TeleportRequested?.Invoke(digit - 1);
    }

    void OnParkPose(InputAction.CallbackContext ctx)
    {
        if (Blocked) return;
        switch (ctx.control.name)
        {
            case "f5": ParkingPoseRequested?.Invoke(0); break;
            case "f6": ParkingPoseRequested?.Invoke(1); break;
            case "f7": ParkingPoseRequested?.Invoke(2); break;
        }
    }
}
