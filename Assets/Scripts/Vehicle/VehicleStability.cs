using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Keeps a 4-wheel vehicle on its wheels: a low centre of mass (set once on the Rigidbody, shown as
/// a yellow sphere when selected) and one anti-roll bar per axle between the left and right
/// WheelColliders. Works for the car and the truck.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class VehicleStability : MonoBehaviour
{
    [Serializable]
    public struct Axle
    {
        public WheelCollider left;
        public WheelCollider right;
        [Tooltip("N per unit of travel difference. Car: front 6500, rear 4500.")]
        public float stiffness;
    }

    [Tooltip("Local position. Lower = harder to flip. Keep it above the wheel bottoms.")]
    [SerializeField] Vector3 centerOfMass = new Vector3(0f, -0.4f, 0.05f);
    [SerializeField] Axle[] antiRollBars;

    Rigidbody rb;

    /// <summary>Body roll in degrees (0 = level). Tests and the HUD read it.</summary>
    public float RollDegrees => Mathf.Abs(Mathf.DeltaAngle(0f, transform.eulerAngles.z));

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = centerOfMass;
        antiRollBars ??= Array.Empty<Axle>();
        for (int i = 0; i < antiRollBars.Length; i++)
        {
            bool ok = Guard.Assigned(this, antiRollBars[i].left, $"antiRollBars[{i}].left")
                    & Guard.Assigned(this, antiRollBars[i].right, $"antiRollBars[{i}].right");
            if (!ok) { enabled = false; return; }
        }
    }

    void FixedUpdate()
    {
        foreach (Axle a in antiRollBars)
        {
            float travelL = Travel(a.left, out bool groundedL);
            float travelR = Travel(a.right, out bool groundedR);
            (float fl, float fr) = AntiRoll.Forces(travelL, travelR, a.stiffness);
            if (groundedL) rb.AddForceAtPosition(a.left.transform.up * fl, a.left.transform.position);
            if (groundedR) rb.AddForceAtPosition(a.right.transform.up * fr, a.right.transform.position);
        }
    }

    /// <summary>0 = fully compressed, 1 = fully extended (also when the wheel is in the air).</summary>
    static float Travel(WheelCollider w, out bool grounded)
    {
        grounded = w.GetGroundHit(out WheelHit hit);
        if (!grounded || w.suspensionDistance <= 0f) return 1f;
        return (-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(transform.TransformPoint(centerOfMass), 0.12f);
    }
}
