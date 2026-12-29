using UnityEngine;

/// <summary>
/// ONE particle system for all the little sparkle bursts of the scene (good sort, reef life appearing, trophy).
/// Sparkles.Burst(position, color) emits a few glowing dots there (ParticleSystem.Emit), so the whole scene
/// draws its sparkles in 1 draw call instead of one particle system per object. Good for the Quest.
/// The "Sparkles" object is created by Tools > Ocean Explorer > Build Reef Kit / Polish bins.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class Sparkles : MonoBehaviour
{
    static Sparkles main;
    ParticleSystem ps;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() => main = null;

    void Awake()
    {
        ps = GetComponent<ParticleSystem>();
        if (main == null) main = this;
    }

    /// <summary>Emits `count` sparkles at `position`, flying up and out at about `speed` m/s.</summary>
    public static void Burst(Vector3 position, Color color, int count = 30, float speed = 1.2f, float size = 0.06f)
    {
        if (main == null) main = FindAnyObjectByType<Sparkles>();
        if (main == null) return;
        var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int i = 0; i < count; i++)
        {
            p.position = position + Random.insideUnitSphere * 0.08f;
            p.velocity = (Random.onUnitSphere + Vector3.up * 1.3f).normalized * speed * Random.Range(0.4f, 1f);
            p.startColor = Color.Lerp(color, Color.white, Random.Range(0f, 0.6f));
            p.startSize = size * Random.Range(0.5f, 1.3f);
            p.startLifetime = Random.Range(0.6f, 1.3f);
            main.ps.Emit(p, 1);
        }
    }
}
