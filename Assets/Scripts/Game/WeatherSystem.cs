using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rain (F11, the d-pad left, or the settings): falling drops around the camera, a grey sky and
/// softer light, shiny wet roads, the sound of rain, and less tyre grip (longer stops, earlier
/// slides). Clear by default, and always clear in tests and the self-test tour.
/// </summary>
public class WeatherSystem : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] DayNightCycle dayNight;
    [SerializeField] Transform follow;
    [SerializeField] Material dropMaterial;
    [Tooltip("Road materials that get shiny when wet.")]
    [SerializeField] Material[] wetMaterials;
    [SerializeField] Transform vehicleRoot;
    [SerializeField] GraphicsQuality graphics;
    [SerializeField, Range(0.3f, 1f)] float wetGrip = 0.72f;
    [SerializeField] float dropsPerSecond = 5000f;

    ParticleSystem rain;
    AudioSource rainSound;
    readonly Dictionary<Material, float> dryShine = new Dictionary<Material, float>();
    readonly Dictionary<WheelCollider, (float f, float s)> dryGrip = new Dictionary<WheelCollider, (float, float)>();
    float wet;            // 0 dry .. 1 soaked (roads dry and wet over a few seconds)

    public bool Raining { get; private set; }
    public float Wetness => wet;

    void Awake()
    {
        Guard.Present(this, session, nameof(session));
        Guard.Present(this, dayNight, nameof(dayNight));
        Guard.Present(this, follow, nameof(follow));
        Guard.Present(this, dropMaterial, nameof(dropMaterial));
        Guard.Filled(this, wetMaterials, nameof(wetMaterials));
        Guard.Present(this, vehicleRoot, nameof(vehicleRoot));
        Guard.Present(this, graphics, nameof(graphics));
        if (wetMaterials != null)
            foreach (Material m in wetMaterials)
                if (m != null && m.HasProperty("_Smoothness") && !dryShine.ContainsKey(m)) dryShine[m] = m.GetFloat("_Smoothness");
        if (vehicleRoot != null)
            foreach (WheelCollider w in vehicleRoot.GetComponentsInChildren<WheelCollider>(true))
                dryGrip[w] = (w.forwardFriction.stiffness, w.sidewaysFriction.stiffness);
        BuildRain();
        Apply();
    }

    void OnEnable() { if (session != null) session.WeatherPressed += Toggle; }
    void OnDisable() { if (session != null) session.WeatherPressed -= Toggle; }

    void OnDestroy()
    {
        // put the shared materials back the way they were (the editor would keep the change)
        foreach (var kv in dryShine) if (kv.Key != null) kv.Key.SetFloat("_Smoothness", kv.Value);
    }

    public void Toggle()
    {
        if (Application.isBatchMode || GameSession.Autoplay) { Raining = !Raining; ApplyNow(Raining); return; }
        GameSession.Rain = !GameSession.Rain;
        Apply();
    }

    /// <summary>Reads the saved setting.</summary>
    public void Apply() => ApplyNow(GameSession.Rain);

    /// <summary>Tests: rain on or off whatever the setting.</summary>
    public void ApplyNow(bool on)
    {
        Raining = on;
        if (rain != null)
        {
            if (on) rain.Play(); else rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        if (rainSound != null) { if (on) rainSound.Play(); else rainSound.Stop(); }
    }

    void Update()
    {
        wet = Mathf.MoveTowards(wet, Raining ? 1f : 0f, Time.deltaTime / (Raining ? 6f : 20f));
        if (dayNight != null) dayNight.Overcast = wet;
        foreach (var kv in dryShine)
            if (kv.Key != null) kv.Key.SetFloat("_Smoothness", Mathf.Lerp(kv.Value, 0.82f, wet));
        float grip = Mathf.Lerp(1f, wetGrip, wet);
        foreach (var kv in dryGrip)
        {
            if (kv.Key == null) continue;
            WheelFrictionCurve f = kv.Key.forwardFriction, s = kv.Key.sidewaysFriction;
            f.stiffness = kv.Value.f * grip;
            s.stiffness = kv.Value.s * grip;
            kv.Key.forwardFriction = f;
            kv.Key.sidewaysFriction = s;
        }
        if (rain != null && follow != null)
        {
            rain.transform.position = follow.position + Vector3.up * 14f;
            var em = rain.emission;
            bool low = graphics != null && graphics.Tier == DrivingPermit.Rules.GraphicsTier.Low;
            em.rateOverTime = dropsPerSecond * (low ? 0.35f : 1f);
        }
        if (rainSound != null) rainSound.volume = 0.45f * wet;
    }

    void BuildRain()
    {
        var go = new GameObject("Rain");
        go.transform.SetParent(transform, false);
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.startLifetime = 1.3f;
        main.startSpeed = 0f;
        main.startSize = 0.025f;
        main.startColor = new Color(0.75f, 0.8f, 0.9f, 0.45f);
        main.maxParticles = 9000;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0f;
        var vel = rain.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.6f, -0.2f);
        vel.y = new ParticleSystem.MinMaxCurve(-16f, -13f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(44f, 1f, 44f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.lengthScale = 1f;
        r.velocityScale = 0.06f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (dropMaterial != null) r.sharedMaterial = dropMaterial;

        rainSound = go.AddComponent<AudioSource>();
        rainSound.clip = MakeRainClip();
        rainSound.loop = true;
        rainSound.playOnAwake = false;
        rainSound.spatialBlend = 0f;
        rainSound.volume = 0f;
    }

    // A soft, steady hiss with a few louder drops: two seconds that loop without a seam.
    static AudioClip MakeRainClip()
    {
        const int rate = 22050, n = rate * 2;
        var data = new float[n];
        var rnd = new System.Random(11);
        float lp = 0f, lp2 = 0f;
        for (int pass = 0; pass < 2; pass++)          // twice, so the filter state wraps round
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += 0.25f * (white - lp);
                lp2 += 0.05f * (lp - lp2);
                float v = (lp - lp2) * 0.9f;
                if (rnd.NextDouble() > 0.9985) v += (float)(rnd.NextDouble() - 0.5) * 0.6f;
                if (pass == 1) data[i] = v;
            }
        var clip = AudioClip.Create("Rain", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
