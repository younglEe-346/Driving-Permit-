using DrivingPermit.Rules;
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The main menu (at start) and the pause menu (Esc / P / Start): pick the exam, free drive or a
/// mission, see your records, change the settings (language, volume, graphics, look speed,
/// weather, radio, voice). Built in code at start; mouse, keyboard (arrows + Enter) or gamepad.
/// The game is frozen while it is open and the driving keys do nothing.
/// </summary>
public class GameMenu : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] GraphicsQuality graphics;
    [SerializeField] RectTransform canvasRoot;
    [SerializeField] TMP_FontAsset regular, bold;
    [SerializeField] Sprite panelSprite;
    [SerializeField] RadioPlayer radio;
    [SerializeField] WeatherSystem weather;

    sealed class Row
    {
        public Button Button;
        public TextMeshProUGUI Label;
        public Func<string> Text;
    }

    GameObject root;
    RectTransform list;
    TextMeshProUGUI title, subtitle, body;
    readonly List<Row> rows = new List<Row>();
    Action back;
    float savedScale = 1f;
    bool atStart;

    public bool IsOpen => root != null && root.activeSelf;
    public static bool AnyOpen { get; private set; }
    public event Action<bool> OpenChanged;

    static readonly Color Panel = new Color(0.035f, 0.045f, 0.06f, 0.92f);
    static readonly Color ButtonColor = new Color(1f, 1f, 1f, 0.07f);
    static readonly Color Accent = new Color(0.30f, 0.66f, 1f);

    void Awake()
    {
        if (!Guard.Assigned(this, session, nameof(session)) | !Guard.Assigned(this, canvasRoot, nameof(canvasRoot))) { enabled = false; return; }
        SessionInput.Blocked = false;
        Build();
        root.SetActive(false);
        AnyOpen = false;
        AudioListener.volume = GameSession.Volume;
    }

    void Start()
    {
        if (graphics != null && GameSession.MenuAllowed) graphics.Choose(GameSession.GraphicsChoice);
        if (GameSession.ShowMainMenu && GameSession.MenuAllowed) ShowMain(true);
    }

    void OnEnable() { if (session != null) session.PausePressed += OnPause; }
    void OnDisable() { if (session != null) session.PausePressed -= OnPause; }

    void OnDestroy()
    {
        if (IsOpen) SetOpen(false);
    }

    void OnPause()
    {
        if (!GameSession.MenuAllowed) return;
        if (!IsOpen) { ShowPause(); return; }
        if (back != null) back();          // Esc: one page back, or close
    }

    // ------------------------------------------------------------------ pages

    public void ShowMain(bool start)
    {
        atStart = start;
        Page(GameSession.T("DRIVING PERMIT", "PERMIS DE CONDUIRE"),
             GameSession.T("Choose how you want to drive", "Choisissez comment conduire"), null,
             start ? (Action)null : ShowPause);
        Add(() => GameSession.T("Driving exam", "Examen de conduite") + Hint(GameSession.T("follow the route, park, pass or fail", "suivez l'itinéraire, garez-vous, réussi ou non")),
            () => Play(GameSession.Mode.Exam, 0));
        Add(() => GameSession.T("Free drive", "Conduite libre") + Hint(GameSession.T("no route, no verdict, mind the fuel", "sans itinéraire ni verdict, attention à l'essence")),
            () => Play(GameSession.Mode.FreeDrive, 0));
        Add(() => GameSession.T("Missions", "Missions") + Hint(GameSession.T("short jobs against the clock, win stars", "petits défis chronométrés, gagnez des étoiles")),
            ShowMissions);
        Add(() => GameSession.T("Records", "Statistiques"), ShowRecords);
        Add(() => GameSession.T("Settings", "Réglages"), () => ShowSettings(() => ShowMain(atStart)));
        Add(() => GameSession.T("Quit", "Quitter"), Quit);
        Open();
    }

    void ShowPause()
    {
        Page(GameSession.T("PAUSED", "PAUSE"), "", null, Close);
        Add(() => GameSession.T("Resume", "Reprendre"), Close);
        Add(() => GameSession.T("Restart", "Recommencer"), () => Play(GameSession.Current, GameSession.MissionIndex));
        Add(() => GameSession.T("Main menu", "Menu principal"), () => ShowMain(false));
        Add(() => GameSession.T("Settings", "Réglages"), () => ShowSettings(ShowPause));
        Add(() => GameSession.T("Quit", "Quitter"), Quit);
        Open();
    }

    void ShowMissions()
    {
        Page(GameSession.T("MISSIONS", "MISSIONS"), GameSession.T("Beat the target time without faults for three stars", "Battez le temps objectif sans faute pour trois étoiles"),
             null, () => ShowMain(atStart));
        for (int i = 0; i < Missions.All.Length; i++)
        {
            int k = i;
            Add(() =>
            {
                Missions.Mission m = Missions.All[k];
                string best = Records.MissionTime(k) > 0f ? $"  <color=#8796A5>{ReportFormatter.Clock(Records.MissionTime(k))}</color>" : "";
                return $"{k + 1}. {m.Title}   {Records.Stars(Records.MissionStars(k))}{best}" + Hint(m.Brief);
            }, () => Play(GameSession.Mode.Mission, k));
        }
        Add(() => GameSession.T("Back", "Retour"), () => ShowMain(atStart));
        Open();
    }

    void ShowRecords()
    {
        Page(GameSession.T("RECORDS", "STATISTIQUES"), "", Records.Summary(), () => ShowMain(atStart));
        Add(() => GameSession.T("Back", "Retour"), () => ShowMain(atStart));
        Open();
    }

    void ShowSettings(Action backTo)
    {
        Page(GameSession.T("SETTINGS", "RÉGLAGES"), GameSession.T("Click a line to change it", "Cliquez sur une ligne pour la changer"), null, backTo);
        Add(() => $"{GameSession.T("Language", "Langue")}:  <b>{GameSession.T("English", "Français")}</b>",
            () => { GameSession.French = !GameSession.French; ShowSettings(backTo); });
        Add(() => $"{GameSession.T("Volume", "Volume")}:  <b>{Mathf.RoundToInt(GameSession.Volume * 100f)}%</b>",
            () => GameSession.Volume = GameSession.Volume >= 0.99f ? 0f : Mathf.Min(1f, GameSession.Volume + 0.2f));
        Add(() => $"{GameSession.T("Graphics", "Graphismes")}:  <b>{GraphicsName(GameSession.GraphicsChoice)}</b>",
            () =>
            {
                GameSession.GraphicsChoice = (GameSession.GraphicsChoice + 1) % 4;
                if (graphics != null) graphics.Choose(GameSession.GraphicsChoice);
            });
        Add(() => $"{GameSession.T("Mouse look speed", "Vitesse du regard")}:  <b>{LookName(GameSession.LookSpeed)}</b>",
            () => GameSession.LookSpeed = GameSession.LookSpeed < 0.9f ? 1f : GameSession.LookSpeed < 1.2f ? 1.6f : 0.6f);
        Add(() => $"{GameSession.T("Weather", "Météo")}:  <b>{(GameSession.Rain ? GameSession.T("Rain", "Pluie") : GameSession.T("Clear", "Beau temps"))}</b>",
            () => { GameSession.Rain = !GameSession.Rain; if (weather != null) weather.Apply(); });
        Add(() => $"{GameSession.T("Radio", "Radio")}:  <b>{(radio != null ? radio.StationName : "-")}</b>",
            () => { if (radio != null) radio.Next(); });
        Add(() => $"{GameSession.T("Examiner voice", "Voix de l'examinateur")}:  <b>{(GameSession.Voice ? GameSession.T("On", "Oui") : GameSession.T("Off", "Non"))}</b>",
            () => GameSession.Voice = !GameSession.Voice);
        Add(() => GameSession.T("More settings…", "Autres réglages…"), () => ShowMoreSettings(() => ShowSettings(backTo)));
        Add(() => GameSession.T("Back", "Retour"), backTo);
        Open();
    }

    void ShowMoreSettings(Action backTo)
    {
        Page(GameSession.T("MORE SETTINGS", "AUTRES RÉGLAGES"), GameSession.T("Click a line to change it", "Cliquez sur une ligne pour la changer"), null, backTo);
        Add(() => $"{GameSession.T("Gearbox", "Boîte de vitesses")}:  <b>{(GameSession.ManualGears ? GameSession.T("Manual (E / Q, clutch Left Shift)", "Manuelle (E / Q, embrayage Maj gauche)") : GameSession.T("Automatic", "Automatique"))}</b>",
            () => GameSession.ManualGears = !GameSession.ManualGears);
        Add(() => $"{GameSession.T("Road events (flat tyre, child, police)", "Imprévus (crevaison, enfant, police)")}:  <b>{(GameSession.RoadEvents ? GameSession.T("On", "Oui") : GameSession.T("Off", "Non"))}</b>",
            () => GameSession.RoadEvents = !GameSession.RoadEvents);
        Add(() => $"{GameSession.T("Police and ambulance in free drive", "Police et ambulance en conduite libre")}:  <b>{(GameSession.FreeDriveEmergency ? GameSession.T("On", "Oui") : GameSession.T("Off", "Non"))}</b>",
            () => GameSession.FreeDriveEmergency = !GameSession.FreeDriveEmergency);
        Add(() => $"{GameSession.T("Wheel pedals", "Pédalier du volant")}:  <b>{(PedalSetup.Configured ? GameSession.T("Set — click to set again", "Réglé — cliquez pour refaire") : GameSession.T("Not set — click to set up", "Non réglé — cliquez pour régler"))}</b>",
            () => { if (PedalSetup.Instance != null) { CloseMenu(); Time.timeScale = 1f; PedalSetup.Instance.Calibrate(); } });
        Add(() => GameSession.T("Back", "Retour"), backTo);
        Open();
    }

    static string GraphicsName(int c) => c switch
    {
        1 => GameSession.T("Low", "Bas"),
        2 => GameSession.T("Medium", "Moyen"),
        3 => GameSession.T("High", "Élevé"),
        _ => GameSession.T("Auto", "Auto"),
    };

    static string LookName(float s) => s < 0.9f ? GameSession.T("Slow", "Lente") : s < 1.2f ? GameSession.T("Normal", "Normale") : GameSession.T("Fast", "Rapide");

    static string Hint(string text) => $"\n<size=62%><color=#8796A5>{text}</color></size>";

    void Play(GameSession.Mode mode, int mission)
    {
        GameSession.Current = mode;
        GameSession.MissionIndex = mission;
        GameSession.ShowMainMenu = false;
        SetOpen(false);
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    /// <summary>Closes the menu (tests; the start menu too).</summary>
    public void CloseMenu() { atStart = false; SetOpen(false); }

    public string Title => title != null ? title.text : "";

    void Close()
    {
        if (atStart) return;           // the start menu stays until a mode is picked
        SetOpen(false);
    }

    // ------------------------------------------------------------------ building

    void Page(string heading, string sub, string text, Action onBack)
    {
        back = onBack ?? (atStart ? null : (Action)Close);
        title.text = heading;
        subtitle.text = sub;
        subtitle.gameObject.SetActive(!string.IsNullOrEmpty(sub));
        body.text = text ?? "";
        body.gameObject.SetActive(!string.IsNullOrEmpty(text));
        foreach (Row r in rows) Destroy(r.Button.gameObject);
        rows.Clear();
    }

    void Add(Func<string> text, Action act)
    {
        var go = new GameObject("Menu item", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(list, false);
        var img = go.GetComponent<Image>();
        img.sprite = panelSprite;
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        var btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = ButtonColor;
        cb.highlightedColor = new Color(Accent.r, Accent.g, Accent.b, 0.45f);
        cb.selectedColor = new Color(Accent.r, Accent.g, Accent.b, 0.55f);
        cb.pressedColor = new Color(Accent.r, Accent.g, Accent.b, 0.8f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.05f;
        btn.colors = cb;
        var label = MakeText(go.transform, "Label", regular, 30f, TextAlignmentOptions.MidlineLeft, Color.white);
        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(28f, 6f);
        lrt.offsetMax = new Vector2(-28f, -6f);
        var row = new Row { Button = btn, Label = label, Text = text };
        label.text = text();
        go.GetComponent<LayoutElement>().preferredHeight = label.text.Contains("\n") ? 92f : 64f;
        btn.onClick.AddListener(() =>
        {
            act?.Invoke();
            foreach (Row r in rows) if (r.Button != null) r.Label.text = r.Text();
        });
        rows.Add(row);
    }

    void Open()
    {
        if (!IsOpen) SetOpen(true);
        Canvas.ForceUpdateCanvases();
        // a long page (records) must still fit the screen: shrink the card, title and Back button included
        var card = (RectTransform)list.parent;
        LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        float room = ((RectTransform)root.transform).rect.height - 48f;
        card.localScale = Vector3.one * Mathf.Min(1f, room / Mathf.Max(1f, card.rect.height));
        if (rows.Count > 0 && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(rows[0].Button.gameObject);
    }

    void SetOpen(bool open)
    {
        if (root == null) return;
        if (open == IsOpen) return;
        root.SetActive(open);
        AnyOpen = open;
        SessionInput.Blocked = open;
        if (open)
        {
            savedScale = Time.timeScale;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            root.transform.SetAsLastSibling();
        }
        else
        {
            Time.timeScale = savedScale <= 0f ? 1f : savedScale;
            AudioListener.pause = false;
            back = null;
        }
        OpenChanged?.Invoke(open);
    }

    void Build()
    {
        root = new GameObject("Game menu", typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)root.transform;
        rt.SetParent(canvasRoot, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        root.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

        var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        var crt = (RectTransform)card.transform;
        crt.SetParent(rt, false);
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(860f, 600f);
        var cimg = card.GetComponent<Image>();
        cimg.sprite = panelSprite;
        cimg.type = Image.Type.Sliced;
        cimg.color = Panel;
        var v = card.GetComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(48, 48, 40, 40);
        v.spacing = 12f;
        v.childControlHeight = true;
        v.childControlWidth = true;
        v.childForceExpandHeight = false;
        v.childForceExpandWidth = true;
        card.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        title = MakeText(crt, "Title", bold, 54f, TextAlignmentOptions.Left, Color.white);
        title.characterSpacing = 3f;
        subtitle = MakeText(crt, "Subtitle", regular, 24f, TextAlignmentOptions.Left, new Color(0.70f, 0.76f, 0.82f));
        body = MakeText(crt, "Body", regular, 26f, TextAlignmentOptions.TopLeft, Color.white);
        body.textWrappingMode = TextWrappingModes.Normal;
        body.lineSpacing = 8f;

        var listGo = new GameObject("Items", typeof(RectTransform), typeof(VerticalLayoutGroup));
        list = (RectTransform)listGo.transform;
        list.SetParent(crt, false);
        var lv = listGo.GetComponent<VerticalLayoutGroup>();
        lv.spacing = 8f;
        lv.childControlHeight = true;
        lv.childControlWidth = true;
        lv.childForceExpandHeight = false;
        lv.childForceExpandWidth = true;

        var foot = MakeText(crt, "Footer", regular, 19f, TextAlignmentOptions.Left, new Color(0.53f, 0.59f, 0.65f));
        foot.text = "ENSAM · Master's project 14   —   Esc / P: " + GameSession.T("menu", "menu");
    }

    TextMeshProUGUI MakeText(Transform parent, string name, TMP_FontAsset face, float size, TextAlignmentOptions align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (face != null) t.font = face;
        t.fontSize = size;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }
}
