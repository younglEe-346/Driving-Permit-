using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Knows the speed limit that applies to the car, like on a real road:
    /// a limit holds from its sign until the next sign. While the car is inside one or
    /// more zones, the most recently entered one wins. In the gaps between zones (junction
    /// boxes, roundabout) the last limit stays in force. Before any zone: the default limit.
    /// </summary>
    public sealed class SpeedZoneTracker
    {
        readonly List<KeyValuePair<object, float>> active = new List<KeyValuePair<object, float>>();
        float lastLimitKmh;

        public SpeedZoneTracker(float defaultLimitKmh) => lastLimitKmh = defaultLimitKmh;

        public float CurrentLimitKmh => active.Count > 0 ? active[active.Count - 1].Value : lastLimitKmh;

        public void Enter(object zone, float limitKmh)
        {
            Remove(zone);
            active.Add(new KeyValuePair<object, float>(zone, limitKmh));
            lastLimitKmh = limitKmh;
        }

        public void Exit(object zone)
        {
            Remove(zone);
            if (active.Count > 0) lastLimitKmh = active[active.Count - 1].Value;
        }

        void Remove(object zone)
        {
            for (int i = active.Count - 1; i >= 0; i--)
                if (ReferenceEquals(active[i].Key, zone)) active.RemoveAt(i);
        }
    }
}
