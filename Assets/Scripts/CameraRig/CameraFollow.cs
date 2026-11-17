using UnityEngine;

/// <summary>
/// Third-person follow camera (yaw only). Uses exponential smoothing, which gives the
/// same result at 30 and 144 fps (plain Lerp(a, b, k * deltaTime) does not).
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [SerializeField] Transform target;
    [SerializeField] Vector3 offset = new Vector3(0f, 3.5f, -7f);
    [SerializeField] float lookHeight = 1f;
    [SerializeField] float positionSmooth = 6f;
    [SerializeField] float rotationSmooth = 4f;

    void Awake()
    {
        Guard.Assigned(this, target, nameof(target));
    }

    /// <summary>A bigger or smaller vehicle: move the camera further back / closer.</summary>
    public void SetView(Vector3 newOffset, float newLookHeight)
    {
        offset = newOffset;
        lookHeight = newLookHeight;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        float posT = 1f - Mathf.Exp(-positionSmooth * dt);
        float rotT = 1f - Mathf.Exp(-rotationSmooth * dt);

        Quaternion yaw = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
        Vector3 wantedPos = target.position + yaw * offset;
        transform.position = Vector3.Lerp(transform.position, wantedPos, posT);

        Vector3 lookAt = target.position + Vector3.up * lookHeight;
        Quaternion wantedRot = Quaternion.LookRotation(lookAt - transform.position);
        transform.rotation = Quaternion.Slerp(transform.rotation, wantedRot, rotT);
    }
}
