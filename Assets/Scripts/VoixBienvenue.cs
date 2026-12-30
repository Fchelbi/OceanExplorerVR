using System.Collections;
using UnityEngine;

public class VoixBienvenue : MonoBehaviour
{
    public AudioClip clip;
    public float delay = 1f;
    [Range(1f, 8f)] public float gain = 3f;   // 9addech nkabbrou el sout
    static bool dejaJouee;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() => dejaJouee = false;

    IEnumerator Start()
    {
        if (dejaJouee || !clip) yield break;
        yield return new WaitForSeconds(delay);
        dejaJouee = true;
        var source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 0f;
        source.PlayOneShot(Boost(clip));
    }

    AudioClip Boost(AudioClip c)
    {
        var data = new float[c.samples * c.channels];
        if (!c.GetData(data, 0)) return c;
        for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i] * gain, -1f, 1f);
        var louder = AudioClip.Create(c.name, c.samples, c.channels, c.frequency, false);
        louder.SetData(data, 0);
        return louder;
    }
}