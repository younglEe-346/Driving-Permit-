using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>Shows the indicator arrows and the headlight state on the HUD.</summary>
public class CarStatusDisplay : MonoBehaviour
{
    [SerializeField] TurnSignals signals;
    [SerializeField] Headlights headlights;
    [SerializeField] TextMeshProUGUI leftArrow;
    [SerializeField] TextMeshProUGUI rightArrow;
    [SerializeField] TextMeshProUGUI lightsLabel;
    [SerializeField] Color onColor = new Color(0.3f, 1f, 0.4f);
    [SerializeField] Color offColor = new Color(1f, 1f, 1f, 0.2f);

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
        leftArrow.color = s == TurnSignal.Left ? onColor : offColor;
        rightArrow.color = s == TurnSignal.Right ? onColor : offColor;
    }

    void ShowLights(bool on)
    {
        lightsLabel.text = on ? "LIGHTS ON" : "LIGHTS OFF";
        lightsLabel.color = on ? onColor : offColor;
    }
}
