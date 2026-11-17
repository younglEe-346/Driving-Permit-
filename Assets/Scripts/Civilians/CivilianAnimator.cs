using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Feeds the civilian's Animator from its NavMeshAgent, so the feet never slide:
///   * "Speed" (m/s, from NavMeshAgent.velocity) drives a 1D blend tree: Idle at 0, Walk from 0.6;
///   * "AnimRate" plays the walk cycle at speed / walkClipSpeed, so one stride always covers
///     exactly the ground the agent moved. Idle and Walk last the same time, so the blend stays in step.
/// The Animator culls itself off screen (Cull Completely): no cost for civilians you cannot see.
/// </summary>
[RequireComponent(typeof(Animator))]
public class CivilianAnimator : MonoBehaviour
{
    public static readonly int SpeedId = Animator.StringToHash("Speed");
    public static readonly int RateId = Animator.StringToHash("AnimRate");

    [SerializeField] NavMeshAgent agent;
    [Tooltip("The speed (m/s) the Walk clip was authored for: its stride length / its duration.")]
    [SerializeField] float walkClipSpeed = 1.4f;
    [Tooltip("Slowest playback, so idle breathing keeps moving when standing still.")]
    [SerializeField] float minRate = 0.35f;
    [Tooltip("Smoothing of the speed fed to the Animator (1/s).")]
    [SerializeField] float response = 8f;

    Animator animator;
    float speed;

    public float Speed => speed;

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (!Guard.Assigned(this, agent, nameof(agent))) enabled = false;
        if (animator.runtimeAnimatorController == null)
        {
            Debug.LogError($"[CivilianAnimator] on '{name}': the Animator has no controller.", this);
            enabled = false;
        }
    }

    void Update()
    {
        float target = agent.velocity.magnitude;
        speed = Mathf.Lerp(speed, target, 1f - Mathf.Exp(-response * Time.deltaTime));
        animator.SetFloat(SpeedId, speed);
        animator.SetFloat(RateId, Mathf.Max(minRate, speed / walkClipSpeed));
    }
}
