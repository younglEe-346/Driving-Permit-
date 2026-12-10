using TMPro;
using UnityEngine;

/// <summary>Shows "Now driving: TRUCK" for a few seconds after a vehicle switch (or why it was refused).</summary>
public class VehicleNameDisplay : MonoBehaviour
{
    [SerializeField] VehicleSwitcher switcher;
    [Tooltip("Optional: also announce the camera view (Tab).")]
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] TextMeshProUGUI label;
    [SerializeField] float showSeconds = 2.5f;

    float left;

    void Awake()
    {
        bool ok = Guard.Assigned(this, switcher, nameof(switcher)) & Guard.Assigned(this, label, nameof(label));
        if (!ok) { enabled = false; return; }
        label.text = "";
    }

    void OnEnable()
    {
        if (switcher == null) return;
        switcher.Switched += OnSwitched;
        switcher.Refused += OnRefused;
        if (cameraFollow != null) cameraFollow.ViewChanged += OnView;
    }

    void OnDisable()
    {
        if (switcher == null) return;
        switcher.Switched -= OnSwitched;
        switcher.Refused -= OnRefused;
        if (cameraFollow != null) cameraFollow.ViewChanged -= OnView;
    }

    void OnSwitched(string vehicle) => Show($"Now driving: {vehicle.ToUpperInvariant()}   <size=70%>(V to change)</size>", Color.white);
    void OnRefused(string why) => Show(why, new Color(1f, 0.75f, 0.2f));

    CameraFollow.View lastView;
    void OnView(CameraFollow.View view)
    {
        if (view == lastView) return;   // a vehicle switch re-applies the same view: stay quiet
        lastView = view;
        string what = view == CameraFollow.View.Driver ? "DRIVER'S SEAT" : view == CameraFollow.View.Front ? "FRONT" : "CHASE";
        Show($"Camera: {what}   <size=70%>(Tab to change)</size>", Color.white);
    }

    /// <summary>A short message in the same place (the radio station...).</summary>
    public void ShowMessage(string text) => Show(text, Color.white);

    void Show(string text, Color color)
    {
        if (DemoMode.On) return;   // no key tips on film
        label.text = text;
        label.color = color;
        left = showSeconds;
    }

    void Update()
    {
        if (left <= 0f) return;
        left -= Time.unscaledDeltaTime;
        if (left <= 0f) label.text = "";
    }
}
