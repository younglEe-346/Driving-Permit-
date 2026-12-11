using UnityEngine;

/// <summary>
/// Film camera for the demo video: takes the main camera from <see cref="CameraFollow"/> for
/// orbits, drone moves, fixed roadside shots and fly-throughs, then hands it back.
/// </summary>
public class DemoCamera : MonoBehaviour
{
    enum Shot { None, Orbit, Fixed, Path, Drone }

    Camera cam;
    CameraFollow follow;
    Shot shot;
    Transform target;
    Vector3 centre, a, b, lookA, lookB;
    float radius, height, degPerSec, angle, t0, duration, fov = 50f, droneBack, droneUp, droneSide;
    Vector3 smoothPos;
    Quaternion smoothRot;
    bool first;

    public bool Active => shot != Shot.None;

    void Bind()
    {
        cam = Camera.main;
        follow = cam != null ? cam.GetComponent<CameraFollow>() : null;
    }

    void Take()
    {
        if (cam == null) Bind();
        if (follow != null) follow.enabled = false;
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.3f;
        first = true;
    }

    /// <summary>Circle round a point (or a moving target) looking at it.</summary>
    public void Orbit(Vector3 point, Transform movingTarget, float r, float h, float degreesPerSecond, float startAngle, float fieldOfView = 50f)
    {
        shot = Shot.Orbit; centre = point; target = movingTarget; radius = r; height = h;
        degPerSec = degreesPerSecond; angle = startAngle; fov = fieldOfView;
        Take();
    }

    /// <summary>A still camera at <paramref name="position"/> that keeps the target in view (a roadside shot).</summary>
    public void Fixed(Vector3 position, Transform watch, Vector3 lookOffset, float fieldOfView = 45f)
    {
        shot = Shot.Fixed; a = position; target = watch; lookA = lookOffset; fov = fieldOfView;
        Take();
    }

    /// <summary>Glide from (pos a, looking at lookA) to (pos b, looking at lookB) in <paramref name="seconds"/>.</summary>
    public void Glide(Vector3 fromPos, Vector3 fromLook, Vector3 toPos, Vector3 toLook, float seconds, float fieldOfView = 50f)
    {
        shot = Shot.Path; a = fromPos; b = toPos; lookA = fromLook; lookB = toLook; duration = Mathf.Max(0.1f, seconds);
        t0 = Time.time; fov = fieldOfView;
        Take();
    }

    /// <summary>Follow the target from above and behind, like a drone.</summary>
    public void Drone(Transform watch, float back, float up, float side = 0f, float fieldOfView = 55f)
    {
        shot = Shot.Drone; target = watch; droneBack = back; droneUp = up; droneSide = side; fov = fieldOfView;
        Take();
    }

    /// <summary>Give the camera back to the game's own views.</summary>
    public void Release(CameraFollow.View view = CameraFollow.View.Chase)
    {
        shot = Shot.None;
        if (cam == null) Bind();
        if (cam != null) FromTheAir(false);
        if (follow != null) { follow.enabled = true; follow.Select(view); }
    }

    void LateUpdate()
    {
        if (shot == Shot.None || cam == null) return;
        Vector3 pos = cam.transform.position;
        Quaternion rot = cam.transform.rotation;
        switch (shot)
        {
            case Shot.Orbit:
            {
                angle += degPerSec * Time.deltaTime;
                Vector3 c = target != null ? target.position : centre;
                float r = angle * Mathf.Deg2Rad;
                pos = c + new Vector3(Mathf.Sin(r) * radius, height, Mathf.Cos(r) * radius);
                rot = Quaternion.LookRotation(c + Vector3.up * 1f - pos);
                break;
            }
            case Shot.Fixed:
                pos = a;
                rot = Quaternion.LookRotation((target != null ? target.position : centre) + lookA - pos);
                break;
            case Shot.Path:
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.time - t0) / duration));
                pos = Vector3.Lerp(a, b, k);
                rot = Quaternion.LookRotation(Vector3.Lerp(lookA, lookB, k) - pos);
                break;
            }
            case Shot.Drone:
            {
                if (target == null) break;
                Vector3 f = target.forward; f.y = 0f; f.Normalize();
                Vector3 s = Vector3.Cross(Vector3.up, f);
                Vector3 want = target.position - f * droneBack + Vector3.up * droneUp + s * droneSide;
                pos = first ? want : Vector3.Lerp(smoothPos, want, 1f - Mathf.Exp(-3f * Time.deltaTime));
                rot = Quaternion.LookRotation(target.position + f * (droneBack < 0f ? -7f : 6f) - pos);   // in front: look back past the car
                break;
            }
        }
        if (shot != Shot.Drone || first) smoothPos = pos;
        else smoothPos = pos;
        if (!first && shot == Shot.Drone) rot = Quaternion.Slerp(smoothRot, rot, 1f - Mathf.Exp(-4f * Time.deltaTime));
        smoothRot = rot;
        first = false;
        cam.transform.SetPositionAndRotation(pos, rot);
        // up high, or out beyond the island's edge looking back at it (the rock underneath is seen from low down)
        FromTheAir(pos.y >= 30f || new Vector2(pos.x, pos.z - 40f).magnitude > 500f);
    }

    float streetFarClip;   // the game's own draw distance, kept while the camera is up high

    // Fog and draw distance are made for street level. From the air the fog greys out the island, the
    // short draw distance slices its far side off and the sky below it is fog grey: clear all three.
    void FromTheAir(bool air)
    {
        RenderSettings.fog = !air;
        if (air)
        {
            if (streetFarClip <= 0f) streetFarClip = cam.farClipPlane;
            cam.farClipPlane = 2500f;
            Material sky = RenderSettings.skybox;
            // DayNightCycle puts its own colour back every frame, so this lasts only as long as the shot
            if (sky != null && sky.HasProperty("_GroundColor"))
                sky.SetColor("_GroundColor", new Color(0.52f, 0.70f, 0.93f) * Mathf.Clamp01(RenderSettings.fogColor.grayscale / 0.65f));
        }
        else if (streetFarClip > 0f)
        {
            cam.farClipPlane = streetFarClip;
            streetFarClip = 0f;
        }
    }
}
