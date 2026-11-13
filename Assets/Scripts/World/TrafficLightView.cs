using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Shows a TrafficLight's colour by swapping lamp materials. Visual only.</summary>
public class TrafficLightView : MonoBehaviour
{
    [SerializeField] TrafficLight trafficLight;
    [SerializeField] Renderer redLamp;
    [SerializeField] Renderer amberLamp;
    [SerializeField] Renderer greenLamp;
    [SerializeField] Material redOn;
    [SerializeField] Material amberOn;
    [SerializeField] Material greenOn;
    [SerializeField] Material lampOff;

    void Awake()
    {
        bool ok = Guard.Assigned(this, trafficLight, nameof(trafficLight))
                & Guard.Assigned(this, redLamp, nameof(redLamp))
                & Guard.Assigned(this, amberLamp, nameof(amberLamp))
                & Guard.Assigned(this, greenLamp, nameof(greenLamp))
                & Guard.Assigned(this, lampOff, nameof(lampOff));
        if (!ok) enabled = false;
    }

    void OnEnable() => trafficLight.ColorChanged += Show;
    void OnDisable() { if (trafficLight != null) trafficLight.ColorChanged -= Show; }
    void Start() => Show(trafficLight.Color);

    void Show(LightColor color)
    {
        redLamp.sharedMaterial = color == LightColor.Red ? redOn : lampOff;
        amberLamp.sharedMaterial = color == LightColor.Amber ? amberOn : lampOff;
        greenLamp.sharedMaterial = color == LightColor.Green ? greenOn : lampOff;
    }
}
