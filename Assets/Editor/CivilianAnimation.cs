using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Makes the civilians' walk animation as assets (no hand animation needed):
///   Assets/Generated/Civilians/Civilian_Idle.anim, Civilian_Walk.anim, Civilian.controller.
///
/// The civilians are rigid low-poly puppets (no bones, see Tools/blender_build_civilians.py):
///   Leg_X (hip) / Shin_X (knee) / Foot_X (ankle), Arm_X (shoulder) / Forearm_X (elbow), Body.
/// The walk is computed, not keyframed by hand: a gait cycle where each foot is planted on the
/// ground for 58 % of the cycle and swings forward for the rest, and two-bone inverse kinematics
/// turns each foot position into hip and knee angles. So the knees bend, the stance foot does not
/// slide, the heel lifts before toe-off, the body bobs twice per stride and the arms swing against
/// the legs with the elbows bending as they come forward.
///
/// The controller has one state: a 1D blend tree on "Speed" (Idle at 0, Walk at 0.6 m/s) whose
/// playback rate is the "AnimRate" parameter (see CivilianAnimator).
/// </summary>
public static class CivilianAnimation
{
    const string Folder = "Assets/Generated/Civilians";
    public const string ControllerPath = Folder + "/Civilian.controller";

    // joints of the models (Tools/blender_build_civilians.py)
    const float HipX = 0.095f, HipY = 0.93f, KneeY = 0.505f, AnkleY = 0.085f;
    const float ShoulderX = 0.235f, ShoulderY = 1.42f;
    const float Thigh = HipY - KneeY, Shin = KneeY - AnkleY;
    const float ToeReach = 0.13f;            // ankle to the ball of the foot, metres

    public const float StrideMetres = 1.25f;       // one full cycle = two steps
    public const float WalkSpeed = 1.4f;           // m/s the Walk clip is authored for
    public static float CycleSeconds => StrideMetres / WalkSpeed;
    const float StanceFraction = 0.58f;            // share of the cycle a foot is on the ground
    const float Clearance = 0.09f;                 // foot lift at mid-swing, metres
    const int Keys = 41;

    public static RuntimeAnimatorController Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Generated", "Civilians");
        AnimationClip idle = MakeClip("Civilian_Idle", IdlePose);
        AnimationClip walk = MakeClip("Civilian_Walk", WalkPose);

        AssetDatabase.DeleteAsset(ControllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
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

    // ------------------------------------------------------------------ poses

    /// <summary>Joint angles (degrees, about local X: positive swings the lower end backward) and body drop.</summary>
    public struct Pose
    {
        public float bodyDrop;                             // metres the hips sit below the straight-leg height
        public float thighL, shinL, footL, thighR, shinR, footR;
        public float armL, forearmL, armR, forearmR;
    }

    struct Foot { public float z, lift, pitch; public bool stance; }

    static float Reach(float kneeFlexDeg) =>
        Mathf.Sqrt(Thigh * Thigh + Shin * Shin + 2f * Thigh * Shin * Mathf.Cos(kneeFlexDeg * Mathf.Deg2Rad));

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// <summary>
    /// Where one ankle is, relative to the hip, at phase <paramref name="u"/> of its own cycle
    /// (0 = heel strike): z forward, lift above its standing height, foot pitch (toes down +).
    /// </summary>
    static Foot FootAt(float u)
    {
        float A = StrideMetres * StanceFraction * 0.5f;     // the planted foot travels 2A under the hip
        if (u < StanceFraction)
        {
            float s = u / StanceFraction;
            float z = A - 2f * A * s;
            // heel-off: the last 22 % of stance the foot rolls over the ball of the foot
            float psi = 32f * Smooth((s - 0.78f) / 0.22f) * Mathf.Deg2Rad;
            float toeZ = z + ToeReach;
            float az = toeZ - ToeReach * Mathf.Cos(psi) + AnkleY * Mathf.Sin(psi);
            float ay = ToeReach * Mathf.Sin(psi) + AnkleY * Mathf.Cos(psi);
            return new Foot { z = az, lift = ay - AnkleY, pitch = psi * Mathf.Rad2Deg, stance = true };
        }
        Foot off = FootAt(StanceFraction - 1e-4f);
        float w = (u - StanceFraction) / (1f - StanceFraction);
        float e = 0.5f - 0.5f * Mathf.Cos(Mathf.PI * w);
        float lift = Mathf.Lerp(off.lift, 0f, e) + Clearance * Mathf.Sin(Mathf.PI * Mathf.Pow(w, 0.8f));
        float pitch = off.pitch * (1f - Smooth(w / 0.45f)) - 12f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((w - 0.3f) / 0.7f));
        return new Foot { z = Mathf.Lerp(off.z, A, e), lift = lift, pitch = pitch, stance = false };
    }

    /// <summary>Two-bone IK: thigh and knee angles that put the ankle at (z forward, down) from the hip.</summary>
    static void SolveLeg(float z, float down, float footPitch, out float thighX, out float shinX, out float footX)
    {
        float d = Mathf.Clamp(Mathf.Sqrt(z * z + down * down), 0.3f, Thigh + Shin - 1e-4f);
        float interior = Mathf.Acos(Mathf.Clamp((Thigh * Thigh + Shin * Shin - d * d) / (2f * Thigh * Shin), -1f, 1f));
        float flex = Mathf.PI - interior;
        float alpha = Mathf.Atan2(z, down);
        float gamma = Mathf.Acos(Mathf.Clamp((Thigh * Thigh + d * d - Shin * Shin) / (2f * Thigh * d), -1f, 1f));
        float forward = alpha + gamma;                   // knee ahead of the hip-ankle line
        thighX = -forward * Mathf.Rad2Deg;
        shinX = flex * Mathf.Rad2Deg;
        footX = footPitch - thighX - shinX;              // the foot keeps its own pitch in the world
    }

