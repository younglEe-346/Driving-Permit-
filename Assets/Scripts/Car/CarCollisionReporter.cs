using System;
using UnityEngine;

/// <summary>One collision of the car with something that is not the road surface.</summary>
public readonly struct CarHit
{
    public readonly GameObject Other;
    public readonly float ImpactKmh;
    public readonly Vector3 Point;

    public CarHit(GameObject other, float impactKmh, Vector3 point)
    {
        Other = other;
        ImpactKmh = impactKmh;
        Point = point;
    }
}

/// <summary>
/// Reports the car's collisions as events. Contacts whose normal is mostly vertical
/// (the ground, a kerb top) are ignored.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CarCollisionReporter : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float groundNormalY = 0.7f;

    public event Action<CarHit> Hit;

    void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount == 0) return;
        ContactPoint contact = collision.GetContact(0);
        if (Mathf.Abs(contact.normal.y) > groundNormalY) return;

        GameObject other = collision.rigidbody != null ? collision.rigidbody.gameObject : collision.collider.gameObject;
        Hit?.Invoke(new CarHit(other, collision.relativeVelocity.magnitude * 3.6f, contact.point));
    }
}
