using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Puts civilians on the pavements when the scene starts: random points snapped to the NavMesh,
/// spread over the town. Lower <see cref="count"/> for a very weak PC.
/// </summary>
public class CivilianSpawner : MonoBehaviour
{
    [SerializeField] CarState car;
    [SerializeField] GameObject[] prefabs;
    [SerializeField] int count = 28;
    [Tooltip("Town area to spawn in (x, z, width, depth).")]
    [SerializeField] Rect area = new Rect(-190f, -160f, 380f, 280f);
    [Tooltip("Keep this far from the car's start so nobody spawns in front of it.")]
    [SerializeField] float clearRadiusAroundCar = 15f;
    [SerializeField] int seed = 2026;

    public int Spawned { get; private set; }
    /// <summary>The civilian prefabs (tests spawn one on demand).</summary>
    public GameObject[] Prefabs => prefabs;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car));
        if (prefabs == null || prefabs.Length == 0)
        {
            Debug.LogError($"[CivilianSpawner] on '{name}': field 'prefabs' is empty in the Inspector.", this);
            ok = false;
        }
        if (!ok) enabled = false;
    }

    void Start()
    {
        var rng = new System.Random(seed);
        for (int i = 0, tries = 0; i < count && tries < count * 30; tries++)
        {
            var p = new Vector3(area.x + (float)rng.NextDouble() * area.width, 0f,
                                area.y + (float)rng.NextDouble() * area.height);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;
            if (Vector3.Distance(hit.position, car.Position) < clearRadiusAroundCar) continue;
            bool onCrossing = false;
            foreach (ZebraCrossing z in ZebraCrossing.All) onCrossing |= z.Contains(hit.position, 1f);
            if (onCrossing) continue;

            GameObject prefab = prefabs[rng.Next(prefabs.Length)];
            GameObject go = Instantiate(prefab, hit.position, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), transform);
            go.name = $"Civilian {i + 1}";
            go.GetComponent<Civilian>().Init(car, seed + i * 7919);
            i++;
            Spawned = i;
        }
        if (Spawned == 0) Debug.LogError("[CivilianSpawner] no NavMesh found: bake it with Rebuild Town.", this);
    }
}
