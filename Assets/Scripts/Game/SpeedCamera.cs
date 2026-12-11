using System;
using UnityEngine;

/// <summary>
/// A fixed speed camera on a pole. Pass it more than <see cref="toleranceKmh"/> over the limit
/// and it flashes (white light, click, screen flash) and writes a note on the report. It adds no
/// fault of its own: the speed limit rule already counts the speeding. In free drive the flash
/// calls the police (<see cref="PoliceDispatcher"/>).
/// </summary>
public class SpeedCamera : MonoBehaviour
{
    [SerializeField] CarState car;
    [SerializeField] SpeedLimitChecker limits;
    [SerializeField] ExamRunner runner;
    [SerializeField] Light flashLight;
    [SerializeField] float radius = 10f;     // covers both lanes (the pole is 6.6 m from the centre)
    [SerializeField] float toleranceKmh = 5f;

    public static event Action<SpeedCamera, float, float> Flashed;
    public int Flashes { get; private set; }

    float lastFlash = -100f, flashT;
    AudioSource click;

    void Awake()
    {
        Guard.Present(this, car, nameof(car));
        Guard.Present(this, limits, nameof(limits));
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, flashLight, nameof(flashLight));
        click = gameObject.AddComponent<AudioSource>();
        click.playOnAwake = false;
        click.spatialBlend = 0f;
        click.volume = 0.6f;
        click.clip = DriverChecks.Beep(2400f, 0.05f);
        if (flashLight != null) flashLight.enabled = false;
    }

    void FixedUpdate()
    {
        if (car == null) return;
        Vector3 d = car.Position - transform.position;
        d.y = 0f;
        if (d.magnitude > radius || Time.time - lastFlash < 8f) return;
        float limit = limits != null ? limits.LimitKmh : 50f;
        if (car.SpeedKmh <= limit + toleranceKmh) return;
        Flash(car.SpeedKmh, limit);
    }

    public void Flash(float kmh, float limit)
    {
        lastFlash = Time.time;
        Flashes++;
        flashT = 0.15f;
        if (flashLight != null) flashLight.enabled = true;
        click.Play();
        DriverHud.Flash();
        string text = GameSession.T($"Speed camera: {kmh:0} km/h (limit {limit:0})", $"Radar : {kmh:0} km/h (limite {limit:0})");
        DriverHud.Hint(text, 4f);
        if (runner != null && !runner.IsFinished) runner.AddNote($"Speed camera flashed: {kmh:0} km/h in a {limit:0} zone");
        Flashed?.Invoke(this, kmh, limit);
    }

    void Update()
    {
        if (flashT <= 0f) return;
        flashT -= Time.deltaTime;
        if (flashT <= 0f && flashLight != null) flashLight.enabled = false;
    }
}
