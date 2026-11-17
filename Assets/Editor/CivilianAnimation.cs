using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Makes the civilians' walk animation as assets (no hand animation needed):
///   Assets/Generated/Civilians/Civilian_Idle.anim, Civilian_Walk.anim, Civilian.controller.
/// The civilians are rigid low-poly people (no bones): the clips rotate the child objects
/// Leg_L / Leg_R (pivot at the hip) and Arm_L / Arm_R (pivot at the shoulder) and bob the arms,
/// so a generic Animator can drive them. The controller has one state: a 1D blend tree on "Speed"
/// (Idle at 0, Walk at 0.6 m/s) whose playback rate is the "AnimRate" parameter (see CivilianAnimator).
/// </summary>
public static class CivilianAnimation
{
    const string Folder = "Assets/Generated/Civilians";
    public const float StrideMetres = 1.48f;        // one full cycle = two steps
    public const float WalkSpeed = 1.4f;            // m/s the Walk clip is authored for
    public static float CycleSeconds => StrideMetres / WalkSpeed;

    public static RuntimeAnimatorController Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Generated", "Civilians");
        AnimationClip idle = Clip("Civilian_Idle", legSwing: 0f, armSwing: 2.5f, bob: 0.006f, bobsPerCycle: 1);
        AnimationClip walk = Clip("Civilian_Walk", legSwing: 28f, armSwing: 22f, bob: 0.02f, bobsPerCycle: 2);

        string path = Folder + "/Civilian.controller";
        AssetDatabase.DeleteAsset(path);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("AnimRate", AnimatorControllerParameterType.Float);
        foreach (AnimatorControllerParameter p in controller.parameters)
            if (p.name == "AnimRate") p.defaultFloat = 1f;
        controller.parameters = controller.parameters;     // write back the default

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState state = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        tree.AddChild(idle, 0f);
        tree.AddChild(walk, 0.6f);
        state.speedParameterActive = true;
        state.speedParameter = "AnimRate";
        sm.defaultState = state;
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    /// <summary>A looping clip of one stride: legs and arms swing in opposition, arms bob.</summary>
    static AnimationClip Clip(string name, float legSwing, float armSwing, float bob, int bobsPerCycle)
    {
        string path = $"{Folder}/{name}.anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = name };
            AssetDatabase.CreateAsset(clip, path);
        }
        clip.ClearCurves();
        clip.legacy = false;
        const int keys = 17;
        float T = CycleSeconds;
        (string limb, float sign, float amount, float restY, float restX)[] limbs =
        {
            ("Leg_L", 1f, legSwing, 0.9f, -0.095f), ("Leg_R", -1f, legSwing, 0.9f, 0.095f),
            ("Arm_L", -1f, armSwing, 1.41f, -0.25f), ("Arm_R", 1f, armSwing, 1.41f, 0.25f),
        };
        foreach (var (limb, sign, amount, restY, restX) in limbs)
        {
            var rx = new AnimationCurve();
            var py = new AnimationCurve();
            for (int k = 0; k < keys; k++)
            {
                float t = T * k / (keys - 1);
                float phase = 2f * Mathf.PI * k / (keys - 1);
                rx.AddKey(new Keyframe(t, sign * amount * Mathf.Sin(phase)));
                py.AddKey(new Keyframe(t, restY + bob * (0.5f + 0.5f * Mathf.Cos(bobsPerCycle * phase))));
            }
            for (int k = 0; k < keys; k++)
            {
                AnimationUtility.SetKeyLeftTangentMode(rx, k, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(rx, k, AnimationUtility.TangentMode.ClampedAuto);
            }
            clip.SetCurve(limb, typeof(Transform), "localEulerAnglesRaw.x", rx);
            clip.SetCurve(limb, typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Constant(0f, T, 0f));
            clip.SetCurve(limb, typeof(Transform), "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, T, 0f));
            if (limb.StartsWith("Arm"))
            {
                clip.SetCurve(limb, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, T, restX));
                clip.SetCurve(limb, typeof(Transform), "m_LocalPosition.y", py);
                clip.SetCurve(limb, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, T, 0f));
            }
        }
        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }
}
