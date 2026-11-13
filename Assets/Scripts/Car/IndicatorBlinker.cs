using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Flashes the indicator lamps on the car body. Visual only.</summary>
public class IndicatorBlinker : MonoBehaviour
{
    [SerializeField] TurnSignals signals;
    [SerializeField] GameObject[] leftLamps;
    [SerializeField] GameObject[] rightLamps;
    [SerializeField] float blinksPerSecond = 1.5f;

    float timer;
    bool lit;

    void Awake() => Guard.Assigned(this, signals, nameof(signals));
    void OnEnable() => signals.Changed += OnChanged;
    void OnDisable() { if (signals != null) signals.Changed -= OnChanged; }
    void Start() => Apply();

    void OnChanged(TurnSignal _)
    {
        timer = 0f;
        lit = true;
        Apply();
    }

    void Update()
    {
        if (signals.Current == TurnSignal.Off) return;
        timer += Time.deltaTime;                       // frame-rate proof
        float halfPeriod = 0.5f / blinksPerSecond;
        if (timer < halfPeriod) return;
        timer -= halfPeriod;
        lit = !lit;
        Apply();
    }

    void Apply()
    {
        SetAll(leftLamps, lit && signals.Current == TurnSignal.Left);
        SetAll(rightLamps, lit && signals.Current == TurnSignal.Right);
    }

    static void SetAll(GameObject[] lamps, bool on)
    {
        if (lamps == null) return;
        foreach (GameObject lamp in lamps)
            if (lamp != null) lamp.SetActive(on);
    }
}
