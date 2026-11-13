using UnityEngine;
using TMPro;

public class SpeedDisplay : MonoBehaviour
{
    public Rigidbody car;
    public TextMeshProUGUI label;

    void Update()
    {
        if (car == null || label == null) return;

        float kmh = car.linearVelocity.magnitude * 3.6f;
        label.text = Mathf.RoundToInt(kmh) + " km/h";
    }
}