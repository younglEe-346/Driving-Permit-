using UnityEngine;

/// <summary>
/// The controls card (top-left). Open when the session starts, folds itself away into a one-line
/// "F10 Controls" tab after a while or once you drive off, so it never covers the road; F10 opens
/// and closes it at any time (after that it stays the way you left it).
/// </summary>
public class HelpPanel : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] CarState car;
    [SerializeField] GameObject full;
    [SerializeField] GameObject collapsed;
    [Tooltip("Fold away after this many seconds...")]
    [SerializeField] float autoHideSeconds = 40f;
    [Tooltip("...or as soon as the car goes faster than this (km/h).")]
    [SerializeField] float autoHideKmh = 25f;

    bool open = true;
    bool userChose;
    float shownFor;

    public bool IsOpen => open;

    void Awake()
    {
        bool ok = Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, full, nameof(full))
                & Guard.Assigned(this, collapsed, nameof(collapsed));
        if (!ok) { enabled = false; return; }
        Apply();
    }

    void OnEnable() { if (session != null) session.HelpPressed += Toggle; }
    void OnDisable() { if (session != null) session.HelpPressed -= Toggle; }

    public void Toggle()
    {
        userChose = true;
        open = !open;
        Apply();
    }

    void Update()
    {
        if (userChose || !open) return;
        shownFor += Time.unscaledDeltaTime;
        if (shownFor > autoHideSeconds || car.SpeedKmh > autoHideKmh)
        {
            open = false;
            Apply();
        }
    }

    void Apply()
    {
        full.SetActive(open);
        collapsed.SetActive(!open);
    }
}
