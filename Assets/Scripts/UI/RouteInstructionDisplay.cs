using DrivingPermit.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The satnav panel under the minimap: an arrow (turned to show left / right / straight),
/// the distance to the next maneuver and what to do there. Text is only rebuilt when it changes.
/// </summary>
public class RouteInstructionDisplay : MonoBehaviour
{
    [SerializeField] RouteNavigator navigator;
    [SerializeField] TextMeshProUGUI distanceLabel;
    [SerializeField] TextMeshProUGUI instructionLabel;
    [Tooltip("Arrow pointing up; turned for left / right.")]
    [SerializeField] Image arrow;
    [Tooltip("Shown instead of the arrow for STOP, roundabout, caution and parking.")]
    [SerializeField] TextMeshProUGUI symbol;
    [SerializeField] Color normalColor = new Color(0.2f, 0.85f, 1f);
    [SerializeField] Color offRouteColor = new Color(1f, 0.55f, 0.1f);

    string lastDistance, lastInstruction;
    Maneuver lastManeuver = (Maneuver)(-1);
    bool lastOff;

    void Awake()
    {
        bool ok = Guard.Assigned(this, navigator, nameof(navigator))
                & Guard.Assigned(this, distanceLabel, nameof(distanceLabel))
                & Guard.Assigned(this, instructionLabel, nameof(instructionLabel))
                & Guard.Assigned(this, arrow, nameof(arrow))
                & Guard.Assigned(this, symbol, nameof(symbol));
        if (!ok) enabled = false;
    }

    void LateUpdate()
    {
        if (!navigator.Ready) return;

        string distance = navigator.Finished ? "" : RouteGuide.FormatDistance(navigator.DistanceToManeuver);
        if (distance != lastDistance) { distanceLabel.text = distance; lastDistance = distance; }

        string instruction = navigator.Instruction;
        if (instruction != lastInstruction) { instructionLabel.text = instruction; lastInstruction = instruction; }

        Maneuver m = navigator.NextManeuver;
        bool off = navigator.OffRoute;
        if (m == lastManeuver && off == lastOff) return;
        lastManeuver = m;
        lastOff = off;

        Color c = off ? offRouteColor : normalColor;
        arrow.color = c;
        symbol.color = c;
        string glyph = off ? "!" : m switch
        {
            Maneuver.Stop => "STOP",
            Maneuver.Roundabout => "O",
            Maneuver.Caution => "!",
            Maneuver.Park => "P",
            _ => "",
        };
        bool useArrow = glyph.Length == 0;
        arrow.enabled = useArrow;
        symbol.enabled = !useArrow;
        symbol.text = glyph;
        float angle = m == Maneuver.Left ? 90f : m == Maneuver.Right ? -90f : 0f;
        arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
    }
}
