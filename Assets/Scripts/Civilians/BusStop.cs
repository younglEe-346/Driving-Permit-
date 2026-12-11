using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A bus shelter's queue: a few civilians wait on the pavement in front of it, facing the road.
/// They stay there (and come back after a scare from a horn or a fast car).
/// </summary>
public class BusStop : MonoBehaviour
{
    [SerializeField] CarState car;
    [SerializeField] int count = 3;
    [Tooltip("Direction the queue faces (towards the road).")]
    [SerializeField] Vector3 facing = Vector3.back;

    public int Waiting { get; private set; }

    void Awake()
    {
        Guard.Present(this, car, nameof(car));
    }

    void Start()
    {
        var spawner = FindFirstObjectByType<CivilianSpawner>();
        if (spawner == null || spawner.Prefabs == null || spawner.Prefabs.Length == 0 || car == null) return;
        Vector3 along = Vector3.Cross(Vector3.up, facing.normalized);
        var rng = new System.Random(Mathf.RoundToInt(transform.position.x * 31f + transform.position.z));
        for (int i = 0; i < count; i++)
        {
            Vector3 want = transform.position + along * ((i - (count - 1) * 0.5f) * 1.1f);
            if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
            GameObject prefab = spawner.Prefabs[rng.Next(spawner.Prefabs.Length)];
            Quaternion look = Quaternion.LookRotation(facing, Vector3.up) * Quaternion.Euler(0f, (float)(rng.NextDouble() - 0.5) * 30f, 0f);
            GameObject go = Instantiate(prefab, hit.position, look, spawner.transform);
            go.name = $"Waiting civilian {Waiting + 1}";
            var c = go.GetComponent<Civilian>();
            c.Init(car, 5000 + i * 13 + Mathf.RoundToInt(transform.position.x));
            c.StandAt(hit.position, look);
            Waiting++;
        }
    }
}
