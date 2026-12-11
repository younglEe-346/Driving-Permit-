using UnityEngine;

/// <summary>
/// Crashes leave marks: the body gets dented where it was hit, the engine loses power (up to
/// <see cref="maxPowerLoss"/>), and past a third damaged the bonnet smokes (dark past two thirds).
/// The petrol station repairs the car in free drive; a new exam starts with a new car.
/// Only the player's vehicle; AI cars are not damaged.
/// </summary>
public class CarDamage : MonoBehaviour
{
    [SerializeField] CarCollisionReporter collisions;
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] Rigidbody body;
    [SerializeField] Material smokeMaterial;
    [Tooltip("Filling up at the petrol station also repairs the car (free drive).")]
    [SerializeField] FuelSystem fuel;
    [SerializeField] float minImpactKmh = 6f;
    [SerializeField, Range(0f, 1f)] float maxPowerLoss = 0.5f;
    [SerializeField] float dentRadius = 0.9f;
    [SerializeField] float maxDentDepth = 0.32f;
    [Tooltip("Steering drift (torque) at full damage and 70 km/h.")]
    [SerializeField] float pullTorque = 700f;

    public float Damage01 { get; private set; }
    public int Dents { get; private set; }

    ParticleSystem smoke;
    ParticleSystem.EmissionModule emission;
    ParticleSystem.MainModule main;

    void Awake()
    {
        Guard.Present(this, collisions, nameof(collisions));
        Guard.Present(this, switcher, nameof(switcher));
        Guard.Present(this, body, nameof(body));
        Guard.Present(this, smokeMaterial, nameof(smokeMaterial));
        Guard.Present(this, fuel, nameof(fuel));
        CarInput.DamageScale = 1f;
        if (smokeMaterial != null) MakeSmoke();
    }

    void Start() => headlights = FindFirstObjectByType<Headlights>();

    void Update()
    {
        if (fuel != null && fuel.enabled && fuel.Refuelling && Damage01 > 0f)
        {
            Repair();
            DriverHud.Hint(GameSession.T("The garage fixed your car", "Le garage a réparé la voiture"), 3f);
        }
    }

    void OnEnable() { if (collisions != null) collisions.Hit += OnHit; }
    void OnDisable() { if (collisions != null) collisions.Hit -= OnHit; CarInput.DamageScale = 1f; }

    float lastHitAt = -10f;
    float pull;   // + the car drifts right, - left (the side that was hit)

    void FixedUpdate()
    {
        // a bent front end: the car wanders towards the damaged side, more the faster you go
        if (Damage01 < 0.2f || body == null) return;
        float v = Mathf.Clamp01(Vector3.Dot(body.linearVelocity, body.transform.forward) * 3.6f / 70f);
        body.AddTorque(Vector3.up * pull * Damage01 * v * pullTorque, ForceMode.Force);
    }

    void OnHit(CarHit hit)
    {
        if (hit.ImpactKmh < minImpactKmh) return;
        // one crash = one hit: a wall made of several colliders or a bounce must not stack the damage
        if (Time.time - lastHitAt < 0.5f) return;
        lastHitAt = Time.time;
        // damage follows the crash energy (speed squared): a 15 km/h tap barely marks the paint,
        // 40 km/h is a real dent, 80 km/h is a write-off
        float k = hit.ImpactKmh / 70f;
        float add = Mathf.Clamp(0.6f * k * k, 0.005f, 0.5f);
        Vector3 local = body != null ? body.transform.InverseTransformPoint(hit.Point) : Vector3.zero;
        if (Mathf.Abs(local.x) > 0.2f) pull = Mathf.Clamp(pull + Mathf.Sign(local.x) * (local.z > 0f ? 1f : 0.4f) * Mathf.Clamp01(add * 4f), -1f, 1f);
        if (hit.Other.GetComponentInParent<RunningChild>() != null || hit.Other.GetComponent<Cone>() != null) add *= 0.1f;
        AICar ai = hit.Other.GetComponentInParent<AICar>();
        if (ai != null) ai.StopAfterHit(6f);
        Apply(add, hit.Point);
    }

    /// <summary>Adds damage and dents the body near <paramref name="worldPoint"/>.</summary>
    public void Apply(float amount, Vector3 worldPoint)
    {
        Damage01 = Mathf.Clamp01(Damage01 + amount);
        CarInput.DamageScale = 1f - maxPowerLoss * Damage01;
        Dent(worldPoint, Mathf.Clamp01(amount / 0.25f) * maxDentDepth);
        UpdateSmoke();
        UpdateLook();
        if (DriverHud.Instance != null) DriverHud.Instance.Damage01 = Damage01;
        if (amount > 0.08f)
            DriverHud.Hint(Damage01 > 0.6f ? GameSession.T("Heavy damage: the engine is losing power", "Gros dégâts : le moteur perd de la puissance")
                                           : GameSession.T("Ouch! The car is damaged", "Aïe ! La voiture est abîmée"), 3f);
    }

    public void Repair()
    {
        Damage01 = 0f;
        pull = 0f;
        CarInput.DamageScale = 1f;
        UpdateSmoke();
        UpdateLook();
        if (DriverHud.Instance != null) DriverHud.Instance.Damage01 = 0f;
        if (switcher != null && switcher.Current != null)
            foreach (GameObject o in switcher.Current.objects)
                if (o != null)
                    foreach (DentedMesh d in o.GetComponentsInChildren<DentedMesh>(true)) d.Restore();
    }

    /// <summary>Bodywork darkens with the damage (soot and scratches) and the headlamps break.</summary>
    void UpdateLook()
    {
        if (switcher != null && switcher.Current != null)
        {
            float k = Mathf.Clamp01((Damage01 - 0.1f) / 0.8f) * 0.7f;
            var block = new MaterialPropertyBlock();
            foreach (GameObject o in switcher.Current.objects)
            {
                if (o == null) continue;
                foreach (Renderer r in o.GetComponentsInChildren<MeshRenderer>())
                {
                    Material m = r.sharedMaterial;
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    string n = (m.name + " " + r.name).ToLowerInvariant();
                    if (n.Contains("glass") || n.Contains("wheel") || n.Contains("tyre") || n.Contains("tire") || n.Contains("lamp") || n.Contains("light") || n.Contains("indicator")) continue;
                    if (k <= 0f) { r.SetPropertyBlock(null); continue; }
                    Color c = m.GetColor("_BaseColor");
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", Color.Lerp(c, c * 0.3f + new Color(0.03f, 0.03f, 0.03f, 0f), k));
                    r.SetPropertyBlock(block);
                }
            }
        }
        if (headlights != null) headlights.SetBroken(Damage01 > 0.8f ? 2 : Damage01 > 0.5f ? 1 : 0);
    }

    Headlights headlights;

    void Dent(Vector3 worldPoint, float depth)
    {
        if (depth <= 0.005f || switcher == null || switcher.Current == null) return;
        Vector3 centre = body != null ? body.worldCenterOfMass : transform.position;
        Vector3 inward = (centre - worldPoint);
        inward.y *= 0.3f;
        inward.Normalize();
        bool any = false;
        foreach (GameObject o in switcher.Current.objects)
        {
            if (o == null) continue;
            foreach (MeshFilter mf in o.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                if (mf.GetComponentInParent<WheelCollider>() != null || mf.name.ToLowerInvariant().Contains("wheel")) continue;
                var d = mf.GetComponent<DentedMesh>() ?? mf.gameObject.AddComponent<DentedMesh>();
                any |= d.Push(worldPoint, inward, dentRadius, depth);
            }
        }
        if (any) Dents++;
    }

    void MakeSmoke()
    {
        var go = new GameObject("Engine smoke");
        go.transform.SetParent(body != null ? body.transform : transform, false);
        go.transform.localPosition = new Vector3(0f, 1.0f, 1.5f);
        smoke = go.AddComponent<ParticleSystem>();
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        main = smoke.main;
        main.startLifetime = 2.2f;
        main.startSpeed = 1.2f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;
        main.gravityModifier = -0.05f;
        emission = smoke.emission;
        emission.rateOverTime = 0f;
        var shape = smoke.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f;
        var col = smoke.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var size = smoke.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.2f));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = smokeMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        smoke.Play();
    }

    void UpdateSmoke()
    {
        if (smoke == null) return;
        float k = Mathf.InverseLerp(0.33f, 1f, Damage01);
        emission.rateOverTime = Damage01 < 0.33f ? 0f : Mathf.Lerp(6f, 30f, k);
        main.startColor = Color.Lerp(new Color(0.85f, 0.85f, 0.85f), new Color(0.15f, 0.15f, 0.15f), Mathf.InverseLerp(0.5f, 0.85f, Damage01));
    }
}

