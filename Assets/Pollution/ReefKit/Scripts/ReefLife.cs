using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Life comes back" for one Reef Kit object. It reads the cleanliness of the scene
/// (ReefHealth.Current.ShownHealth: 0 = polluted, 1 = all trash sorted) and:
///   - color : grey when polluted -> its real, bright colors when clean;
///   - grow  : a bit smaller when polluted (Dead Size), normal size when clean;
///   - appear: hidden until the health reaches "Appear At" (anemones, starfish, shells, fish, turtle), or until
///             the beach is clean (crabs), then it grows in smoothly with a few sparkles.
/// Optimization: the health is the same for the whole scene, so all objects of one color SHARE one runtime
/// material (updated once per frame), instead of one copy per object. Fewer materials = cheaper for the Quest.
/// With no ReefHealth in the scene (for example my teammate's scene), everything is healthy and visible.
/// </summary>
public class ReefLife : MonoBehaviour
{
    [Header("Color")]
    public bool colorize = true;
    [Tooltip("How much brighter and more colorful than the material color when healthy.")]
    public float colorBoost = 1.25f;
    [Tooltip("Soft glow when healthy (0 = none).")]
    public float healthyGlow = 0.2f;

    [Header("Size")]
    [Tooltip("Size when polluted, compared to the normal size (1 = does not change).")]
    [Range(0.05f, 1f)] public float deadSize = 0.85f;

    [Header("Appear (animals)")]
    [Tooltip("0 = always visible. Else: hidden until the health reaches this value.")]
    [Range(0f, 1f)] public float appearAt = 0f;
    [Tooltip("On: hidden until all the beach trash is sorted (crabs).")]
    public bool appearWhenBeachClean;
    public float appearTime = 2f;

    static readonly Color DeadColor = new Color(0.32f, 0.32f, 0.30f);
    static readonly Color AppearSparkle = new Color(0.6f, 1f, 0.9f);
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    // ---- Shared runtime materials: one per (original material, glow) ----
    class Shared { public Material mat; public Color healthy; public float glow; }
    static readonly Dictionary<(Material, float), Shared> shared = new Dictionary<(Material, float), Shared>();
    static int lastFrame = -1;
    static float appliedHealth = -1f;
    static TrashSpawner beachSpawner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { shared.Clear(); appliedHealth = -1f; lastFrame = -1; beachSpawner = null; }

    Vector3 baseScale;
    float lastHealth = -1f, appear = -1f;

    /// <summary>Cleanliness of the scene, 0..1 (1 if there is no ReefHealth).</summary>
    public static float Health => ReefHealth.Current != null ? ReefHealth.Current.ShownHealth : 1f;

    /// <summary>True when every piece of trash of the beach spawner was sorted (or there is no spawner).</summary>
    public static bool BeachClean
    {
        get
        {
            if (beachSpawner == null) beachSpawner = FindAnyObjectByType<TrashSpawner>();
            return beachSpawner == null || (beachSpawner.SpawnedCount > 0 && beachSpawner.Remaining == 0);
        }
    }

    void Start()
    {
        baseScale = transform.localScale;
        if (colorize)
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                Material[] list = r.sharedMaterials;
                for (int i = 0; i < list.Length; i++) list[i] = GetShared(list[i]);
                r.sharedMaterials = list;
            }
        if (appearAt > 0f || appearWhenBeachClean) { appear = 0f; SetVisible(false); }
    }

    Material GetShared(Material source)
    {
        if (source == null) return null;
        var key = (source, healthyGlow);
        if (!shared.TryGetValue(key, out Shared s))
        {
            var m = new Material(source) { name = source.name + " (life)" };
            m.EnableKeyword("_EMISSION");
            s = new Shared { mat = m, healthy = Boost(source.GetColor(BaseColor)), glow = healthyGlow };
            shared[key] = s;
            appliedHealth = -1f;                            // paint the new material at the next update
        }
        return s.mat;
    }

    /// <summary>Paints all shared materials, once per frame, only when the health changed.</summary>
    static void UpdateSharedColors(float h)
    {
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        if (Mathf.Abs(h - appliedHealth) < 0.002f) return;
        appliedHealth = h;
        float c = h * h;                                    // stays grey longer, colors burst at the end
        foreach (Shared s in shared.Values)
        {
            if (s.mat == null) continue;
            s.mat.SetColor(BaseColor, Color.Lerp(DeadColor, s.healthy, c));
            s.mat.SetColor(EmissionColor, s.healthy * (s.glow * c));
        }
    }

    void Update()
    {
        float h = Health;
        UpdateSharedColors(h);

        // Appear: grow in when the level is reached.
        if (appear >= 0f && appear < 1f)
        {
            bool ready = appearWhenBeachClean ? BeachClean : h >= appearAt;
            if (!ready) return;
            if (appear == 0f)
            {
                SetVisible(true);
                Sparkles.Burst(transform.position + Vector3.up * 0.15f, AppearSparkle, 12, 0.5f, 0.05f);   // "it comes back!"
            }
            appear = Mathf.MoveTowards(appear, 1f, Time.deltaTime / Mathf.Max(appearTime, 0.01f));
            lastHealth = -1f;                               // apply the size below
        }

        if (Mathf.Abs(h - lastHealth) < 0.002f) return;    // nothing changed
        lastHealth = h;
        float grow = Mathf.Lerp(deadSize, 1f, h) * (appear >= 0f ? Mathf.SmoothStep(0f, 1f, appear) : 1f);
        transform.localScale = baseScale * Mathf.Max(grow, 0.001f);
    }

    void SetVisible(bool on)
    {
        foreach (Renderer r in GetComponents<Renderer>()) r.enabled = on;   // skinned mesh on the root
        foreach (Transform child in transform) child.gameObject.SetActive(on);
    }

    Color Boost(Color col)
    {
        Color.RGBToHSV(col, out float hue, out float sat, out float val);
        return Color.HSVToRGB(hue, Mathf.Clamp01(sat * colorBoost), Mathf.Clamp01(val * colorBoost));
    }
}
