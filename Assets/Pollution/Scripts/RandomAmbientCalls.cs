using UnityEngine;

/// <summary>
/// Natural ambient animal calls (seagulls): instead of a loop that repeats, ONE short call is played
/// at a random moment (every 6 to 12 s), from a random place in the sky, with a slightly different pitch
/// and volume each time. So it never sounds the same twice.
/// Put real recordings in "Calls" (for example CC0 seagulls from freesound.org) to replace the made ones.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class RandomAmbientCalls : MonoBehaviour
{
    public AudioClip[] calls;
    [Tooltip("Seconds between two calls (random between min and max).")]
    public float minDelay = 6f, maxDelay = 12f;
    [Range(0f, 1f)] public float volume = 0.25f;
    [Tooltip("Random pitch: 0.1 = from 0.9 to 1.1 (a different bird each time).")]
    public float pitchVariation = 0.1f;
    [Tooltip("The birds fly around this point, at this distance (metres).")]
    public float radius = 15f;
    public float minHeight = 6f, maxHeight = 14f;

    AudioSource source;
    Vector3 center;
    float nextCall;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 1f;                        // 3D: you hear where the bird is
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 5f;
        source.maxDistance = 60f;
        center = transform.position;
        nextCall = Time.time + Random.Range(2f, minDelay);   // first call soon, but not at once
    }

    void Update()
    {
        if (calls == null || calls.Length == 0 || Time.time < nextCall) return;
        nextCall = Time.time + Random.Range(minDelay, maxDelay);

        Vector2 around = Random.insideUnitCircle.normalized * Random.Range(radius * 0.5f, radius);
        transform.position = center + new Vector3(around.x, Random.Range(minHeight, maxHeight), around.y);
        source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        source.PlayOneShot(calls[Random.Range(0, calls.Length)], volume * Random.Range(0.6f, 1f));
    }
}
