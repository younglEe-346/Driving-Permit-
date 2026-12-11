using System.Collections.Generic;
using DrivingPermit.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Fault replay. While driving, the player car's pose is recorded ten times a second on the
/// exam clock. On the report, clicking a numbered dot on the fault map plays that moment again
/// (from 5 s before to 2 s after, looping) in the map's place: a ghost copy of the car driven
/// along the recorded path, seen from a chase camera. Only the player car is recorded, so the
/// rest of the town shows as it is now. Runs on unscaled time (the report pauses the game).
/// </summary>
public class FaultReplay : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] CarState car;
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] FaultMapView map;
    [SerializeField] TMP_FontAsset font;
    [SerializeField] float sampleEvery = 0.1f;
    [SerializeField] float before = 5f, after = 2f;
    [SerializeField] int maxSamples = 20000;          // about 33 minutes

    struct Pose { public float t; public Vector3 p; public Quaternion r; public float kmh; }

    readonly List<Pose> poses = new List<Pose>();
    float nextSample;

    Camera cam;
    RenderTexture texture;
    RawImage view;
    TextMeshProUGUI caption;
    Transform ghost;
    Fault playing;
    int playingNumber;
    float clock, camSmooth;
    Vector3 camPos;

    public bool Playing => playing != null;
    public int Samples => poses.Count;
    public Vector3 GhostPosition => ghost != null ? ghost.position : Vector3.zero;

    void Awake()
    {
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, car, nameof(car));
        Guard.Present(this, switcher, nameof(switcher));
        Guard.Present(this, map, nameof(map));
        Guard.Present(this, font, nameof(font));
    }

    void OnEnable()
    {
        if (map != null) map.MarkerClicked += OnMarker;
        if (runner != null) runner.Finished += ShowTip;
    }

    void OnDisable()
    {
        if (map != null) map.MarkerClicked -= OnMarker;
        if (runner != null) runner.Finished -= ShowTip;
    }

    /// <summary>A small line over the map: the dots can be clicked.</summary>
    void ShowTip(ExamReport report)
    {
        if (map == null || map.Image == null || report.Faults.Count == 0 || poses.Count < 2) return;
        // the HUD canvas was made for display only: the dots need a raycaster and a free cursor
        Canvas canvas = map.Image.canvas != null ? map.Image.canvas.rootCanvas : null;
        if (canvas != null && canvas.GetComponent<GraphicRaycaster>() == null) canvas.gameObject.AddComponent<GraphicRaycaster>();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        var go = new GameObject("Replay tip", typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(map.Image.transform, false);
        r.anchorMin = new Vector2(0f, 1f); r.anchorMax = Vector2.one; r.pivot = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(0f, 40f);
        var back = go.AddComponent<Image>();
        back.color = new Color(0.03f, 0.05f, 0.08f, 0.75f);
        back.raycastTarget = false;
        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.rectTransform.SetParent(r, false);
        t.rectTransform.anchorMin = Vector2.zero; t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
        if (font != null) t.font = font;
        t.fontSize = 22f;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        t.text = GameSession.T("Click a numbered dot to watch that fault again", "Cliquez sur un point numéroté pour revoir la faute");
    }

    void OnDestroy()
    {
        if (texture != null) texture.Release();
        if (ghost != null) Destroy(ghost.gameObject);
        if (cam != null) Destroy(cam.gameObject);
    }

    void FixedUpdate()
    {
        if (runner == null || car == null || runner.IsFinished) return;
        float t = runner.Elapsed;
        if (t < nextSample) return;
        nextSample = t + sampleEvery;
        if (poses.Count > 0 && t < poses[poses.Count - 1].t) poses.Clear();      // a new exam
        if (poses.Count >= maxSamples) poses.RemoveRange(0, maxSamples / 10);
        Transform tr = car.transform;
        poses.Add(new Pose { t = t, p = tr.position, r = tr.rotation, kmh = car.SpeedKmh });
    }

    void OnMarker(int index)
    {
        if (runner == null || runner.Report == null) return;
        IReadOnlyList<Fault> faults = runner.Report.Faults;
        if (index < 0 || index >= faults.Count) return;
        if (playing == faults[index]) { Stop(); return; }                          // click again: back to the map
        Play(faults[index], index + 1);
    }

    /// <summary>Plays the moment of a fault. False when nothing was recorded around it.</summary>
    public bool Play(Fault fault, int number)
    {
        if (poses.Count < 2 || fault == null) return false;
        if (fault.Time + after < poses[0].t || fault.Time - before > poses[poses.Count - 1].t) return false;
        Setup();
        BuildGhost();
        playing = fault;
        playingNumber = number;
        clock = Mathf.Max(poses[0].t, fault.Time - before);
        camSmooth = 0f;
        view.gameObject.SetActive(true);
        Update();
        return true;
    }

    public void Stop()
    {
        playing = null;
        if (view != null) view.gameObject.SetActive(false);
        if (cam != null) cam.enabled = false;
        if (ghost != null) ghost.gameObject.SetActive(false);
    }

    void Update()
    {
        if (playing == null) return;
        if (map == null || !map.isActiveAndEnabled || !map.Image.gameObject.activeInHierarchy) { Stop(); return; }
        float start = Mathf.Max(poses[0].t, playing.Time - before);
        float end = Mathf.Min(poses[poses.Count - 1].t, playing.Time + after);
        // real time (the report pauses the game); while a video is captured, one frame is one frame of film
        float dt = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        clock += dt;
        if (clock > end + 0.8f) { clock = start; camSmooth = 0f; }               // loop, with a short hold at the end
        Pose p = Sample(Mathf.Min(clock, end));
        ghost.gameObject.SetActive(true);
        ghost.SetPositionAndRotation(p.p, p.r);

        Vector3 fwd = p.r * Vector3.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 want = p.p - fwd * 8f + Vector3.up * 4.2f;
        camPos = camSmooth <= 0f ? want : Vector3.Lerp(camPos, want, 1f - Mathf.Exp(-4f * dt));
        camSmooth = 1f;
        cam.transform.position = camPos;
        cam.transform.LookAt(p.p + fwd * 3f + Vector3.up * 0.6f);
        cam.enabled = true;

        float rel = Mathf.Min(clock, end) - playing.Time;
        string when = rel < -0.05f ? $"{rel:0.0} s" : rel > 0.05f ? $"+{rel:0.0} s" : "<color=#FF5454>NOW</color>";
        bool serious = playing.Severity == Severity.Serious;
        caption.text = $"<b>{GameSession.T("Replay", "Revoir")} {playingNumber}</b>  " +
                       (serious ? "<color=#FF5454>SERIOUS</color>" : "<color=#FFC832>minor</color>") +
                       $"  {playing.Rule}   {when}   {p.kmh:0} km/h\n<size=70%><color=#B3C2D1>" +
                       GameSession.T("click the picture to go back to the map", "cliquez l'image pour revenir au plan") + "</color></size>";
    }

    Pose Sample(float t)
    {
        int hi = poses.Count - 1, lo = 0;
        if (t <= poses[0].t) return poses[0];
        if (t >= poses[hi].t) return poses[hi];
        while (hi - lo > 1) { int mid = (lo + hi) / 2; if (poses[mid].t <= t) lo = mid; else hi = mid; }
        Pose a = poses[lo], b = poses[hi];
        float k = Mathf.InverseLerp(a.t, b.t, t);
        return new Pose { t = t, p = Vector3.Lerp(a.p, b.p, k), r = Quaternion.Slerp(a.r, b.r, k), kmh = Mathf.Lerp(a.kmh, b.kmh, k) };
    }

    void Setup()
    {
        if (view != null) return;
        RawImage mapImage = map.Image;
        var go = new GameObject("Fault replay", typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(mapImage.transform.parent, false);
        var mr = mapImage.rectTransform;
        r.anchorMin = mr.anchorMin; r.anchorMax = mr.anchorMax; r.pivot = mr.pivot;
        r.anchoredPosition = mr.anchoredPosition; r.sizeDelta = mr.sizeDelta;
        r.SetAsLastSibling();                                                     // over the map and its dots
        view = go.AddComponent<RawImage>();
        var button = go.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(Stop);

        var capGo = new GameObject("Caption", typeof(RectTransform));
        var cr = (RectTransform)capGo.transform;
        cr.SetParent(r, false);
        cr.anchorMin = new Vector2(0f, 0f); cr.anchorMax = new Vector2(1f, 0f); cr.pivot = new Vector2(0.5f, 0f);
        cr.sizeDelta = new Vector2(0f, 74f);
        var back = capGo.AddComponent<Image>();
        back.color = new Color(0.03f, 0.05f, 0.08f, 0.82f);
        back.raycastTarget = false;
        var textGo = new GameObject("Text", typeof(RectTransform));
        var tr = (RectTransform)textGo.transform;
        tr.SetParent(cr, false);
        tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one; tr.offsetMin = new Vector2(14f, 4f); tr.offsetMax = new Vector2(-14f, -4f);
        caption = textGo.AddComponent<TextMeshProUGUI>();
        if (font != null) caption.font = font;
        caption.fontSize = 24f;
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        caption.raycastTarget = false;

        float aspect = Mathf.Max(0.5f, mr.rect.width / Mathf.Max(1f, mr.rect.height));
        int h = 540, w = Mathf.RoundToInt(h * aspect);
        texture = new RenderTexture(w, h, 24) { name = "FaultReplay", antiAliasing = 2 };
        view.texture = texture;

        var camGo = new GameObject("Replay camera");
        cam = camGo.AddComponent<Camera>();
        cam.targetTexture = texture;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 600f;
        cam.depth = -10f;
        cam.enabled = false;
        Camera main = Camera.main;
        if (main != null) { cam.clearFlags = main.clearFlags; cam.backgroundColor = main.backgroundColor; cam.cullingMask = main.cullingMask; }
    }

    /// <summary>A copy of the car's visible meshes, no physics.</summary>
    void BuildGhost()
    {
        if (ghost != null) Destroy(ghost.gameObject);
        ghost = new GameObject("Replay ghost").transform;
        Transform root = car.transform;
        foreach (MeshRenderer mr in Parts(root))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var part = new GameObject(mr.name);
            part.transform.SetParent(ghost, false);
            part.transform.localPosition = root.InverseTransformPoint(mr.transform.position);
            part.transform.localRotation = Quaternion.Inverse(root.rotation) * mr.transform.rotation;
            part.transform.localScale = Divide(mr.transform.lossyScale, root.lossyScale);
            part.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = part.AddComponent<MeshRenderer>();
            r.sharedMaterials = mr.sharedMaterials;
        }
        ghost.gameObject.SetActive(false);
    }

    /// <summary>What the current vehicle shows from outside, also when hidden for the driver's view. Not the
    /// cockpit, not lamps that are off, not the old box body and wheels the builder only switched off.</summary>
    IEnumerable<MeshRenderer> Parts(Transform root)
    {
        VehicleSwitcher.Kit kit = switcher != null ? switcher.Current : null;
        if (kit == null || kit.objects == null || kit.objects.Length == 0)
        {
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(false)) if (mr.enabled) yield return mr;
            yield break;
        }
        var cockpit = new HashSet<GameObject>(kit.cockpit ?? new GameObject[0]);
        var viewHidden = new HashSet<GameObject>(kit.hideInDriverView ?? new GameObject[0]);
        foreach (GameObject o in kit.objects)
        {
            if (o == null) continue;
            foreach (MeshRenderer mr in o.GetComponentsInChildren<MeshRenderer>(true))
                if (mr.enabled && Shows(mr.transform, root, cockpit, viewHidden)) yield return mr;
        }
    }

    /// <summary>False inside the cockpit, or under an object that is switched off for another reason than the view.</summary>
    static bool Shows(Transform part, Transform root, HashSet<GameObject> cockpit, HashSet<GameObject> viewHidden)
    {
        for (Transform t = part; t != null && t != root; t = t.parent)
        {
            if (cockpit.Contains(t.gameObject)) return false;
            if (!t.gameObject.activeSelf && !viewHidden.Contains(t.gameObject)) return false;
        }
        return true;
    }

    static Vector3 Divide(Vector3 a, Vector3 b) => new Vector3(a.x / Mathf.Max(1e-4f, b.x), a.y / Mathf.Max(1e-4f, b.y), a.z / Mathf.Max(1e-4f, b.z));
}
