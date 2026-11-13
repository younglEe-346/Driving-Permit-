using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0f, 3.5f, -7f);
    public float positionSmooth = 6f;
    public float rotationSmooth = 4f;

    void LateUpdate()
    {
        if (target == null) return;

        Quaternion yaw = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
        Vector3 wantedPos = target.position + yaw * offset;
        transform.position = Vector3.Lerp(transform.position, wantedPos, positionSmooth * Time.deltaTime);

        Vector3 lookAt = target.position + Vector3.up * 1f;
        Quaternion wantedRot = Quaternion.LookRotation(lookAt - transform.position);
        transform.rotation = Quaternion.Slerp(transform.rotation, wantedRot, rotationSmooth * Time.deltaTime);
    }
}