/// <summary>A body mesh that can be dented (a copy of the shared mesh, kept to restore it).</summary>
public class DentedMesh : MonoBehaviour
{
    Mesh original, copy;
    Vector3[] verts;

    public bool Push(Vector3 worldPoint, Vector3 worldInward, float radius, float depth)
    {
        var mf = GetComponent<MeshFilter>();
        if (copy == null)
        {
            original = mf.sharedMesh;
            copy = Instantiate(original);
            copy.name = original.name + " (dented)";
            mf.sharedMesh = copy;
            verts = copy.vertices;
        }
        Vector3 p = transform.InverseTransformPoint(worldPoint);
        Vector3 dir = transform.InverseTransformDirection(worldInward);
        float scale = transform.lossyScale.magnitude / 1.732f;
        float r = radius / Mathf.Max(0.001f, scale), d = depth / Mathf.Max(0.001f, scale);
        bool moved = false;
        for (int i = 0; i < verts.Length; i++)
        {
            float dist = Vector3.Distance(verts[i], p);
            if (dist > r) continue;
            float k = 1f - dist / r;
            // crumpled, not a smooth dimple: the push varies from vertex to vertex
            float crumple = 0.55f + 0.9f * Mathf.PerlinNoise(verts[i].x * 9f + 31f, verts[i].y * 9f + verts[i].z * 9f);
            verts[i] += dir * d * k * k * crumple;
            moved = true;
        }
        if (!moved) return false;
        copy.vertices = verts;
        copy.RecalculateBounds();
        return true;
    }

    public void Restore()
    {
        if (copy == null) return;
        GetComponent<MeshFilter>().sharedMesh = original;
        Destroy(copy);
        copy = null;
    }
}
