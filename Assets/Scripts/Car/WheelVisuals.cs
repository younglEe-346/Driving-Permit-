using System;
using UnityEngine;

/// <summary>
/// Copies each WheelCollider's pose onto its visible wheel mesh. Visual only, no physics.
/// </summary>
public class WheelVisuals : MonoBehaviour
{
    [Serializable]
    public struct Wheel
    {
        public WheelCollider collider;
        public Transform mesh;
    }

    [SerializeField] Wheel[] wheels = new Wheel[4];
    [Tooltip("Extra rotation for meshes not modelled along the axle (Unity cylinder needs Z = 90).")]
    [SerializeField] Vector3 meshRotationOffset = new Vector3(0f, 0f, 90f);

    Quaternion offset;

    void Awake()
    {
        offset = Quaternion.Euler(meshRotationOffset);

        bool ok = true;
        for (int i = 0; i < wheels.Length; i++)
        {
            ok &= Guard.Assigned(this, wheels[i].collider, $"wheels[{i}].collider");
            ok &= Guard.Assigned(this, wheels[i].mesh, $"wheels[{i}].mesh");
        }
        if (!ok) enabled = false;
    }

    void LateUpdate()
    {
        for (int i = 0; i < wheels.Length; i++)
        {
            wheels[i].collider.GetWorldPose(out Vector3 pos, out Quaternion rot);
            wheels[i].mesh.SetPositionAndRotation(pos, rot * offset);
        }
    }
}
