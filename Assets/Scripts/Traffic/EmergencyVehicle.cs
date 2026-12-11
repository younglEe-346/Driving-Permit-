using UnityEngine;

/// <summary>
/// The ambulance's lights and siren: blue lamps flashing in turn and a two-tone siren that
/// fades with distance. It is a solid body: the player's car cannot drive through it.
/// </summary>
public class EmergencyVehicle : MonoBehaviour
{
    [SerializeField] Renderer[] leftLamps;
    [SerializeField] Renderer[] rightLamps;
    [SerializeField] Material lampOn;
    [SerializeField] Material lampOff;
    [Tooltip("Optional other colour for the right lamps (police: red). Empty = same as the left.")]
    [SerializeField] Material rightOn;
    [SerializeField] Material rightOff;
    [SerializeField] Light flash;
    [SerializeField] float flashesPerSecond = 2.5f;

    AudioSource siren;
    float t;
    int state = -1;
    static AudioClip sirenClip;

    void Awake()
    {
        Guard.Filled(this, leftLamps, nameof(leftLamps));
        Guard.Filled(this, rightLamps, nameof(rightLamps));
        Guard.Present(this, lampOn, nameof(lampOn));
        Guard.Present(this, lampOff, nameof(lampOff));
        Guard.Present(this, flash, nameof(flash));
        siren = gameObject.AddComponent<AudioSource>();
        siren.clip = sirenClip != null ? sirenClip : (sirenClip = MakeSiren());
        siren.loop = true;
        siren.spatialBlend = 1f;
        siren.rolloffMode = AudioRolloffMode.Linear;
        siren.minDistance = 6f;
        siren.maxDistance = 75f;            // heard on your street, not across the whole town
        siren.dopplerLevel = 0.25f;         // less warble when it passes
        siren.volume = 0f;                  // fades in (see Update)
        siren.playOnAwake = false;
        var soften = gameObject.AddComponent<AudioLowPassFilter>();   // takes the harsh edge off
        soften.cutoffFrequency = 2200f;
    }

    void OnEnable()
    {
        siren.time = Random.Range(0f, 1.9f);
        fade = 0f;
        siren.Play();
        // solid on purpose: the player's car hits it like any other car
    }

    float fade;
    const float TargetVolume = 0.22f;

    void Update()
    {
        fade = Mathf.MoveTowards(fade, 1f, Time.deltaTime / 2.5f);
        siren.volume = TargetVolume * fade;
        t += Time.deltaTime * flashesPerSecond;
        int s = (int)t % 2;
        if (s == state) return;
        state = s;
        Set(leftLamps, s == 0, lampOn, lampOff);
        Set(rightLamps, s == 1, rightOn != null ? rightOn : lampOn, rightOff != null ? rightOff : lampOff);
        if (flash != null)
        {
            flash.intensity = s == 0 ? 6f : 3f;
            if (rightOn != null) flash.color = s == 0 ? new Color(0.3f, 0.45f, 1f) : new Color(1f, 0.25f, 0.2f);
        }
    }

    static void Set(Renderer[] lamps, bool on, Material onMat, Material offMat)
    {
        if (lamps == null) return;
        foreach (Renderer r in lamps) if (r != null) r.sharedMaterial = on ? onMat : offMat;
    }

    // Two tones (about 435 and 580 Hz), half a second each, with a soft edge between them.
    static AudioClip MakeSiren()
    {
        const int rate = 22050, n = rate * 2;
        var data = new float[n];
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            float tt = i / (float)rate;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Repeat(tt, 1f) - 0.47f) / 0.06f))
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Mathf.Repeat(tt, 1f) - 0.97f) / 0.03f)));
            float f = Mathf.Lerp(435f, 580f, k);
            phase += 2 * Mathf.PI * f / rate;
            float w = Mathf.Sin((float)phase) + 0.12f * Mathf.Sin((float)(2 * phase)) + 0.06f * Mathf.Sin((float)(3 * phase));   // nearly a pure tone: not buzzy
            data[i] = 0.4f * w;
        }
        var clip = AudioClip.Create("Siren", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
