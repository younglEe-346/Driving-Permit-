using UnityEngine;

/// <summary>A few small dark birds circling over the town, flapping. Pure decoration (no colliders).</summary>
public class BirdFlock : MonoBehaviour
{
    [SerializeField] GameObject birdModel;
    [SerializeField] Material material;
    [SerializeField] Vector2 centre = new Vector2(0f, 150f);
    [SerializeField] int count = 12;
    [SerializeField] float radius = 110f;

    Transform[] birds;
    float[] phase, speed, height, rad;

    public int Count => birds != null ? birds.Length : 0;

    void Awake()
    {
        Guard.Present(this, birdModel, nameof(birdModel));
        Guard.Present(this, material, nameof(material));
    }

    void Start()
    {
        if (birdModel == null) { enabled = false; return; }
        birds = new Transform[count];
        phase = new float[count]; speed = new float[count]; height = new float[count]; rad = new float[count];
        var r = new System.Random(5);
        for (int i = 0; i < count; i++)
        {
            GameObject b = Instantiate(birdModel, transform);
            b.name = "Bird";
            foreach (Collider c in b.GetComponentsInChildren<Collider>()) Destroy(c);
            if (material != null) foreach (Renderer rd in b.GetComponentsInChildren<Renderer>()) rd.sharedMaterial = material;
            b.transform.localScale = Vector3.one * (1.6f + (float)r.NextDouble());
            birds[i] = b.transform;
            phase[i] = (float)r.NextDouble() * 6.28f;
            speed[i] = (0.08f + (float)r.NextDouble() * 0.08f) * (i % 2 == 0 ? 1f : -1f);
            height[i] = 28f + (float)r.NextDouble() * 30f;
            rad[i] = radius * (0.35f + (float)r.NextDouble() * 0.8f);
        }
    }

    void Update()
    {
        if (birds == null) return;
        float t = Time.time;
        for (int i = 0; i < birds.Length; i++)
        {
            float a = phase[i] + t * speed[i];
            Vector3 p = new Vector3(centre.x + Mathf.Cos(a) * rad[i], height[i] + Mathf.Sin(t * 0.7f + i) * 2f, centre.y + Mathf.Sin(a) * rad[i] * 0.7f);
            Vector3 fwd = new Vector3(-Mathf.Sin(a) * Mathf.Sign(speed[i]), 0f, Mathf.Cos(a) * 0.7f * Mathf.Sign(speed[i]));
            birds[i].SetPositionAndRotation(p, Quaternion.LookRotation(fwd) * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 9f + i * 2f) * 28f));
        }
    }
}
