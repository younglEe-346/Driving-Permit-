using TMPro;
using UnityEngine;

/// <summary>
/// Shows the car's speed in km/h. Rewrites the text only when the shown value changes
/// (no new string every frame).
/// </summary>
public class SpeedDisplay : MonoBehaviour
{
    [SerializeField] CarState car;
    [SerializeField] TextMeshProUGUI label;

    int shownKmh = -1;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, label, nameof(label));
        if (!ok) enabled = false;
    }

    void Update()
    {
        int kmh = Mathf.RoundToInt(car.SpeedKmh);
        if (kmh == shownKmh) return;

        shownKmh = kmh;
        label.text = kmh.ToString();          // the unit is its own label under the number
    }
}
