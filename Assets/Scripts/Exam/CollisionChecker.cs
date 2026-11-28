using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects CollisionRule to the car's collisions. Pedestrians are always serious.</summary>
public class CollisionChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] CarCollisionReporter collisions;
    [SerializeField] float seriousImpactKmh = 8f;
    [SerializeField] float cooldownSeconds = 2f;

    CollisionRule rule;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, collisions, nameof(collisions));
        if (!ok) { enabled = false; return; }
        rule = new CollisionRule(seriousImpactKmh, cooldownSeconds);
    }

    void Start() => runner.Register(rule);
    void OnEnable() => collisions.Hit += OnHit;
    void OnDisable() { if (collisions != null) collisions.Hit -= OnHit; }

    /// <summary>An AI car whose nose hit us while it was moving towards us (it rear-ended or side-swiped us).</summary>
    static bool AiDroveIntoUs(CarHit hit)
    {
        if (!hit.Other.TryGetComponent(out AICar ai) || ai.Speed < 0.5f) return false;
        Vector3 toContact = hit.Point - ai.transform.position;
        toContact.y = 0f;
        return Vector3.Dot(toContact.normalized, ai.transform.forward) > 0.5f;   // contact on its front
    }

    void OnHit(CarHit hit)
    {
        bool pedestrian = hit.Other.TryGetComponent(out Pedestrian _) ||
                          hit.Other.GetComponentInParent<Civilian>() != null ||
                          hit.Other.GetComponentInParent<RunningChild>() != null;
        rule.Collided(hit.Other, hit.Other.name, hit.ImpactKmh, pedestrian, runner.Snapshot(), AiDroveIntoUs(hit));
    }
}
