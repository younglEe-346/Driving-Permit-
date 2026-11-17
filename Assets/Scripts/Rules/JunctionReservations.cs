using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// One AI car at a time inside a junction: a car reserves the junction before it drives in and
    /// frees it when it is out, so AI cars never cross each other's path. Cheap (a dictionary) and
    /// deadlock-free: a car only ever waits for a junction, never while holding one it has not entered.
    /// </summary>
    public sealed class JunctionReservations
    {
        readonly Dictionary<int, object> owners = new Dictionary<int, object>();

        /// <summary>Reserve <paramref name="junction"/> for <paramref name="owner"/>. True if it is free or already theirs.</summary>
        public bool TryEnter(int junction, object owner)
        {
            if (owners.TryGetValue(junction, out object current)) return ReferenceEquals(current, owner);
            owners[junction] = owner;
            return true;
        }

        /// <summary>Free the junction (only its owner can).</summary>
        public void Leave(int junction, object owner)
        {
            if (owners.TryGetValue(junction, out object current) && ReferenceEquals(current, owner))
                owners.Remove(junction);
        }

        /// <summary>Free everything an owner holds (a car that was destroyed or teleported).</summary>
        public void LeaveAll(object owner)
        {
            var mine = new List<int>();
            foreach (var kv in owners) if (ReferenceEquals(kv.Value, owner)) mine.Add(kv.Key);
            foreach (int j in mine) owners.Remove(j);
        }

        public bool IsFree(int junction) => !owners.ContainsKey(junction);
        public int Count => owners.Count;
    }
}
