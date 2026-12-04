using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Follows the car along the exam route (<see cref="RouteGuide"/>) and draws what is left of the
/// route as a line that only the minimap camera sees (its layer is hidden from the driving camera).
/// The instruction text and arrow are shown by <see cref="RouteInstructionDisplay"/>.
/// </summary>
public class RouteNavigator : MonoBehaviour
{
    [Serializable]
    public struct Step
    {
        [Tooltip("Point on the road (y is ignored). Put it in the lane the car drives in.")]
        public Vector3 position;
        [Tooltip("What to do here. None = the point only shapes the line.")]
        public Maneuver maneuver;
        [Tooltip("Shown to the driver while this is the next maneuver.")]
        public string text;
    }

    [SerializeField] CarState car;
    [SerializeField] Step[] route;
    [Tooltip("Draws the rest of the route (minimap layer only).")]
    [SerializeField] LineRenderer line;
    [Tooltip("Height of the line above the road, so roofs of cars do not hide it.")]
    [SerializeField] float lineHeight = 3f;
    [SerializeField] float reachRadius = 10f;
    [SerializeField] float offRouteDistance = 25f;
    [Tooltip("Shown once the end of the route is reached.")]
    [SerializeField] string finishedText = "Reverse into the coned bay, stop, pull the handbrake";

    RouteGuide guide;
    Vector3[] linePoints;

    public bool Ready => guide != null;
    /// <summary>The exam route, in order (demo autopilot).</summary>
    public System.Collections.Generic.IReadOnlyList<Step> Steps => route;
    public Maneuver NextManeuver => guide.Finished ? Maneuver.Park : guide.NextManeuver.Maneuver;
    public string Instruction => guide.OffRoute ? "Off route: return to the blue line"
                               : guide.Finished ? finishedText : guide.NextManeuver.Text;
    public float DistanceToManeuver => guide.DistanceToManeuver;
    public float RemainingDistance => guide.RemainingDistance;
    public bool OffRoute => guide.OffRoute;
    public bool Finished => guide.Finished;
    public int Segment => guide.Segment;

    /// <summary>Raised when the next maneuver changes (the car passed one, or re-joined the route).</summary>
    public event Action<Maneuver, string> ManeuverChanged;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car)) & Guard.Assigned(this, line, nameof(line));
        if (route == null || route.Length < 2)
        {
            Debug.LogError($"[RouteNavigator] on '{name}': field 'route' needs at least 2 steps.", this);
            ok = false;
        }
        if (!ok) { enabled = false; return; }

        var points = new RoutePoint[route.Length];
        for (int i = 0; i < route.Length; i++)
            points[i] = new RoutePoint(route[i].position.x, route[i].position.z, route[i].maneuver, route[i].text);
        guide = new RouteGuide(points, reachRadius, offRouteDistance);
        linePoints = new Vector3[route.Length + 1];
        line.useWorldSpace = true;
    }

    void Update()
    {
        int before = guide.NextManeuverIndex;
        bool wasFinished = guide.Finished;
        Vector3 p = car.Position;
        guide.Update(p.x, p.z);
        if (guide.NextManeuverIndex != before || guide.Finished != wasFinished)
            ManeuverChanged?.Invoke(NextManeuver, Instruction);
        DrawRemaining(p);
    }

    /// <summary>No route (free drive, missions): no line, no instructions.</summary>
    public void Hide()
    {
        enabled = false;
        if (line != null) { line.positionCount = 0; line.enabled = false; }
    }

    /// <summary>Line from the car through every point still ahead (no allocation: one array, reused).</summary>
    void DrawRemaining(Vector3 carPos)
    {
        if (guide.Finished) { line.positionCount = 0; return; }
        int n = 0;
        linePoints[n++] = new Vector3(carPos.x, lineHeight, carPos.z);
        for (int i = guide.Segment + 1; i < route.Length; i++)
            linePoints[n++] = new Vector3(route[i].position.x, lineHeight, route[i].position.z);
        line.positionCount = n;
        line.SetPositions(linePoints);
    }
}
