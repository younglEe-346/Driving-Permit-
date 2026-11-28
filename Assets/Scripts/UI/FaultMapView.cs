using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The fault map: a top-down orthographic camera renders the town into a RenderTexture,
/// and a numbered dot is placed on it at each fault's position (numbers match the report).
/// </summary>
public class FaultMapView : MonoBehaviour
{
    [SerializeField] Camera mapCamera;
    [SerializeField] RawImage image;
    [SerializeField] RectTransform markerLayer;
    [SerializeField] int textureSize = 1024;
    [SerializeField] float markerSize = 26f;
    [SerializeField] Color minorColor = new Color(1f, 0.8f, 0.2f);
    [SerializeField] Color seriousColor = new Color(1f, 0.25f, 0.25f);

    RenderTexture texture;

    /// <summary>A fault dot was clicked (0-based index in the report's fault list).</summary>
    public event Action<int> MarkerClicked;
    public RawImage Image => image;
    public int MarkerCount => markers.Count;
    /// <summary>Same as clicking dot <paramref name="index"/> (tests).</summary>
    public void ClickMarker(int index) => MarkerClicked?.Invoke(index);
    readonly List<GameObject> markers = new List<GameObject>();

    void Awake()
    {
        bool ok = Guard.Assigned(this, mapCamera, nameof(mapCamera))
                & Guard.Assigned(this, image, nameof(image))
                & Guard.Assigned(this, markerLayer, nameof(markerLayer));
        if (!ok) { enabled = false; return; }

        texture = new RenderTexture(textureSize, textureSize, 24) { name = "FaultMap" };
        mapCamera.targetTexture = texture;
        mapCamera.enabled = false;   // only renders while the report is shown
        image.texture = texture;
    }

    void OnDestroy()
    {
        if (mapCamera != null) mapCamera.targetTexture = null;
        if (texture != null) texture.Release();
    }

    public void Show(IReadOnlyList<Fault> faults)
    {
        if (!enabled) return;
        mapCamera.enabled = true;

        foreach (GameObject m in markers) Destroy(m);
        markers.Clear();

        for (int i = 0; i < faults.Count; i++)
        {
            Vector3 vp = mapCamera.WorldToViewportPoint(faults[i].Position);
            bool serious = faults[i].Severity == Severity.Serious;
            markers.Add(CreateMarker(i + 1, new Vector2(vp.x, vp.y), serious ? seriousColor : minorColor));
        }
    }

    GameObject CreateMarker(int number, Vector2 viewport, Color color)
    {
        var go = new GameObject($"Fault {number}", typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(markerLayer, false);
        rt.anchorMin = rt.anchorMax = new Vector2(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y));
        rt.sizeDelta = new Vector2(markerSize, markerSize);
        rt.anchoredPosition = Vector2.zero;
        go.GetComponent<Image>().color = color;
        int index = number - 1;
        var button = go.AddComponent<Button>();
        button.onClick.AddListener(() => MarkerClicked?.Invoke(index));

        var label = new GameObject("Number", typeof(RectTransform), typeof(TextMeshProUGUI));
        var lrt = (RectTransform)label.transform;
        lrt.SetParent(rt, false);
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = lrt.offsetMax = Vector2.zero;
        var tmp = label.GetComponent<TextMeshProUGUI>();
        tmp.text = number.ToString();
        tmp.fontSize = markerSize * 0.7f;
        tmp.color = Color.black;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.raycastTarget = false;
        return go;
    }
}
