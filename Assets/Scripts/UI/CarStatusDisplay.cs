using DrivingPermit.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shows the indicator arrows and the headlight state on the HUD.</summary>
public class CarStatusDisplay : MonoBehaviour
{
    [SerializeField] TurnSignals signals;
    [SerializeField] Headlights headlights;
    [SerializeField] Graphic leftArrow;
    [SerializeField] Graphic rightArrow;
    [SerializeField] TextMeshProUGUI lightsLabel;
    [SerializeField] Color onColor = new Color(0.3f, 1f, 0.4f);
    [SerializeField] Color offColor = new Color(1f, 1f, 1f, 0.2f);
    [Tooltip("Indicator blink period, seconds (like the lamps on the car).")]
    [SerializeField] float blinkPeriod = 0.7f;

    TurnSignal current;
    bool wasHazard;

    void Awake()
    {
        bool ok = Guard.Assigned(this, signals, nameof(signals))
                & Guard.Assigned(this, headlights, nameof(headlights))
                & Guard.Assigned(this, leftArrow, nameof(leftArrow))
                & Guard.Assigned(this, rightArrow, nameof(rightArrow))
                & Guard.Assigned(this, lightsLabel, nameof(lightsLabel));
        if (!ok) enabled = false;
    }

    void OnEnable()
    {
        signals.Changed += ShowIndicator;
        headlights.Toggled += ShowLights;
    }

    void OnDisable()
    {
        if (signals != null) signals.Changed -= ShowIndicator;
        if (headlights != null) headlights.Toggled -= ShowLights;
    }

    void Start()
    {
        ShowIndicator(signals.Current);
        ShowLights(headlights.IsOn);
    }

    void ShowIndicator(TurnSignal s)
    {
        current = s;
        Blink();
    }

    void Update()
    {
        if (current != TurnSignal.Off || signals.Hazards) Blink();
        else if (wasHazard) Blink();
        wasHazard = signals.Hazards;
    }

    void Blink()
    {
        bool lit = Mathf.Repeat(Time.time, blinkPeriod) < blinkPeriod * 0.55f;
        bool hz = signals.Hazards;
        Color hazard = new Color(1f, 0.6f, 0.1f);
        leftArrow.color = lit && hz ? hazard : current == TurnSignal.Left && lit ? onColor : offColor;
        rightArrow.color = lit && hz ? hazard : current == TurnSignal.Right && lit ? onColor : offColor;
    }

    void ShowLights(bool on)
    {
        lightsLabel.text = on ? "LIGHTS ON" : "LIGHTS OFF";
        lightsLabel.color = on ? onColor : offColor;
    }
}
