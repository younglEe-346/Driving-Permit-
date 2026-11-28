using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Holds the indicator state. Press left/right to switch that side on, press the same side
/// again to switch it off. No auto-cancel on purpose: the IndicatorRule must be able to
/// catch an indicator left on after a turn.
/// </summary>
public class TurnSignals : MonoBehaviour
{
    [SerializeField] CarInput input;

    public TurnSignal Current { get; private set; }
    public event Action<TurnSignal> Changed;

    /// <summary>Hazard lights: both sides flash. Kept apart from <see cref="Current"/> so the
    /// indicator rule never mistakes them for a turn signal.</summary>
    public bool Hazards { get; private set; }
    public event Action<bool> HazardsChanged;

    public void SetHazards(bool on)
    {
        if (on == Hazards) return;
        Hazards = on;
        HazardsChanged?.Invoke(on);
    }

    void Awake() => Guard.Assigned(this, input, nameof(input));

    void OnEnable()
    {
        input.IndicatorLeftPressed += OnLeft;
        input.IndicatorRightPressed += OnRight;
        input.HazardsPressed += OnHazards;
    }

    void OnDisable()
    {
        if (input == null) return;
        input.IndicatorLeftPressed -= OnLeft;
        input.IndicatorRightPressed -= OnRight;
        input.HazardsPressed -= OnHazards;
    }

    void OnHazards() => SetHazards(!Hazards);

    void OnLeft() => Toggle(TurnSignal.Left);
    void OnRight() => Toggle(TurnSignal.Right);

    void Toggle(TurnSignal side) => Set(Current == side ? TurnSignal.Off : side);

    public void Set(TurnSignal value)
    {
        if (value == Current) return;
        Current = value;
        Changed?.Invoke(value);
    }
}
