using System;
using UnityEngine;

/// <summary>
/// Switches the town's night lighting when DayNightCycle says so: the emissive glow of street
/// lamp heads and lit windows (shared materials: one change lights hundreds of objects), and the
/// "light pool" decals under the lamps (one parent object). No real-time lights at all.
/// The materials get their original values back when Play stops, so the assets never change.
/// </summary>
public class NightLights : MonoBehaviour
{
    [Serializable]
    struct Glow
    {
        public Material material;
        [ColorUsage(false, true)] public Color nightEmission;
    }

    [SerializeField] DayNightCycle cycle;
    [SerializeField] Glow[] glows;
    [Tooltip("Shown at night only, e.g. the parent of all light pools.")]
    [SerializeField] GameObject[] nightOnly;

    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    Color[] original;

    public bool LightsOn { get; private set; }

    void Awake()
    {
        if (!Guard.Assigned(this, cycle, nameof(cycle))) return;
        glows ??= Array.Empty<Glow>();
        original = new Color[glows.Length];
        for (int i = 0; i < glows.Length; i++)
        {
            if (glows[i].material == null)
            {
                Debug.LogError($"[NightLights] on '{name}': glows[{i}].material is not assigned.", this);
                continue;
            }
            original[i] = glows[i].material.GetColor(EmissionColor);
            glows[i].material.EnableKeyword("_EMISSION");
        }
    }

    void OnEnable() { if (cycle != null) cycle.NightChanged += Apply; }

    void OnDisable()
    {
        if (cycle != null) cycle.NightChanged -= Apply;
        if (original == null) return;
        for (int i = 0; i < glows.Length; i++)
            if (glows[i].material != null) glows[i].material.SetColor(EmissionColor, original[i]);
    }

    void Apply(bool night)
    {
        LightsOn = night;
        for (int i = 0; i < glows.Length; i++)
            if (glows[i].material != null)
                glows[i].material.SetColor(EmissionColor, night ? glows[i].nightEmission : Color.black);
        if (nightOnly == null) return;
        foreach (GameObject g in nightOnly)
            if (g != null) g.SetActive(night);
    }
}
