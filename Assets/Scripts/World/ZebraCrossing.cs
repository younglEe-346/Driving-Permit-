/// <summary>A zebra crossing. Knows whether a pedestrian is walking on it.</summary>
public class ZebraCrossing : RoadMarker
{
    int walkers;

    public bool IsOccupied => walkers > 0;

    /// <summary>Called by a Pedestrian when it steps onto / off the crossing.</summary>
    public void SetWalking(bool onCrossing)
    {
        walkers += onCrossing ? 1 : -1;
        if (walkers < 0) walkers = 0;
    }
}
