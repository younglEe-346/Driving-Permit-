using UnityEngine;

/// <summary>
/// Free drive only: speed past a camera, or drive far over the limit, and a police car with its
/// lights and siren comes up behind you. Pull over and stop: you get a fine (saved in the records)
/// and it drives off. Do not stop within <see cref="patience"/> s and the fine is doubled.
/// </summary>
public class PoliceDispatcher : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;
    [SerializeField] AICar prefab;
    [SerializeField] CarState player;
    [SerializeField] ExamRunner runner;
    [SerializeField] SpeedLimitChecker limits;
    [SerializeField] float spawnBehind = 60f;
    [SerializeField] float patience = 30f;
    [SerializeField] float wayOverKmh = 20f;

    public static bool AllowInTests;
    AICar current;
    float age, stoppedFor, overFor, cooldown;
    float offenceKmh, offenceLimit;
    bool done, close;
    readonly System.Random random = new System.Random(9);

    public AICar Current => current;
    public bool CloseBehind => close;
    public int Fine { get; private set; }

    bool Allowed
    {
        get
        {
            if (Application.isBatchMode && !AllowInTests && !GameSession.Autoplay) return false;
            var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
            return (mode == GameSession.Mode.FreeDrive && GameSession.RoadEvents) || AllowInTests;
        }
    }

    void OnEnable() => SpeedCamera.Flashed += OnFlashed;
    void OnDisable() => SpeedCamera.Flashed -= OnFlashed;

    void OnFlashed(SpeedCamera cam, float kmh, float limit) { if (Allowed) Call(kmh, limit); }

    /// <summary>Sends a police car for this offence (if none is coming already).</summary>
    public bool Call(float kmh, float limit)
    {
        if (current != null || cooldown > 0f || network == null || player == null) return false;
        if (!AmbulanceDispatcher.FindLaneBehind(network, player, spawnBehind, out int lane, out float s)) return false;
        current = Instantiate(prefab, transform);
        current.name = "Police car";
        ExaminerVoice.Line("police", 1f);
        current.Init(network, lane, s, random.Next(), startSpeed: 12f);
        offenceKmh = kmh;
        offenceLimit = limit;
        age = 0f; stoppedFor = 0f; done = false;
        DriverHud.Hint(GameSession.T("Police behind you! Pull over to the right and stop", "Police ! Rangez-vous à droite et arrêtez-vous"), 6f);
        return true;
    }

    void Update()
    {
        if (cooldown > 0f) cooldown -= Time.deltaTime;
        if (current == null)
        {
            if (!Allowed || limits == null || player == null) return;
            overFor = player.SpeedKmh > limits.LimitKmh + wayOverKmh ? overFor + Time.deltaTime : 0f;
            if (overFor > 5f) { overFor = 0f; Call(player.SpeedKmh, limits.LimitKmh); }
            return;
        }
        age += Time.deltaTime;
        Vector3 rel = current.transform.position - player.Position;
        Vector3 fwd = player.Forward;
        float along = Vector3.Dot(rel, fwd);
        close = along < 0f && along > -45f && Mathf.Abs(Vector3.Dot(rel, Vector3.Cross(Vector3.up, fwd))) < 5f;
        if (!done)
        {
            if (player.IsStopped && (close || age > 4f)) stoppedFor += Time.deltaTime; else stoppedFor = 0f;
            if (stoppedFor > 2f) Ticket(1);
            else if (age > patience) Ticket(2);
        }
        if (age > 90f || (done && new Vector2(rel.x, rel.z).magnitude > 150f)) { Destroy(current.gameObject); current = null; close = false; }
    }

    void Ticket(int times)
    {
        done = true;
        cooldown = 60f;
        int over = Mathf.Max(0, Mathf.RoundToInt(offenceKmh - offenceLimit));
        int amount = (over > 30 ? 700 : over > 20 ? 400 : 300) * times;
        Fine += amount;
        Records.AddFine(amount);
        string en = times == 1 ? $"Police: {offenceKmh:0} km/h in a {offenceLimit:0} zone. Fine {amount} DH. Drive safely!"
                               : $"You did not stop for the police: fine doubled, {amount} DH";
        string fr = times == 1 ? $"Police : {offenceKmh:0} km/h pour {offenceLimit:0}. Amende {amount} DH. Prudence !"
                               : $"Refus d'obtempérer : amende doublée, {amount} DH";
        DriverHud.Hint(GameSession.T(en, fr), 7f);
        if (runner != null && !runner.IsFinished) runner.AddNote(en);
    }
}
