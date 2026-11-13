using TMPro;
using UnityEngine;

/// <summary>Shows the current speed limit; turns red while the car is over it.</summary>
public class SpeedLimitDisplay : MonoBehaviour
{
    [SerializeField] SpeedLimitChecker limits;
    [SerializeField] CarState car;
    [SerializeField] TextMeshProUGUI label;
    [SerializeField] Color normalColor = Color.white;
    [SerializeField] Color overColor = new Color(1f, 0.3f, 0.3f);

    float limit;
    bool over;

    void Awake()
    {
        bool ok = Guard.Assigned(this, limits, nameof(limits))
                & Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, label, nameof(label));
        if (!ok) enabled = false;
    }

    void OnEnable() => limits.LimitChanged += Show;
    void OnDisable() { if (limits != null) limits.LimitChanged -= Show; }

    void Show(float limitKmh)
    {
        limit = limitKmh;
        label.text = $"LIMIT {limitKmh:0}";
    }

    void Update()
    {
        bool nowOver = limit > 0f && car.SpeedKmh > limit + 0.5f;
        if (nowOver == over) return;
        over = nowOver;
        label.color = over ? overColor : normalColor;
    }
}
