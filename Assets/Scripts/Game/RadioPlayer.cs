using UnityEngine;

/// <summary>
/// The car radio: N (or the d-pad right) switches station, then off. The choice is saved.
/// The stations are two music loops made for the game (no outside music).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class RadioPlayer : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] AudioClip[] stations;
    [SerializeField] string[] names = { "City FM", "Chill Wave" };
    [SerializeField, Range(0f, 1f)] float volume = 0.32f;
    [SerializeField] VehicleNameDisplay nameDisplay;

    AudioSource source;

    public int Station { get; private set; } = -1;
    public string StationName => Station < 0 ? GameSession.T("Off", "Éteinte") : names[Station];
    /// <summary>Raised with the new station's name (the HUD shows it).</summary>
    public event System.Action<string> Changed;

    void Awake()
    {
        Guard.Present(this, session, nameof(session));
        Guard.Filled(this, stations, nameof(stations));
        Guard.Present(this, nameDisplay, nameof(nameDisplay));
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = true;
        source.spatialBlend = 0f;
        source.volume = volume;
        int saved = GameSession.RadioStation;
        Tune(stations != null && saved < stations.Length ? saved : -1, announce: false);
    }

    void OnEnable() { if (session != null) session.RadioPressed += Next; }
    void OnDisable() { if (session != null) session.RadioPressed -= Next; }

    public void Next()
    {
        int count = stations != null ? stations.Length : 0;
        int next = Station + 1;
        if (next >= count) next = -1;
        Tune(next, announce: true);
    }

    void Tune(int station, bool announce)
    {
        Station = station;
        if (station < 0 || stations[station] == null) { source.Stop(); Station = -1; }
        else
        {
            source.clip = stations[station];
            // start somewhere in the loop, like tuning into a station that was already playing
            source.time = Random.Range(0f, source.clip.length * 0.9f);
            source.Play();
        }
        GameSession.RadioStation = Station;
        if (announce)
        {
            Changed?.Invoke(StationName);
            if (nameDisplay != null) nameDisplay.ShowMessage($"Radio: {StationName}   <size=70%>(N to change)</size>");
        }
    }

    /// <summary>Quieter while the examiner speaks.</summary>
    public void Duck(bool on) => source.volume = on ? volume * 0.35f : volume;
}
