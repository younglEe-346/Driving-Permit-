using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the three graphics tiers: one quality level and one URP asset each (GraphicsQuality picks one at run time).
/// <code>
///                 Low            Medium         High
/// render scale    0.85 + FSR     1              1
/// HDR             off            on             on
/// sun shadows     2048, 1 cascade, 40 m   2048, 2 cascades, 60 m   2048, 4 cascades, 90 m
/// soft shadows    off (hard)     medium         high
/// lights/object   2              4              8 (+ lamp shadows)
/// ambient occl.   off            off            SSAO
/// textures        anisotropic per texture       anisotropic forced on (road markings at grazing angles)
/// </code>
/// Idempotent: the assets are copied from PC_RPAsset / PC_Renderer once, then re-tuned on every build.
/// </summary>
public static class GraphicsTiers
{
    public static readonly string[] Names = { "Low", "Medium", "High" };

    const string Dir = "Assets/Settings/";
    const string BaseAsset = Dir + "PC_RPAsset.asset";
    const string BaseRenderer = Dir + "PC_Renderer.asset";
    const string NoAoRenderer = Dir + "PC_Renderer_NoAO.asset";
    static string AssetPath(int i) => Dir + $"Graphics{i}_{Names[i]}_RPAsset.asset";

    struct Tier
    {
        public float RenderScale;
        public bool Fsr, Hdr, SoftShadows, LampShadows, Ao;
        public int ShadowRes, Cascades, SoftQuality, LightsPerObject, Anisotropic, SkinWeights;
        public float ShadowDistance, LodBias;
    }

    static readonly Tier[] Tiers =
    {
        new Tier { RenderScale = 0.85f, Fsr = true, Hdr = false, ShadowRes = 2048, Cascades = 1, ShadowDistance = 40f,
                   SoftShadows = false, SoftQuality = 1, LightsPerObject = 2, LampShadows = false, Ao = false,
                   Anisotropic = 1, SkinWeights = 2, LodBias = 0.7f },
        new Tier { RenderScale = 1f, Fsr = false, Hdr = true, ShadowRes = 2048, Cascades = 2, ShadowDistance = 60f,
                   SoftShadows = true, SoftQuality = 2, LightsPerObject = 4, LampShadows = false, Ao = false,
                   Anisotropic = 2, SkinWeights = 4, LodBias = 1f },
        new Tier { RenderScale = 1f, Fsr = false, Hdr = true, ShadowRes = 2048, Cascades = 4, ShadowDistance = 90f,
                   SoftShadows = true, SoftQuality = 3, LightsPerObject = 8, LampShadows = true, Ao = true,
                   Anisotropic = 2, SkinWeights = 4, LodBias = 1.5f },
    };

    public static void Ensure()
    {
        var withAo = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(BaseRenderer);
        if (withAo == null) throw new Exception("Missing " + BaseRenderer);
        SetAo(withAo, true);
        var noAo = CopyOnce<UniversalRendererData>(BaseRenderer, NoAoRenderer);
        SetAo(noAo, false);

        var assets = new UniversalRenderPipelineAsset[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            assets[i] = CopyOnce<UniversalRenderPipelineAsset>(BaseAsset, AssetPath(i));
            Configure(assets[i], Tiers[i], Tiers[i].Ao ? (ScriptableRendererData)withAo : noAo);
        }
        ConfigureQualityLevels(assets);
        AssetDatabase.SaveAssets();
    }

    static T CopyOnce<T>(string from, string to) where T : UnityEngine.Object
    {
        if (AssetDatabase.LoadAssetAtPath<T>(to) == null && !AssetDatabase.CopyAsset(from, to))
            throw new Exception($"Could not copy {from} to {to}");
        var copy = AssetDatabase.LoadAssetAtPath<T>(to);
        if (copy == null) throw new Exception("Missing " + to);
        return copy;
    }

