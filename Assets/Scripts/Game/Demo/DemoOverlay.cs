using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Titles drawn over the game for the demo video, in the HUD's own font: a full-screen chapter
/// card (number, title, one line) and a feature label (a small card at the top: what you are
/// looking at). Also hides and shows the game HUD for clean film shots.
/// </summary>
public class DemoOverlay : MonoBehaviour
{
    static readonly Color Accent = new Color(1f, 0.78f, 0.2f);
    static readonly Color Ink = new Color(0.03f, 0.05f, 0.08f, 0.86f);

    Canvas canvas;
    CanvasGroup cardGroup, labelGroup;
    TextMeshProUGUI cardNumber, cardTitle, cardLine, labelTitle, labelLine;
    RectTransform labelRect;
    float cardTarget, labelTarget;
    TMP_FontAsset font;
    Image veil;

    void Awake()
    {
        var any = FindFirstObjectByType<TextMeshProUGUI>();
        font = any != null ? any.font : null;
        var go = new GameObject("Demo overlay", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // chapter card: dark veil, accent bar, number, title, line
        var card = Panel("Chapter card", go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.82f));
        cardGroup = card.gameObject.AddComponent<CanvasGroup>();
        veil = card.GetComponent<Image>();
        Panel("Bar", card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-560f, 6f), new Vector2(120f, 6f), Accent);
        cardNumber = Text("Number", card, new Vector2(-560f, 30f), new Vector2(1120f, 60f), 34f, Accent, TextAlignmentOptions.BottomLeft);
        cardNumber.characterSpacing = 12f;
        cardTitle = Text("Title", card, new Vector2(-560f, -110f), new Vector2(1120f, 110f), 92f, Color.white, TextAlignmentOptions.TopLeft);
        cardTitle.fontStyle = FontStyles.Bold;
        cardLine = Text("Line", card, new Vector2(-560f, -200f), new Vector2(1120f, 80f), 36f, new Color(0.8f, 0.85f, 0.9f), TextAlignmentOptions.TopLeft);
        cardGroup.alpha = 0f;

        // feature label: small card at the top centre
        var label = Panel("Feature label", go.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-380f, -128f), new Vector2(760f, 104f), Ink);
        labelRect = label;
        labelGroup = label.gameObject.AddComponent<CanvasGroup>();
        Panel("Accent", label, new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(8f, 0f), Accent);
        labelTitle = Text("Title", label, new Vector2(28f, 48f), new Vector2(720f, 46f), 34f, Accent, TextAlignmentOptions.BottomLeft, true);
        labelTitle.fontStyle = FontStyles.Bold;
        labelLine = Text("Line", label, new Vector2(28f, 10f), new Vector2(720f, 40f), 25f, Color.white, TextAlignmentOptions.TopLeft, true);
        labelGroup.alpha = 0f;
    }

    RectTransform Panel(string n, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color c)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = Vector2.zero;
        r.anchoredPosition = pos; r.sizeDelta = size;
        var img = go.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return r;
    }

    TextMeshProUGUI Text(string n, Transform parent, Vector2 pos, Vector2 size, float fontSize, Color c, TextAlignmentOptions align, bool bottomLeftAnchor = false)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = bottomLeftAnchor ? Vector2.zero : new Vector2(0.5f, 0.5f);
        r.pivot = Vector2.zero;
        r.anchoredPosition = pos; r.sizeDelta = size;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = fontSize; t.color = c; t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }

    /// <summary>Full-screen chapter card.</summary>
    public void Card(string number, string title, string line, float veilAlpha = 0.82f)
    {
        veil.color = new Color(0.02f, 0.03f, 0.05f, veilAlpha);
        cardNumber.text = number.ToUpperInvariant();
        cardTitle.text = title;
        cardLine.text = line;
        cardTarget = 1f;
    }

    public void HideCard() => cardTarget = 0f;

    /// <summary>The small "what you see" card at the top.</summary>
    public void Label(string title, string line = "")
    {
        labelTitle.text = title;
        labelLine.text = line;
        labelTarget = 1f;
    }

    public void HideLabel() => labelTarget = 0f;

    /// <summary>Show or hide the game's own HUD (every other screen canvas).</summary>
    public void Hud(bool on)
    {
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (c != canvas && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay) c.enabled = on;
    }

    void Update()
    {
        float k = Time.deltaTime * 3.5f;
        cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, cardTarget, k);
        labelGroup.alpha = Mathf.MoveTowards(labelGroup.alpha, labelTarget, k);
        // under the rear-view mirror in the driver's seat
        var follow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        bool mirror = follow != null && follow.enabled && follow.Current == CameraFollow.View.Driver;
        labelRect.anchoredPosition = new Vector2(-380f, mirror ? -300f : -128f);
    }
}
