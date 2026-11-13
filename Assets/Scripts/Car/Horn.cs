using UnityEngine;

/// <summary>Plays the horn sound while the horn button is held.</summary>
[RequireComponent(typeof(AudioSource))]
public class Horn : MonoBehaviour
{
    [SerializeField] CarInput input;

    AudioSource source;

    public bool IsSounding => source != null && source.isPlaying;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        bool ok = Guard.Assigned(this, input, nameof(input))
                & Guard.Assigned(this, source.clip, "AudioSource.clip");
        if (!ok) enabled = false;
        source.loop = true;
        source.playOnAwake = false;
    }

    void OnEnable()
    {
        input.HornPressed += Play;
        input.HornReleased += Stop;
    }

    void OnDisable()
    {
        if (input == null) return;
        input.HornPressed -= Play;
        input.HornReleased -= Stop;
        Stop();
    }

    void Play() => source.Play();
    void Stop() { if (source != null) source.Stop(); }
}
