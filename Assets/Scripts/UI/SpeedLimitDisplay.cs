using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shows the current speed limit in the roundel; the speed turns red while the car is over it.</summary>
public class SpeedLimitDisplay : MonoBehaviour
{
    [SerializeField] SpeedLimitChecker limits;
    [SerializeField] CarState car;
    [Tooltip("The number inside the speed-limit roundel.")]
    [SerializeField] TextMeshProUGUI label;
    [Tooltip("Optional: the speed readout, tinted red while over the limit.")]
    [SerializeField] Graphic speedReadout;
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
        label.text = $"{limitKmh:0}";
    }

    void Update()
    {
        bool nowOver = limit > 0f && car.SpeedKmh > limit + 0.5f;
        if (nowOver == over) return;
        over = nowOver;
        if (speedReadout != null) speedReadout.color = over ? overColor : normalColor;
    }
}
