using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The film look, for the demo video only: supersampling, MSAA, longer shadows and a light
/// colour grade. The recorder runs at a constant frame rate, so a slow frame costs nothing.
/// Works on a copy of the pipeline asset: the project's settings are not touched.
/// </summary>
public partial class DemoDirector
{
    static UniversalRenderPipelineAsset filmPipeline;
    GameObject grade;

    void FilmLook()
    {
        // testing point 8 compares frame rates: both takes get the same look as everything else
        var current = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (current != null && current != filmPipeline)
        {
            filmPipeline = Instantiate(current);
            filmPipeline.name = "Demo film pipeline";
            filmPipeline.renderScale = 1.5f;
            filmPipeline.msaaSampleCount = 4;
            filmPipeline.shadowDistance = 160f;
            filmPipeline.shadowCascadeCount = 4;
            QualitySettings.renderPipeline = filmPipeline;
        }

        if (Camera.main != null) Camera.main.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        if (grade != null) return;
        grade = new GameObject("Demo colour grade");
        var volume = grade.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.profile = profile;
        profile.Add<Tonemapping>(true).mode.value = TonemappingMode.Neutral;
        var colour = profile.Add<ColorAdjustments>(true);
        colour.postExposure.value = 0.1f;
        colour.contrast.value = 14f;
        colour.saturation.value = 14f;
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.value = 1.05f;
        bloom.intensity.value = 0.45f;
        bloom.scatter.value = 0.65f;
        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.value = 0.22f;
        vignette.smoothness.value = 0.45f;
    }
}
