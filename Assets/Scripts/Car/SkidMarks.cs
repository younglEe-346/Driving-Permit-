using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Dark skid marks on the road while a tyre slides (hard braking, a handbrake turn, a sharp corner too fast).
/// One TrailRenderer per wheel, lying flat on the road; it only draws while that wheel skids.
/// Added to the player's car by <see cref="CarState"/>; picks up the wheels of whichever vehicle is active.
/// </summary>
public class SkidMarks : MonoBehaviour
{
    [SerializeField] float sideSlip = 0.5f;
    [SerializeField] float forwardSlip = 0.9f;
    [SerializeField] float fadeSeconds = 25f;

    readonly Dictionary<WheelCollider, TrailRenderer> trails = new Dictionary<WheelCollider, TrailRenderer>();
    Transform container;
    Material material;
    WheelCollider[] wheels;
    float rescan;

    void Update()
    {
        rescan -= Time.deltaTime;
        if (wheels == null || rescan <= 0f) { wheels = GetComponentsInChildren<WheelCollider>(false); rescan = 1f; }
        foreach (WheelCollider w in wheels)
        {
            if (w == null || !w.enabled) continue;
            bool skid = w.GetGroundHit(out WheelHit hit) && (Mathf.Abs(hit.sidewaysSlip) > sideSlip || hit.forwardSlip > forwardSlip)
                        && w.attachedRigidbody != null && w.attachedRigidbody.linearVelocity.sqrMagnitude > 9f;
            if (!trails.TryGetValue(w, out TrailRenderer t))
            {
                if (!skid) continue;
                t = Make();
                trails[w] = t;
            }
            if (skid)
            {
                t.transform.position = hit.point + Vector3.up * 0.025f;
                t.emitting = true;
            }
            else t.emitting = false;
        }
    }

    TrailRenderer Make()
    {
        if (container == null) container = new GameObject("Skid marks").transform;
        if (material == null)
        {
            material = new Material(Shader.Find("Sprites/Default")) { color = new Color(0.04f, 0.04f, 0.04f, 0.65f) };
        }
        var go = new GameObject("Skid");
        go.transform.SetParent(container, false);
        go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);       // the ribbon lies flat, facing up
        var t = go.AddComponent<TrailRenderer>();
        t.alignment = LineAlignment.TransformZ;
        t.time = fadeSeconds;
        t.startWidth = t.endWidth = 0.22f;
        t.minVertexDistance = 0.2f;
        t.material = material;
        t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        t.receiveShadows = false;
        t.emitting = false;
        return t;
    }

    void OnDestroy()
    {
        if (container != null) Destroy(container.gameObject);
    }
}
