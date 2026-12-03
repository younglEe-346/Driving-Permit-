using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Fuel, in free drive only: the tank empties with the engine load; when it is empty the engine
/// gives no more power. Stop inside the fuel station's pump area to fill up. Each vehicle has
/// its own tank size (the motorcycle's is small).
/// </summary>
public class FuelSystem : MonoBehaviour
{
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] CarState car;
    [Tooltip("Pump area of the fuel station (a trigger box).")]
    [SerializeField] Collider pumpArea;
    [Tooltip("More petrol stations (the highway one).")]
    [SerializeField] Collider[] extraPumpAreas;
    [SerializeField] float[] tankLitres = { 45f, 120f, 14f };
    [Tooltip("Makes fuel run out faster than in life, so the station gets used (x times).")]
    [SerializeField] float consumptionScale = 12f;
    [SerializeField] float fillLitresPerSecond = 6f;
    [SerializeField, Range(0f, 1f)] float startLevel = 0.55f;

    float[] litres;

    public float Percent => Level * 100f;
    public float Level => litres != null && switcher != null && switcher.Index >= 0 && switcher.Index < litres.Length
                          ? litres[switcher.Index] / tankLitres[switcher.Index] : 1f;
    public bool Refuelling { get; private set; }
    public bool Empty => Level <= 0.001f;

    void Awake()
    {
        bool ok = Guard.Assigned(this, switcher, nameof(switcher)) & Guard.Assigned(this, car, nameof(car));
        if (!ok) { enabled = false; return; }
        litres = new float[tankLitres.Length];
        for (int i = 0; i < litres.Length; i++) litres[i] = tankLitres[i] * startLevel;
        CarInput.ThrottleScale = 1f;
    }

    bool AtPump(Vector3 p)
    {
        if (pumpArea != null && pumpArea.bounds.Contains(p)) return true;
        if (extraPumpAreas != null)
            foreach (Collider c in extraPumpAreas) if (c != null && c.bounds.Contains(p)) return true;
        return false;
    }

    void OnDisable() => CarInput.ThrottleScale = 1f;

    /// <summary>Tests: set the current vehicle's tank (0..1).</summary>
    public void SetLevel(float level)
    {
        int i = switcher.Index;
        if (litres != null && i >= 0 && i < litres.Length) litres[i] = tankLitres[i] * Mathf.Clamp01(level);
    }

    void Update()
    {
        int i = switcher.Index;
        if (i < 0 || i >= litres.Length) return;
        VehicleDrive drive = switcher.Drive;
        float load = drive != null ? drive.EngineLoad : 0f;
        litres[i] = Mathf.Max(0f, litres[i] - Scoring.FuelUsed(load, car.SpeedKmh, Time.deltaTime) * consumptionScale);

        Refuelling = Mathf.Abs(car.SpeedKmh) < 2f && AtPump(car.transform.position);
        if (Refuelling) litres[i] = Mathf.Min(tankLitres[i], litres[i] + fillLitresPerSecond * Time.deltaTime);
        // an empty tank: no power (the car can still roll and brake)
        CarInput.ThrottleScale = litres[i] > 0f ? 1f : 0f;
    }
}
