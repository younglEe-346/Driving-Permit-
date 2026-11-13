using System;
using UnityEngine;

/// <summary>Switches the headlights on and off.</summary>
public class Headlights : MonoBehaviour
{
    [SerializeField] CarInput input;
    [SerializeField] Light[] lamps;
    [SerializeField] GameObject[] lensObjects;
    [SerializeField] bool startOn;

    public bool IsOn { get; private set; }
    public event Action<bool> Toggled;

    void Awake()
    {
        Guard.Assigned(this, input, nameof(input));
        IsOn = startOn;
    }

    void Start() => Apply();
    void OnEnable() => input.LightsToggled += Toggle;
    void OnDisable() { if (input != null) input.LightsToggled -= Toggle; }

    public void Toggle()
    {
        IsOn = !IsOn;
        Apply();
        Toggled?.Invoke(IsOn);
    }

    void Apply()
    {
        if (lamps != null)
            foreach (Light l in lamps) if (l != null) l.enabled = IsOn;
        if (lensObjects != null)
            foreach (GameObject g in lensObjects) if (g != null) g.SetActive(IsOn);
    }
}
