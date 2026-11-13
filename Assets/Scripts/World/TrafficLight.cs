using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Runs one traffic light's cycle (green, amber, red) on the physics clock, so the colour
/// is the same at 30 and at 144 fps. The cycle itself is the plain C# TrafficLightCycle.
/// </summary>
public class TrafficLight : MonoBehaviour
{
    [SerializeField] float greenSeconds = 10f;
    [SerializeField] float amberSeconds = 3f;
    [SerializeField] float redSeconds = 13f;
    [Tooltip("Seconds into the cycle at start: lights of crossing roads use different offsets.")]
    [SerializeField] float startOffsetSeconds;

    TrafficLightCycle cycle;

    public LightColor Color => Cycle.Color;
    public float TimeInColor => Cycle.TimeInColor;
    public event Action<LightColor> ColorChanged;

    TrafficLightCycle Cycle
    {
        get
        {
            if (cycle == null)
            {
                cycle = new TrafficLightCycle(greenSeconds, amberSeconds, redSeconds, startOffsetSeconds);
                cycle.ColorChanged += c => ColorChanged?.Invoke(c);
            }
            return cycle;
        }
    }

    void FixedUpdate() => Cycle.Advance(Time.fixedDeltaTime);
}
