using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Someone who walks over zebra crossings (the scripted pedestrian, the town civilians).</summary>
public interface IZebraWalker
{
    Vector3 Position { get; }
    Vector3 Velocity { get; }
}

/// <summary>
/// A zebra crossing. Knows who is walking on it, where and which way. Its local X axis points across
/// the road (the walking direction). Crossings list themselves in <see cref="All"/> so civilians
/// can find them without searching the scene.
/// <para>Also the pedestrians' manners: <see cref="MayStepOut"/> says when stepping out is safe, and
/// when the car has waited for the last walker it gets its turn (<see cref="carTurnSeconds"/>) before
/// anyone else steps out, so a waiting driver is never held up by an endless stream of walkers.</para>
/// </summary>
public class ZebraCrossing : RoadMarker
{
    static readonly List<ZebraCrossing> all = new List<ZebraCrossing>();
    public static IReadOnlyList<ZebraCrossing> All => all;

    [Tooltip("After the car waited for the last walker, nobody steps out for this long (s).")]
    [SerializeField] float carTurnSeconds = 7f;
    [Tooltip("The car counts as waiting when stopped this close to the crossing (m).")]
    [SerializeField] float waitingDistance = 18f;

    readonly List<IZebraWalker> walkers = new List<IZebraWalker>();
    readonly List<ZebraWalker> local = new List<ZebraWalker>();
    BoxCollider box;
    CarState lastCar;
    float carTurnUntil = -1f;

    public bool IsOccupied => walkers.Count > 0;
    public int WalkerCount => walkers.Count;
    public Vector3 Center => transform.position;
    /// <summary>Half the walking length (road width / 2).</summary>
    public float HalfLength => box != null ? box.size.x * 0.5f : 4f;
    /// <summary>Half the depth of the stripes, along the road.</summary>
    public float HalfDepth => box != null ? box.size.z * 0.5f : 1.5f;
    /// <summary>True while the car that waited gets to go first.</summary>
    public bool CarHasTurn => Time.time < carTurnUntil;

    protected override void Awake()
    {
        base.Awake();
        box = GetComponent<BoxCollider>();
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    /// <summary>Called by a walker when it steps onto / off the crossing.</summary>
    public void SetWalking(IZebraWalker walker, bool onCrossing)
    {
        if (onCrossing)
        {
            if (!walkers.Contains(walker)) walkers.Add(walker);
            return;
        }
        if (!walkers.Remove(walker)) return;
        if (walkers.Count == 0 && lastCar != null && IsWaiting(lastCar)) carTurnUntil = Time.time + carTurnSeconds;
    }

    /// <summary>The walkers in the crossing's frame (x across the road, vx along it).</summary>
    public IReadOnlyList<ZebraWalker> Walkers()
    {
        local.Clear();
        Vector3 right = transform.right;
        foreach (IZebraWalker w in walkers)
            local.Add(new ZebraWalker(transform.InverseTransformPoint(w.Position).x, Vector3.Dot(w.Velocity, right)));
        return local;
    }

    /// <summary>The car's centre across the road, in the crossing's frame (m).</summary>
    public float Across(Vector3 worldPoint) => transform.InverseTransformPoint(worldPoint).x;

    /// <summary>Is this world point over the crossing (ignoring height), with an extra margin?</summary>
    public bool Contains(Vector3 worldPoint, float margin = 0f)
    {
        Vector3 l = transform.InverseTransformPoint(worldPoint);
        Vector3 half = (box != null ? box.size : new Vector3(8f, 3f, 3f)) * 0.5f;
        return Mathf.Abs(l.x) <= half.x + margin && Mathf.Abs(l.z) <= half.z + margin;
    }

    /// <summary>A point on the pavement on the other side of the road from <paramref name="from"/>.</summary>
    public Vector3 OtherSide(Vector3 from)
    {
        float side = Vector3.Dot(from - Center, transform.right) >= 0f ? -1f : 1f;
        return Center + transform.right * side * (HalfLength + 1.2f);
    }

    /// <summary>
    /// May a pedestrian step onto the crossing now? Not while the car is on it, not in front of a car
    /// that could not stop comfortably, not while the car has its turn. A car on another road is ignored.
    /// </summary>
    public bool MayStepOut(CarState car)
    {
        if (car == null) return !CarHasTurn;
        lastCar = car;
        Vector3 l = transform.InverseTransformPoint(car.Position);
        bool onThisRoad = Mathf.Abs(l.x) <= HalfLength + 1f;
        if (!onThisRoad) return !CarHasTurn;
        bool onCrossing = Mathf.Abs(l.z) <= HalfDepth + 2.5f;            // the car's nose or tail is on the stripes
        Vector3 toCrossing = Center - car.Position;
        toCrossing.y = 0f;
        float distance = Mathf.Max(0f, toCrossing.magnitude - HalfDepth - 2.3f);
        Vector3 v = car.Velocity;
        v.y = 0f;
        float closing = toCrossing.sqrMagnitude > 0.01f ? Vector3.Dot(v, toCrossing.normalized) : 0f;
        return ZebraYield.MayStepOut(onCrossing, distance, closing, CarHasTurn);
    }

    /// <summary>Stopped (or creeping) on this road, close before the crossing: waiting for the walkers.</summary>
    bool IsWaiting(CarState car)
    {
        Vector3 l = transform.InverseTransformPoint(car.Position);
        return car.SpeedKmh < 5f && Mathf.Abs(l.x) <= HalfLength + 1f && Mathf.Abs(l.z) <= waitingDistance;
    }
}
