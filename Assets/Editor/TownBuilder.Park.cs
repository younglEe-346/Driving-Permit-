using UnityEditor;
using UnityEngine;

/// <summary>Round 5: a town park north of the roundabout: a pond, winding paths for the civilians, benches and trees.</summary>
public static partial class TownBuilder
{
    static readonly Rect ParkArea = new Rect(-62f, 140f, 124f, 42f);

    static void BuildPark()
    {
        Transform p = Group("Park");
        var r = new System.Random(77);
        Vector2 pond = new Vector2(-24f, 160f);
        // pond: flat disc of water with a stone rim
        Prim(PrimitiveType.Cylinder, "Pond rim", p, new Vector3(pond.x, 0.02f, pond.y), new Vector3(27f, 0.01f, 21f), "Stone");
        Prim(PrimitiveType.Cylinder, "Pond water", p, new Vector3(pond.x, 0.035f, pond.y), new Vector3(25f, 0.01f, 19f), "Water");
        // paths (baked into the civilians' NavMesh with the pavements)
        Strip(walkways, "Park path", new Vector2(-56f, 150f), new Vector2(56f, 150f), 0f, 2.4f, 0.015f, "Sidewalk");
        Strip(walkways, "Park path", new Vector2(-56f, 176f), new Vector2(56f, 176f), 0f, 2.4f, 0.015f, "Sidewalk");
        Strip(walkways, "Park path", new Vector2(30f, 148f), new Vector2(30f, 186f), 0f, 2.4f, 0.015f, "Sidewalk");     // to the North Road pavement
        Strip(walkways, "Park path", new Vector2(-56f, 148f), new Vector2(-56f, 186f), 0f, 2.4f, 0.015f, "Sidewalk");
        // benches along the top path, facing the pond
        for (float x = -46f; x <= 46f; x += 23f)
        {
            Prim(PrimitiveType.Cube, "Bench seat", p, new Vector3(x, 0.45f, 147.6f), new Vector3(1.8f, 0.08f, 0.5f), "Pole");
            Prim(PrimitiveType.Cube, "Bench back", p, new Vector3(x, 0.75f, 147.35f), new Vector3(1.8f, 0.5f, 0.06f), "Pole");
        }
        // trees: scattered, kept off the pond and the paths
        for (int i = 0, placed = 0; placed < 34 && i < 300; i++)
        {
            float x = ParkArea.xMin + 3f + (float)r.NextDouble() * (ParkArea.width - 6f);
            float z = ParkArea.yMin + 3f + (float)r.NextDouble() * (ParkArea.height - 6f);
            if (Mathf.Abs(z - 150f) < 3.2f || Mathf.Abs(z - 176f) < 3.2f || Mathf.Abs(x - 30f) < 3.2f || Mathf.Abs(x + 56f) < 3.2f) continue;
            if (new Vector2(x - 8f, z - 163f).magnitude < 7f || (z > 168f && z < 176f && x > -52f && x < -28f)) continue;   // fountain, market stalls
            if (new Vector2((x - pond.x) / 15f, (z - pond.y) / 12f).sqrMagnitude < 1f) continue;
            Tree(p, new Vector3(x, 0f, z), r);
            placed++;
        }
    }
}
