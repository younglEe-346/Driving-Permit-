using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Windscreen wipers (K). In the driver's seat, rain drops build up on the glass while it rains;
/// the wipers sweep them away. Two blades sweep across the windscreen (driver's view only, car
/// and truck). Rain without wipers slowly blurs the view: that is the point.
/// </summary>
public class Wipers : MonoBehaviour
{
    [SerializeField] CarInput input;
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] WeatherSystem weather;
    [SerializeField] RectTransform canvasRoot;
    [SerializeField] Material bladeMaterial;
    [SerializeField] float sweepsPerSecond = 0.9f;
    [SerializeField] float dropsPerSecond = 0.12f;

    public bool On { get; private set; }
    public float Drops => drops;

    Transform pivotA, pivotB, eye;
    RawImage glass;
    float phase, drops;
    bool lastSweepHalf;

    void Awake()
    {
        Guard.Present(this, input, nameof(input));
        Guard.Present(this, cameraFollow, nameof(cameraFollow));
        Guard.Present(this, switcher, nameof(switcher));
        Guard.Present(this, weather, nameof(weather));
        Guard.Present(this, canvasRoot, nameof(canvasRoot));
        Guard.Present(this, bladeMaterial, nameof(bladeMaterial));
        if (canvasRoot != null)
        {
            var go = new GameObject("Rain on the windscreen", typeof(RectTransform));
            go.transform.SetParent(canvasRoot, false);
            go.transform.SetAsFirstSibling();                         // under the HUD
            var r = (RectTransform)go.transform;
            r.anchorMin = new Vector2(0f, 0.34f); r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;   // the glass, not the dashboard
            glass = go.AddComponent<RawImage>();
            glass.texture = DropTexture();
            glass.raycastTarget = false;
            glass.color = new Color(1f, 1f, 1f, 0f);
            glass.enabled = false;
        }
    }

    void OnEnable() { if (input != null) input.WipersPressed += Toggle; }
    void OnDisable() { if (input != null) input.WipersPressed -= Toggle; }

    public void Toggle()
    {
        On = !On;
        DriverHud.Hint(On ? GameSession.T("Wipers on", "Essuie-glaces en marche") : GameSession.T("Wipers off", "Essuie-glaces arrêtés"), 1.5f);
    }

    void Update()
    {
        if (DriverHud.Instance != null) DriverHud.Instance.WipersOn = On;
        bool raining = weather != null && weather.Raining;
        bool cockpit = cameraFollow != null && cameraFollow.Current == CameraFollow.View.Driver && switcher != null && switcher.Index != 2;
        EnsureBlades();

        // drops build up in the rain, dry off slowly otherwise
        drops = Mathf.Clamp01(drops + (raining ? dropsPerSecond : -0.05f) * Time.deltaTime);
        if (On)
        {
            phase += Time.deltaTime * sweepsPerSecond;
            bool half = Mathf.Repeat(phase, 1f) > 0.5f;
            if (half != lastSweepHalf) { lastSweepHalf = half; drops *= 0.15f; }      // a sweep clears the glass
        }
        else phase = Mathf.MoveTowards(Mathf.Repeat(phase, 1f) < 0.5f ? Mathf.Repeat(phase, 1f) : 1f - Mathf.Repeat(phase, 1f), 0f, Time.deltaTime);

        if (glass != null)
        {
            glass.enabled = cockpit && drops > 0.01f && !GameMenu.AnyOpen;
            glass.color = new Color(0.85f, 0.9f, 1f, drops * 0.55f);
        }
        float s = Mathf.Sin(Mathf.Repeat(phase, 1f) * Mathf.PI);   // 0 → 1 → 0 per sweep
        float angle = -92f + s * 88f;                                 // parked flat along the bottom, sweeps up
        if (pivotA != null)
        {
            pivotA.gameObject.SetActive(cockpit);
            pivotB.gameObject.SetActive(cockpit);
            pivotA.localRotation = Quaternion.Euler(-58f, 0f, 0f) * Quaternion.Euler(0f, 0f, angle);
            pivotB.localRotation = Quaternion.Euler(-58f, 0f, 0f) * Quaternion.Euler(0f, 0f, angle);
        }
    }

    void EnsureBlades()
    {
        Transform want = switcher != null && switcher.Current != null ? switcher.Current.driverEye : null;
        if (want == eye) return;
        eye = want;
        if (pivotA != null) { Destroy(pivotA.gameObject); Destroy(pivotB.gameObject); pivotA = pivotB = null; }
        if (eye == null) return;
        pivotA = Blade("Wiper (driver)", new Vector3(-0.4f, -0.13f, 0.98f));
        pivotB = Blade("Wiper (passenger)", new Vector3(0.42f, -0.13f, 0.98f));
    }

    Transform Blade(string n, Vector3 local)
    {
        var pivot = new GameObject(n).transform;
        pivot.SetParent(eye, false);
        pivot.localPosition = local;
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(arm.GetComponent<Collider>());
        arm.name = "Blade";
        arm.transform.SetParent(pivot, false);
        arm.transform.localScale = new Vector3(0.016f, 0.6f, 0.012f);
        arm.transform.localPosition = new Vector3(0f, 0.3f, 0f);
        var r = arm.GetComponent<Renderer>();
        if (bladeMaterial != null) r.sharedMaterial = bladeMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return pivot;
    }

    /// <summary>Soft round drops on a clear texture, made in code.</summary>
    static Texture2D DropTexture()
    {
        const int w = 512, h = 288;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Rain drops" };
        var px = new Color32[w * h];
        var rnd = new System.Random(4);
        for (int n = 0; n < 640; n++)
        {
            int cx = rnd.Next(w), cy = rnd.Next(h), rad = 1 + rnd.Next(4);      // small beads, not big blobs
            for (int y = -rad; y <= rad; y++)
            for (int x = -rad; x <= rad; x++)
            {
                int X = cx + x, Y = cy + y;
                if (X < 0 || Y < 0 || X >= w || Y >= h) continue;
                float d = Mathf.Sqrt(x * x + y * y) / rad;
                if (d > 1f) continue;
                byte a = (byte)Mathf.Max(px[Y * w + X].a, (1f - d * d) * (d > 0.7f ? 200 : 70));
                byte l = (byte)(d > 0.7f ? 255 : 200);
                px[Y * w + X] = new Color32(l, l, l, a);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }
}