    static void SetAo(ScriptableRendererData renderer, bool on)
    {
        bool found = false;
        foreach (ScriptableRendererFeature f in renderer.rendererFeatures)
        {
            if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
            f.SetActive(on);
            if (on)
            {
                // Clearly visible contact shade: under cars, at wall feet and kerbs.
                var so = new SerializedObject(f);
                Prop(so, "m_Settings.Intensity").floatValue = 1.1f;
                Prop(so, "m_Settings.Radius").floatValue = 0.5f;
                Prop(so, "m_Settings.DirectLightingStrength").floatValue = 0.3f;
                Prop(so, "m_Settings.Falloff").floatValue = 80f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(f);
            found = true;
        }
        if (!found) throw new Exception($"{renderer.name}: no Screen Space Ambient Occlusion feature");
        EditorUtility.SetDirty(renderer);
    }

    static void Configure(UniversalRenderPipelineAsset asset, Tier t, ScriptableRendererData renderer)
    {
        var so = new SerializedObject(asset);
        Prop(so, "m_RenderScale").floatValue = t.RenderScale;
        Prop(so, "m_UpscalingFilter").intValue = t.Fsr ? (int)UpscalingFilterSelection.FSR : (int)UpscalingFilterSelection.Auto;
        Prop(so, "m_SupportsHDR").boolValue = t.Hdr;
        Prop(so, "m_MSAA").intValue = 1;
        Prop(so, "m_MainLightShadowsSupported").boolValue = true;
        Prop(so, "m_MainLightShadowmapResolution").intValue = t.ShadowRes;
        Prop(so, "m_ShadowDistance").floatValue = t.ShadowDistance;
        Prop(so, "m_ShadowCascadeCount").intValue = t.Cascades;
        Prop(so, "m_Cascade2Split").floatValue = 0.3f;
        Prop(so, "m_Cascade4Split").vector3Value = new Vector3(0.08f, 0.22f, 0.5f);
        Prop(so, "m_SoftShadowsSupported").boolValue = t.SoftShadows;
        Prop(so, "m_SoftShadowQuality").intValue = t.SoftQuality;
        Prop(so, "m_AdditionalLightsPerObjectLimit").intValue = t.LightsPerObject;
        Prop(so, "m_AdditionalLightShadowsSupported").boolValue = t.LampShadows;
        SerializedProperty list = Prop(so, "m_RendererDataList");
        list.arraySize = 1;
        list.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
        Prop(so, "m_DefaultRendererIndex").intValue = 0;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
    }

    static void ConfigureQualityLevels(UniversalRenderPipelineAsset[] assets)
    {
        UnityEngine.Object settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0];
        var so = new SerializedObject(settings);
        SerializedProperty levels = Prop(so, "m_QualitySettings");
        levels.arraySize = Names.Length;
        for (int i = 0; i < Names.Length; i++)
        {
            SerializedProperty l = levels.GetArrayElementAtIndex(i);
            Tier t = Tiers[i];
            Rel(l, "name").stringValue = Names[i];
            Rel(l, "customRenderPipeline").objectReferenceValue = assets[i];
            Rel(l, "shadows").intValue = 2;
            Rel(l, "anisotropicTextures").intValue = t.Anisotropic;
            Rel(l, "skinWeights").intValue = t.SkinWeights;
            Rel(l, "lodBias").floatValue = t.LodBias;
            Rel(l, "vSyncCount").intValue = 0;           // the F1-F3 frame-rate locks need vSync off
            Rel(l, "antiAliasing").intValue = 0;         // anti-aliasing is on the camera (GraphicsQuality)
            Rel(l, "globalTextureMipmapLimit").intValue = 0;
            Rel(l, "realtimeReflectionProbes").boolValue = false;
            Rel(l, "excludedTargetPlatforms").arraySize = 0;
        }
        Prop(so, "m_CurrentQuality").intValue = Names.Length - 1;
        // Before GraphicsQuality has measured anything, a player starts on Medium.
        SerializedProperty perPlatform = Prop(so, "m_PerPlatformDefaultQuality");
        for (int i = 0; i < perPlatform.arraySize; i++)
        {
            SerializedProperty pair = perPlatform.GetArrayElementAtIndex(i);
            pair.FindPropertyRelative("second").intValue = Rel(pair, "first").stringValue == "Standalone" ? 1 : 0;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static SerializedProperty Prop(SerializedObject so, string name) =>
        so.FindProperty(name) ?? throw new Exception($"{so.targetObject.name}: no property {name}");

    static SerializedProperty Rel(SerializedProperty p, string name) =>
        p.FindPropertyRelative(name) ?? throw new Exception($"{p.propertyPath}: no property {name}");
}
