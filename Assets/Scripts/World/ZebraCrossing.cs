using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A zebra crossing. Knows whether a pedestrian is walking on it. Its local X axis points across
/// the road (the walking direction). Crossings list themselves in <see cref="All"/> so civilians
/// can find them without searching the scene.
/// </summary>
public class ZebraCrossing : RoadMarker
{
    static readonly List<ZebraCrossing> all = new List<ZebraCrossing>();
    public static IReadOnlyList<ZebraCrossing> All => all;

    int walkers;
    BoxCollider box;

    public bool IsOccupied => walkers > 0;
    public Vector3 Center => transform.position;
    /// <summary>Half the walking length (road width / 2).</summary>
    public float HalfLength => box != null ? box.size.x * 0.5f : 4f;

    protected override void Awake()
    {
        base.Awake();
        box = GetComponent<BoxCollider>();
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    /// <summary>Called by a Pedestrian or Civilian when it steps onto / off the crossing.</summary>
    public void SetWalking(bool onCrossing)
    {
        walkers += onCrossing ? 1 : -1;
        if (walkers < 0) walkers = 0;
    }

    /// <summary>Is this world point over the crossing (ignoring height), with an extra margin?</summary>
    public bool Contains(Vector3 worldPoint, float margin = 0f)
    {
        Vector3 local = transform.InverseTransformPoint(worldPoint);
        Vector3 half = (box != null ? box.size : new Vector3(8f, 3f, 3f)) * 0.5f;
        return Mathf.Abs(local.x) <= half.x + margin && Mathf.Abs(local.z) <= half.z + margin;
    }

    /// <summary>A point on the pavement on the other side of the road from <paramref name="from"/>.</summary>
    public Vector3 OtherSide(Vector3 from)
    {
        float side = Vector3.Dot(from - Center, transform.right) >= 0f ? -1f : 1f;
        return Center + transform.right * side * (HalfLength + 1.2f);
    }
}