    public static Pose WalkPose(float phase)
    {
        Foot l = FootAt(Mathf.Repeat(phase, 1f));
        Foot r = FootAt(Mathf.Repeat(phase + 0.5f, 1f));
        // the hips ride as high as the planted leg(s) allow, never higher than a soft-kneed stance
        float contact = Reach(5f), mid = Reach(16f);
        float height = mid;
        foreach (Foot f in new[] { l, r })
            if (f.stance) height = Mathf.Min(height, Mathf.Sqrt(Mathf.Max(0f, contact * contact - f.z * f.z)) + f.lift);

        var p = new Pose { bodyDrop = (HipY - AnkleY) - height };
        SolveLeg(l.z, height - l.lift, l.pitch, out p.thighL, out p.shinL, out p.footL);
        SolveLeg(r.z, height - r.lift, r.pitch, out p.thighR, out p.shinR, out p.footR);
        // arms swing against the leg on the same side; elbows bend more as the arm comes forward
        p.armL = -0.62f * (p.thighL + 8f) + 2f;
        p.armR = -0.62f * (p.thighR + 8f) + 2f;
        p.forearmL = -(14f + 22f * Mathf.Clamp01(-p.armL / 18f));
        p.forearmR = -(14f + 22f * Mathf.Clamp01(-p.armR / 18f));
        return p;
    }

    public static Pose IdlePose(float phase)
    {
        float breath = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * phase);
        float height = Reach(4f) - 0.003f * breath;
        var p = new Pose { bodyDrop = (HipY - AnkleY) - height };
        SolveLeg(0.01f, height, 0f, out p.thighL, out p.shinL, out p.footL);
        SolveLeg(0.01f, height, 0f, out p.thighR, out p.shinR, out p.footR);
        p.armL = 1.5f * Mathf.Sin(2f * Mathf.PI * phase);
        p.armR = -p.armL;
        p.forearmL = p.forearmR = -8f;
        return p;
    }

    // ------------------------------------------------------------------ clips

    static AnimationClip MakeClip(string name, System.Func<float, Pose> pose)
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
        float T = CycleSeconds;

        var curves = new Dictionary<string, AnimationCurve>();
        void Key(string bone, string prop, float t, float v)
        {
            string id = bone + "|" + prop;
            if (!curves.TryGetValue(id, out AnimationCurve c)) curves[id] = c = new AnimationCurve();
            c.AddKey(new Keyframe(t, v));
        }

        for (int k = 0; k < Keys; k++)
        {
            float t = T * k / (Keys - 1);
            Pose p = pose((float)k / (Keys - 1));
            float dy = -p.bodyDrop;
            Key("Body", "m_LocalPosition.y", t, dy);
            foreach (var (side, sx, thigh, shin, foot, arm, forearm) in new[]
                     {
                         ("L", -1f, p.thighL, p.shinL, p.footL, p.armL, p.forearmL),
                         ("R", 1f, p.thighR, p.shinR, p.footR, p.armR, p.forearmR),
                     })
            {
                string leg = "Leg_" + side, shinPath = leg + "/Shin_" + side, footPath = shinPath + "/Foot_" + side;
                string armPath = "Arm_" + side, forearmPath = armPath + "/Forearm_" + side;
                Key(leg, "localEulerAnglesRaw.x", t, thigh);
                Key(shinPath, "localEulerAnglesRaw.x", t, shin);
                Key(footPath, "localEulerAnglesRaw.x", t, foot);
                Key(armPath, "localEulerAnglesRaw.x", t, arm);
                Key(armPath, "localEulerAnglesRaw.z", t, sx * 3f);          // arms hang just clear of the hips
                Key(forearmPath, "localEulerAnglesRaw.x", t, forearm);
                Key(leg, "m_LocalPosition.y", t, HipY + dy);
                Key(armPath, "m_LocalPosition.y", t, ShoulderY + dy);
            }
        }

        foreach (KeyValuePair<string, AnimationCurve> kv in curves)
        {
            string[] parts = kv.Key.Split('|');
            AnimationCurve c = kv.Value;
            for (int k = 0; k < c.length; k++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, k, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(c, k, AnimationUtility.TangentMode.ClampedAuto);
            }
            clip.SetCurve(parts[0], typeof(Transform), parts[1], c);
        }
        // the other channels of every animated transform stay at the model's rest values
        foreach (var (side, sx) in new[] { ("L", -1f), ("R", 1f) })
        {
            string leg = "Leg_" + side, shinPath = leg + "/Shin_" + side, footPath = shinPath + "/Foot_" + side;
            string armPath = "Arm_" + side, forearmPath = armPath + "/Forearm_" + side;
            foreach (string b in new[] { leg, shinPath, footPath, armPath, forearmPath })
            {
                clip.SetCurve(b, typeof(Transform), "localEulerAnglesRaw.y", AnimationCurve.Constant(0f, T, 0f));
                if (b != armPath) clip.SetCurve(b, typeof(Transform), "localEulerAnglesRaw.z", AnimationCurve.Constant(0f, T, 0f));
            }
            clip.SetCurve(leg, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, T, sx * HipX));
            clip.SetCurve(leg, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, T, 0f));
            clip.SetCurve(armPath, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, T, sx * ShoulderX));
            clip.SetCurve(armPath, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, T, 0f));
        }
        clip.SetCurve("Body", typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, T, 0f));
        clip.SetCurve("Body", typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, T, 0f));

        var settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
        return clip;
    }
}
