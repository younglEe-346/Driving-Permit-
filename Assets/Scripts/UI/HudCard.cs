using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The dark rounded card behind a HUD label: shown only while the label has text, optionally as wide
/// as the text (so short and long messages both look right), with an accent bar in the text colour
/// (yellow minor fault, red serious fault). Works on whatever label other scripts write to.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class HudCard : MonoBehaviour
{
    [SerializeField] TextMeshProUGUI label;
    [SerializeField] Image background;
    [Tooltip("Optional bar on the left, coloured like the text.")]
    [SerializeField] Image accent;
    [SerializeField] bool fitWidth = true;
    [Tooltip("Space between the card edge and the text (x left/right, y top/bottom), pixels at 1080p.")]
    [SerializeField] Vector2 padding = new Vector2(22f, 10f);
    [SerializeField] float minWidth = 120f;
    [SerializeField] float maxWidth = 900f;
    [Tooltip("Centred card: keep this much of the screen free on each side (for the corner panels). 0 = off.")]
    [SerializeField] float sideMargin;
    [Tooltip("Corner card: stop this far short of the screen centre (for the centre panels). 0 = off.")]
    [SerializeField] float centreGap;

    RectTransform rt;
    string shownText;
    Color shownColor;
    float shownSpace;
    bool first = true;

    void Awake()
    {
        rt = (RectTransform)transform;
        bool ok = Guard.Assigned(this, label, nameof(label)) & Guard.Assigned(this, background, nameof(background));
        if (!ok) enabled = false;
    }

    void LateUpdate()
    {
        float space = Available();
        if (!first && label.text == shownText && label.color == shownColor && Mathf.Approximately(space, shownSpace)) return;
        first = false;
        shownText = label.text;
        shownColor = label.color;
        shownSpace = space;
        bool on = !string.IsNullOrEmpty(shownText);
        background.enabled = on;
        if (accent != null)
        {
            accent.enabled = on;
            accent.color = new Color(shownColor.r, shownColor.g, shownColor.b, 1f);
        }
        if (!on || !fitWidth) return;
        float inner = space - 2f * padding.x - AccentWidth;
        // measure at the full font size: an auto-sized label that shrank once would otherwise keep the card narrow
        bool auto = label.enableAutoSizing;
        float size = label.fontSize;
        if (auto) { label.enableAutoSizing = false; label.fontSize = label.fontSizeMax; }
        float textWidth = label.GetPreferredValues(shownText, inner, 10000f).x;
        if (auto) { label.fontSize = size; label.enableAutoSizing = true; }
        // on a narrow screen the card stops at the space it has and the label (auto-size) shrinks to fit
        rt.sizeDelta = new Vector2(Mathf.Clamp(textWidth + 2f * padding.x + AccentWidth, Mathf.Min(minWidth, space), space), rt.sizeDelta.y);
    }

    /// <summary>The widest this card may be on the current screen.</summary>
    float Available()
    {
        var parent = rt.parent as RectTransform;
        if (parent == null) return maxWidth;
        float w = parent.rect.width, space = maxWidth;
        if (sideMargin > 0f) space = Mathf.Min(space, w - 2f * sideMargin);
        if (centreGap > 0f) space = Mathf.Min(space, w * 0.5f - Mathf.Abs(rt.anchoredPosition.x) - centreGap);
        return Mathf.Max(space, 60f);
    }

    float AccentWidth => accent != null ? ((RectTransform)accent.transform).sizeDelta.x : 0f;
}
