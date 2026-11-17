using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Puts the AI cars on the road at the start: random straight lanes, away from the player and
/// from each other. A car that has been stuck for a long time far from the player (a jam the player
/// cannot see) is quietly moved somewhere else, so the town never locks up.
/// </summary>
public class TrafficSpawner : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;
    [Tooltip("Car prefabs with an AICar component (one per colour); picked in turn.")]
    [SerializeField] AICar[] prefabs;
    [Range(0, 40)] [SerializeField] int count = 12;
    [SerializeField] int seed = 7;
    [Tooltip("No car appears closer than this to the player's car.")]
    [SerializeField] float minPlayerDistance = 45f;
    [Tooltip("Minimum distance between two cars when they appear.")]
    [SerializeField] float minSpacing = 25f;
    [Header("Unsticking")]
    [SerializeField] float stuckSeconds = 40f;
    [SerializeField] float unstickMinPlayerDistance = 70f;
    [SerializeField] float checkInterval = 2f;

    readonly List<AICar> cars = new List<AICar>();
    System.Random random;
    float checkLeft;

    public IReadOnlyList<AICar> Cars => cars;
    public IReadOnlyList<AICar> Prefabs => prefabs;
    public int Relocated { get; private set; }

    void Awake()
    {
        bool ok = Guard.Assigned(this, network, nameof(network));
        if (prefabs == null || prefabs.Length == 0)
        {
            Debug.LogError($"[TrafficSpawner] on '{name}': field 'prefabs' is empty in the Inspector.", this);
            ok = false;
        }
        if (!ok) enabled = false;
        random = new System.Random(seed);
    }

    void Start()
    {
        for (int i = 0; i < count; i++)
        {
            AICar prefab = prefabs[i % prefabs.Length];
            AICar car = Instantiate(prefab, transform);
            car.name = $"AI car {i + 1} ({prefab.name})";
            if (!Place(car)) { Destroy(car.gameObject); continue; }
            cars.Add(car);
        }
    }

    void Update()
    {
        checkLeft -= Time.deltaTime;
        if (checkLeft > 0f) return;
        checkLeft = checkInterval;
        Vector3 player = network.Player != null ? network.Player.Position : new Vector3(1e6f, 0f, 1e6f);
        foreach (AICar car in cars)
        {
            if (car == null || car.WaitingSeconds < stuckSeconds) continue;
            if (Flat(car.transform.position - player) < unstickMinPlayerDistance) continue;
            if (Place(car)) Relocated++;
        }
    }

    /// <summary>Put a car on a random free spot of an ordinary lane. False if no spot was found.</summary>
    bool Place(AICar car)
    {
        Vector3 player = network.Player != null ? network.Player.Position : new Vector3(1e6f, 0f, 1e6f);
        for (int attempt = 0; attempt < 60; attempt++)
        {
            int lane = random.Next(network.LaneCount);
            TrafficNetwork.Lane info = network.Info(lane);
            float length = network.Path(lane).Length;
            if (info.junction >= 0 || length < 30f) continue;
            float s = 8f + (float)random.NextDouble() * (length - 25f);
            Vector3 p = network.PointOn(lane, s, out _);
            if (Flat(p - player) < minPlayerDistance) continue;
            bool free = true;
            foreach (AICar other in cars)
                if (other != null && other != car && Flat(other.transform.position - p) < minSpacing) { free = false; break; }
            if (!free) continue;
            car.Init(network, lane, s, random.Next(), startSpeed: 0f);
            return true;
        }
        return false;
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
