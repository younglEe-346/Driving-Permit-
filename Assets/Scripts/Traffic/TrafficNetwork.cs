using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The road network the AI cars drive on: a list of one-way lanes (polylines on the ground) and,
/// for each lane, the lanes it leads to. The editor builds it from the town's roads (Driving Permit >
/// Rebuild Town), so it always matches the asphalt. At run time it also knows which AI car is on
/// which lane, who holds each junction, and where the zebra crossings cut each lane.
/// </summary>
public class TrafficNetwork : MonoBehaviour
{
    [Serializable]
    public class Lane
    {
        [Tooltip("Points on the ground (x, z) in driving order, about 1 m apart on curves.")]
        public Vector2[] points;
        [Tooltip("Lanes this one leads to (index into Lanes).")]
        public int[] next;
        public float speedKmh = 50f;
        [Tooltip("Junction this lane crosses (-1 = a normal road lane). One AI car per junction at a time.")]
        public int junction = -1;
        [Tooltip("A STOP sign at the end of the lane: full stop at stopAt before going on.")]
        public bool stopSign;
        [Tooltip("A traffic light at the end of the lane (optional).")]
        public TrafficLight trafficLight;
        [Tooltip("Metres from the lane start to its stop line (STOP sign or traffic light).")]
        public float stopAt;
        [Tooltip("A turn through a junction or corner: -1 left, 0 straight / not a turn, +1 right (AI cars indicate).")]
        public int turn;
    }

    [Serializable]
    public struct Junction
    {
        public Vector2 centre;
        [Tooltip("An AI car waits while the player's car is inside this radius.")]
        public float radius;
    }

    [SerializeField] Lane[] lanes = Array.Empty<Lane>();
    [SerializeField] Junction[] junctions = Array.Empty<Junction>();
    [Tooltip("The player's car: AI cars give way to it at junctions.")]
    [SerializeField] CarState player;
    [SerializeField] float roadHeight = 0.6f;
    [Tooltip("Optional: AI cars light their lamps at night.")]
    [SerializeField] DayNightCycle dayNight;

    LanePath[] paths;
    List<AICar>[] carsOnLane;
    List<(ZebraCrossing zebra, float s)>[] zebras;

    public int LaneCount => lanes.Length;
    public float RoadHeight => roadHeight;
    public CarState Player => player;
    public bool IsNight => dayNight != null && dayNight.IsNight;
    public JunctionReservations Reservations { get; } = new JunctionReservations();

    public Lane Info(int lane) => lanes[lane];
    public LanePath Path(int lane) { Prepare(); return paths[lane]; }
    public IReadOnlyList<AICar> CarsOn(int lane) { Prepare(); return carsOnLane[lane]; }
    public IReadOnlyList<(ZebraCrossing zebra, float s)> ZebrasOn(int lane) { Prepare(); return zebras[lane]; }
    public Junction JunctionAt(int j) => junctions[j];

    void Awake()
    {
        Guard.Assigned(this, player, nameof(player));
        if (lanes.Length == 0) Debug.LogError($"[TrafficNetwork] on '{name}': no lanes (run Driving Permit > Rebuild Town).", this);
        Prepare();
    }

    void Start() => FindZebras();      // crossings register themselves in OnEnable

    void Prepare()
    {
        if (paths != null) return;
        paths = new LanePath[lanes.Length];
        carsOnLane = new List<AICar>[lanes.Length];
        zebras = new List<(ZebraCrossing, float)>[lanes.Length];
        for (int i = 0; i < lanes.Length; i++)
        {
            Vector2[] p = lanes[i].points;
            var xs = new float[p.Length];
            var zs = new float[p.Length];
            for (int k = 0; k < p.Length; k++) { xs[k] = p[k].x; zs[k] = p[k].y; }
            paths[i] = new LanePath(xs, zs);
            carsOnLane[i] = new List<AICar>(4);
            zebras[i] = new List<(ZebraCrossing, float)>();
        }
    }

    /// <summary>Where each lane enters a zebra crossing (sampled every metre, done once).</summary>
    void FindZebras()
    {
        Prepare();
        for (int i = 0; i < lanes.Length; i++)
        {
            zebras[i].Clear();
            LanePath path = paths[i];
            foreach (ZebraCrossing z in ZebraCrossing.All)
            {
                for (float s = 0f; s <= path.Length; s += 1f)
                {
                    path.Sample(s, out float x, out float zz, out _, out _);
                    if (!z.Contains(new Vector3(x, z.Center.y, zz), 0.5f)) continue;
                    zebras[i].Add((z, s));
                    break;
                }
            }
        }
    }

    /// <summary>Point on the road (at car-root height) at <paramref name="s"/> metres along a lane.</summary>
    public Vector3 PointOn(int lane, float s, out Vector3 direction)
    {
        Path(lane).Sample(s, out float x, out float z, out float dx, out float dz);
        direction = new Vector3(dx, 0f, dz);
        return new Vector3(x, roadHeight, z);
    }

    public void Enter(AICar car, int lane) { Prepare(); if (!carsOnLane[lane].Contains(car)) carsOnLane[lane].Add(car); }
    public void Exit(AICar car, int lane) { if (carsOnLane != null && lane >= 0 && lane < carsOnLane.Length) carsOnLane[lane].Remove(car); }

    /// <summary>Is the player's car inside junction <paramref name="j"/> (or about to drive into it)?</summary>
    public bool PlayerInJunction(int j)
    {
        if (player == null || j < 0 || j >= junctions.Length) return false;
        Junction jn = junctions[j];
        Vector3 p = player.Position;
        Vector2 toCentre = jn.centre - new Vector2(p.x, p.z);
        float d = toCentre.magnitude;
        if (d <= jn.radius) return true;
        // Approaching fast: within 2.5 s of the junction edge.
        Vector3 v = player.Velocity;
        float closing = d > 0.01f ? Vector2.Dot(new Vector2(v.x, v.z), toCentre / d) : 0f;
        return closing > 1f && d - jn.radius < closing * 2.5f;
    }

    /// <summary>Is the first <paramref name="metres"/> of a lane free of AI cars (room to leave a junction)?</summary>
    public bool HasRoomAtStart(int lane, float metres, AICar asking)
    {
        foreach (AICar c in CarsOn(lane))
            if (c != asking && c.DistanceAlong - c.HalfLength < metres) return false;
        return true;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (lanes == null) return;
        foreach (Lane l in lanes)
        {
            if (l.points == null) continue;
            Gizmos.color = l.junction >= 0 ? Color.yellow : (l.trafficLight != null ? Color.red : l.stopSign ? new Color(1f, 0.5f, 0f) : Color.cyan);
            for (int k = 1; k < l.points.Length; k++)
                Gizmos.DrawLine(new Vector3(l.points[k - 1].x, 0.3f, l.points[k - 1].y), new Vector3(l.points[k].x, 0.3f, l.points[k].y));
        }
    }
#endif
}
