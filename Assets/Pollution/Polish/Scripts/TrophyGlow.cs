using UnityEngine;

/// <summary>
/// The success trophy (coral and shell, made in Blender) that appears on the boat when the 3 sockets are full.
/// When it is switched on (AssemblyStatus shows the SuccessGroup) it:
///   - pops in (grows from 0 with a small bounce) with a burst of golden sparkles;
///   - turns slowly on itself, the pearl floats up and down;
///   - its light pulses softly. Gold particles rise around it all the time (Aura).
/// </summary>
public class TrophyGlow : MonoBehaviour
{
    public Transform spin;
    public Transform pearl;
    public Light glow;
    [Tooltip("Turn speed, degrees per second.")]
    public float spinSpeed = 30f;
    [Tooltip("Seconds to grow in.")]
    public float popTime = 0.7f;
    public Color sparkleColor = new Color(1f, 0.8f, 0.3f);

    Vector3 baseScale, pearlPos;
    float baseIntensity, t;

    void Awake()
    {
        baseScale = transform.localScale;
        if (pearl != null) pearlPos = pearl.localPosition;
        if (glow != null) baseIntensity = glow.intensity;
    }

    void OnEnable()
    {
        t = 0f;
        transform.localScale = Vector3.zero;
        Sparkles.Burst(transform.position + Vector3.up * 0.4f, sparkleColor, 60, 2f, 0.08f);
    }

    void Update()
    {
        t += Time.deltaTime;
        float k = Mathf.Clamp01(t / Mathf.Max(popTime, 0.01f));
        float pop = 1f + 2.7f * Mathf.Pow(k - 1f, 3f) + 1.7f * Mathf.Pow(k - 1f, 2f);   // "ease out back": small bounce
        transform.localScale = baseScale * pop;

        if (spin != null) spin.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        if (pearl != null) pearl.localPosition = pearlPos + Vector3.up * (Mathf.Sin(t * 2f) * 0.012f);
        if (glow != null) glow.intensity = baseIntensity * (0.8f + 0.25f * Mathf.Sin(t * 3f));
    }
}
