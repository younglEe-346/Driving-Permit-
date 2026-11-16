using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Swings a civilian's legs and arms while it walks: no Animator, no bones, just four joint
/// rotations. Skipped entirely while the civilian is off screen.
/// </summary>
public class CivilianWalkAnim : MonoBehaviour
{
    [SerializeField] NavMeshAgent agent;
    [SerializeField] Renderer body;
    [SerializeField] Transform legL, legR, armL, armR;
    [SerializeField] float swingDeg = 28f;
    [Tooltip("Steps per metre walked.")]
    [SerializeField] float stepsPerMetre = 1.35f;

    float phase;

    void Awake()
    {
        bool ok = Guard.Assigned(this, agent, nameof(agent))
                & Guard.Assigned(this, body, nameof(body))
                & Guard.Assigned(this, legL, nameof(legL)) & Guard.Assigned(this, legR, nameof(legR))
                & Guard.Assigned(this, armL, nameof(armL)) & Guard.Assigned(this, armR, nameof(armR));
        if (!ok) enabled = false;
    }

    void Update()
    {
        if (!body.isVisible) return;
        float speed = agent.velocity.magnitude;
        float amount = Mathf.Clamp01(speed / 1.2f);
        phase += speed * stepsPerMetre * Mathf.PI * Time.deltaTime;
        if (amount < 0.05f) phase = Mathf.MoveTowards(phase, Mathf.Round(phase / Mathf.PI) * Mathf.PI, Time.deltaTime * 4f);
        float a = Mathf.Sin(phase) * swingDeg * amount;
        legL.localRotation = Quaternion.Euler(a, 0f, 0f);
        legR.localRotation = Quaternion.Euler(-a, 0f, 0f);
        armL.localRotation = Quaternion.Euler(-a * 0.8f, 0f, 0f);
        armR.localRotation = Quaternion.Euler(a * 0.8f, 0f, 0f);
    }
}
