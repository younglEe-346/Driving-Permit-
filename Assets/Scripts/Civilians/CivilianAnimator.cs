using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Feeds a civilian's Animator from whatever moves it, so the feet never slide:
///   * a wandering civilian: its NavMeshAgent (velocity);
///   * the scripted zebra-crossing pedestrian: its <see cref="Pedestrian"/> (walking speed).
/// "Speed" (m/s) drives a 1D blend tree: Idle at 0, Walk from 0.6. "AnimRate" plays the walk cycle
/// at speed / walkClipSpeed, so one stride always covers exactly the ground the person moved.
/// Idle and Walk last the same time, so the blend stays in step.
/// The Animator culls itself off screen (Cull Completely): no cost for civilians you cannot see.
/// </summary>
[RequireComponent(typeof(Animator))]
public class CivilianAnimator : MonoBehaviour
{
    public static readonly int SpeedId = Animator.StringToHash("Speed");
    public static readonly int RateId = Animator.StringToHash("AnimRate");

    [Tooltip("What moves a wandering civilian (leave empty for the scripted pedestrian).")]
    [SerializeField] NavMeshAgent agent;
    [Tooltip("What moves the scripted zebra-crossing pedestrian (leave empty for a wandering civilian).")]
    [SerializeField] Pedestrian pedestrian;
    [Tooltip("The speed (m/s) the Walk clip covers at this person's size: stride length / clip duration.")]
    [SerializeField] float walkClipSpeed = 1.4f;
    [Tooltip("Speed set from a script (ExternalSpeed) instead of an agent or the zebra pedestrian.")]
    [SerializeField] bool external;
    /// <summary>With 'external' on: the speed to animate, m/s.</summary>
    public float ExternalSpeed;
    [Tooltip("Slowest playback, so idle breathing keeps moving when standing still.")]
    [SerializeField] float minRate = 0.35f;
    [Tooltip("Smoothing of the speed fed to the Animator (1/s).")]
    [SerializeField] float response = 8f;

    Animator animator;
    float speed;

    public float Speed => speed;
    public float WalkClipSpeed => walkClipSpeed;

    void Awake()
    {
        animator = GetComponent<Animator>();
        if (agent == null && pedestrian == null && !external)
        {
            Debug.LogError($"[CivilianAnimator] on '{name}': assign 'agent' or 'pedestrian' in the Inspector.", this);
            enabled = false;
        }
        if (animator.runtimeAnimatorController == null)
        {
            Debug.LogError($"[CivilianAnimator] on '{name}': the Animator has no controller.", this);
            enabled = false;
        }
    }

    void Update()
    {
        float target = external ? ExternalSpeed : agent != null ? agent.velocity.magnitude : pedestrian.Speed;
        speed = Mathf.Lerp(speed, target, 1f - Mathf.Exp(-response * Time.deltaTime));
        animator.SetFloat(SpeedId, speed);
        animator.SetFloat(RateId, Mathf.Max(minRate, speed / walkClipSpeed));
    }
}
