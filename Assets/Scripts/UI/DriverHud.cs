using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small driver panel built at runtime (bottom left, above the speed): seatbelt, hazards, gear,
/// engine, damage, wipers. Plus a hint line at the top middle for tips that come and go
/// (start check, reminders, breakdown, police). Other scripts just call <see cref="Hint"/> and
/// set the fields.
/// </summary>
public class DriverHud : MonoBehaviour
{
    [SerializeField] RectTransform canvasRoot;
    [SerializeField] TMP_FontAsset font;
    [SerializeField] Sprite panelSprite;

    public static DriverHud Instance { get; private set; }

    // what the panel shows (set by the systems each frame or on change)
    public bool BeltOn, Hazards, Manual, EngineOff, WipersOn;
    public string Gear = "D";
    public float Damage01;
    /// <summary>Police chase level 0..3 (stars at the top of the panel).</summary>
    public int Wanted;
    /// <summary>Seconds left to lose the police (-1 = they are on you).</summary>
    public float Evade = -1f;

    TextMeshProUGUI panel, hint, wantedText;
    Image hintBack;
    float hintUntil;
    string sticky;

    void Awake()
    {
        Guard.Present(this, canvasRoot, nameof(canvasRoot));
        Guard.Present(this, font, nameof(font));
        Guard.Present(this, panelSprite, nameof(panelSprite));
        Instance = this;
        if (canvasRoot == null) { enabled = false; return; }
        panel = MakeText("Driver panel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 210f), new Vector2(330f, 120f), 20f, TextAlignmentOptions.BottomLeft);
        wantedText = MakeText("Wanted", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(-200f, -170f), new Vector2(400f, 96f), 34f, TextAlignmentOptions.Center);
        wantedText.fontStyle = FontStyles.Bold;
        wantedText.gameObject.SetActive(false);
        var hintGo = new GameObject("Hint", typeof(RectTransform));
        hintGo.transform.SetParent(canvasRoot, false);
        var hr = (RectTransform)hintGo.transform;
        hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0f);      // just above the indicator bar, clear of the rear camera
        hr.pivot = new Vector2(0.5f, 0f);
        hr.anchoredPosition = new Vector2(0f, 112f);
        hr.sizeDelta = new Vector2(900f, 58f);
        hintBack = hintGo.AddComponent<Image>();
        hintBack.sprite = panelSprite;
        hintBack.type = Image.Type.Sliced;
        hintBack.color = new Color(0.04f, 0.06f, 0.09f, 0.8f);
        hintBack.raycastTarget = false;
        hint = MakeText("Hint text", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, 24f, TextAlignmentOptions.Center, hr);
        hint.rectTransform.offsetMin = new Vector2(16f, 4f);
        hint.rectTransform.offsetMax = new Vector2(-16f, -4f);
        hintGo.SetActive(false);
    }

    ExamRunner runner;

    void Start() => runner = FindFirstObjectByType<ExamRunner>();

    void OnDestroy() { if (Instance == this) Instance = null; }

    TextMeshProUGUI MakeText(string n, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, float fontSize, TextAlignmentOptions align, Transform parent = null)
    {
        var go = new GameObject(n, typeof(RectTransform));
        go.transform.SetParent(parent != null ? parent : canvasRoot, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = Vector2.zero;
        r.anchoredPosition = pos; r.sizeDelta = size;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = fontSize;
        t.alignment = align;
        t.raycastTarget = false;
        t.richText = true;
        return t;
    }

    /// <summary>Show a tip for a few seconds (replaces the one shown).</summary>
    public static void Hint(string text, float seconds = 5f)
    {
        if (DemoMode.On || Instance == null || Instance.hint == null) return;
        Instance.hint.text = text;
        Instance.hintUntil = Time.unscaledTime + seconds;
        Instance.hintBack.gameObject.SetActive(true);
    }

    /// <summary>A tip that stays until cleared with null (the start check list).</summary>
    public static void Sticky(string text)
    {
        if (Instance == null || DemoMode.On) return;
        Instance.sticky = text;
    }

    Image flash;
    float flashAlpha;

    /// <summary>A short white flash over the screen (speed camera).</summary>
    public static void Flash()
    {
        if (Instance == null || Instance.canvasRoot == null) return;
        if (Instance.flash == null)
        {
            var go = new GameObject("Camera flash", typeof(RectTransform));
            go.transform.SetParent(Instance.canvasRoot, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
            Instance.flash = go.AddComponent<Image>();
            Instance.flash.raycastTarget = false;
        }
        Instance.flashAlpha = 0.85f;
    }

    public static string LastHint => Instance != null && Instance.hint != null ? Instance.hint.text : "";

    void Update()
    {
        if (panel == null) return;
        bool menu = GameMenu.AnyOpen || (runner != null && runner.IsFinished);   // not over the report
        panel.enabled = !menu;
        if (!menu)
        {
            string g = Manual ? $"GEAR <b>{Gear}</b>" : "AUTO";
            string s = "";
            s += DemoMode.On && DemoMode.Chapter != "exam" ? g
               : (BeltOn ? "<color=#5be57a>BELT ON</color>" : "<color=#ff5555>BELT OFF (B)</color>") + "   " + g;
            if (EngineOff) s += "\n<color=#ff5555>" + GameSession.T("ENGINE STALLED: press the clutch", "CALÉ : appuyez sur l'embrayage") + "</color>";
            if (Hazards) s += "\n<color=#ffa020>" + GameSession.T("HAZARDS ON", "WARNINGS") + "</color>";
            if (WipersOn) s += "\n" + GameSession.T("WIPERS", "ESSUIE-GLACES");
            if (Damage01 > 0.02f)
            {
                string col = Damage01 > 0.6f ? "#ff5555" : Damage01 > 0.3f ? "#ffc733" : "#c8d2dc";
                s += $"\n<color={col}>" + GameSession.T("DAMAGE", "DÉGÂTS") + $" {Damage01 * 100f:0}%</color>";
            }
            panel.text = s;
        }
        bool wanted = Wanted > 0 && !menu;
        if (wantedText.gameObject.activeSelf != wanted) wantedText.gameObject.SetActive(wanted);
        if (wanted)
        {
            bool blink = (int)(Time.unscaledTime * 3f) % 2 == 0;
            string on = blink ? "#ff4040" : "#4d8dff", off = "#556677";
            string dots = "";
            for (int i = 0; i < 3; i++) dots += $"<color={(i < Wanted ? on : off)}>●</color> ";
            wantedText.text = dots + "<size=60%><color=#ffffff>" + GameSession.T("POLICE", "POLICE") + "</color></size>"
                              + (Evade >= 0f ? "\n<size=45%><color=#7fe3ff>" + GameSession.T($"LOSING THEM  {Evade:0} s", $"VOUS LES SEMEZ  {Evade:0} s") + "</color></size>" : "");
        }
        if (flash != null)
        {
            flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 3f);
            flash.color = new Color(1f, 1f, 1f, flashAlpha);
            flash.enabled = flashAlpha > 0.001f;
        }
        bool timed = Time.unscaledTime < hintUntil;
        if (!timed && sticky != null) hint.text = sticky;
        bool show = !menu && (timed || sticky != null);
        if (hintBack.gameObject.activeSelf != show) hintBack.gameObject.SetActive(show);
    }
}
