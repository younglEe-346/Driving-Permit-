using UnityEngine;

/// <summary>
/// Rear lamps. The red lamps glow dimly while the headlights are on and brightly while you brake;
/// the white reverse lamps (optional) light up in reverse.
/// Emissive materials only, no real Light components: costs nothing on a low-end PC.
/// Materials are swapped only when a state changes, never every frame.
/// </summary>
public class TailLights : MonoBehaviour
{
    [Header("References")]
    [SerializeField] CarController controller;
    [SerializeField] Headlights headlights;

    [Header("Red rear lamps")]
    [SerializeField] Renderer[] rearLamps;
    [Tooltip("Dark red, no emission: lights off, not braking.")]
    [SerializeField] Material lampOff;
    [Tooltip("Dim red emission: headlights on.")]
    [SerializeField] Material tailOn;
    [Tooltip("Bright red emission: braking.")]
    [SerializeField] Material brakeOn;

    [Header("Reverse lamps (optional: leave the list empty to skip)")]
    [SerializeField] Renderer[] reverseLamps;
    [SerializeField] Material reverseOff;
    [SerializeField] Material reverseOn;

    enum Rear { Off, Tail, Brake }

    Rear rear = (Rear)(-1);     // "unknown", so the first Update applies a material
    int reverse = -1;           // -1 unknown, 0 off, 1 on

    public bool BrakeLampsOn => rear == Rear.Brake;

    void Awake()
    {
        bool ok = Guard.Assigned(this, controller, nameof(controller))
                & Guard.Assigned(this, headlights, nameof(headlights))
                & Guard.Assigned(this, lampOff, nameof(lampOff))
                & Guard.Assigned(this, tailOn, nameof(tailOn))
                & Guard.Assigned(this, brakeOn, nameof(brakeOn));
        if (rearLamps == null || rearLamps.Length == 0)
        {
            Debug.LogError($"[TailLights] on '{name}': field 'rearLamps' is empty in the Inspector.", this);
            ok = false;
        }
        if (reverseLamps != null && reverseLamps.Length > 0)
            ok &= Guard.Assigned(this, reverseOff, nameof(reverseOff))
                & Guard.Assigned(this, reverseOn, nameof(reverseOn));
        if (!ok) enabled = false;
    }

    void Update()
    {
        Rear wanted = controller.IsBraking ? Rear.Brake : headlights.IsOn ? Rear.Tail : Rear.Off;
        if (wanted != rear)
        {
            rear = wanted;
            Paint(rearLamps, rear == Rear.Brake ? brakeOn : rear == Rear.Tail ? tailOn : lampOff);
        }

        if (reverseLamps == null || reverseLamps.Length == 0) return;
        int wantedReverse = controller.IsReversing ? 1 : 0;
        if (wantedReverse != reverse)
        {
            reverse = wantedReverse;
            Paint(reverseLamps, reverse == 1 ? reverseOn : reverseOff);
        }
    }

    static void Paint(Renderer[] lamps, Material m)
    {
        foreach (Renderer r in lamps)
            if (r != null) r.sharedMaterial = m;
    }
}
