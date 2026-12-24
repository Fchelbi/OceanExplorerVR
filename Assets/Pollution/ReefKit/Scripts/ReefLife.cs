using UnityEngine;

/// <summary>
/// "Life comes back" for one Reef Kit object. It reads the cleanliness of the scene
/// (ReefHealth.Current.ShownHealth: 0 = polluted, 1 = all trash sorted) and:
///   - color : grey when polluted -> its real, bright colors when clean (all its materials);
///   - grow  : a bit smaller when polluted (Dead Size), normal size when clean;
///   - appear: hidden until the health reaches "Appear At" (fish, turtle), or until the beach is clean (crabs),
///             then it grows in smoothly.
/// With no ReefHealth in the scene (for example my teammate's scene), everything is healthy and visible.
/// </summary>
public class ReefLife : MonoBehaviour
{
    [Header("Color")]
    public bool colorize = true;
    public Color deadColor = new Color(0.32f, 0.32f, 0.30f);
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

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    static TrashSpawner beachSpawner;

    Material[] mats;
    Color[] healthy;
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
        {
            var list = new System.Collections.Generic.List<Material>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                list.AddRange(r.materials);                 // .materials = copies for this object only
            mats = list.ToArray();
            healthy = new Color[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                healthy[i] = Boost(mats[i].GetColor(BaseColor));
                mats[i].EnableKeyword("_EMISSION");
            }
        }
        if (appearAt > 0f || appearWhenBeachClean) { appear = 0f; SetVisible(false); }
    }

    void Update()
    {
        float h = Health;

        // Appear: grow in when the level is reached.
        if (appear >= 0f && appear < 1f)
        {
            bool ready = appearWhenBeachClean ? BeachClean : h >= appearAt;
            if (!ready) return;
            if (appear == 0f) SetVisible(true);
            appear = Mathf.MoveTowards(appear, 1f, Time.deltaTime / Mathf.Max(appearTime, 0.01f));
            lastHealth = -1f;                               // apply the size below
        }

        if (Mathf.Abs(h - lastHealth) < 0.002f) return;    // nothing changed
        lastHealth = h;

        float grow = Mathf.Lerp(deadSize, 1f, h) * (appear >= 0f ? Mathf.SmoothStep(0f, 1f, appear) : 1f);
        transform.localScale = baseScale * Mathf.Max(grow, 0.001f);

        if (mats == null) return;
        float c = h * h;                                    // stays grey longer, colors burst at the end
        for (int i = 0; i < mats.Length; i++)
        {
            mats[i].SetColor(BaseColor, Color.Lerp(deadColor, healthy[i], c));
            mats[i].SetColor(EmissionColor, healthy[i] * (healthyGlow * c));
        }
    }

    void SetVisible(bool on)
    {
        foreach (Transform child in transform) child.gameObject.SetActive(on);
    }

    Color Boost(Color col)
    {
        Color.RGBToHSV(col, out float hue, out float sat, out float val);
        return Color.HSVToRGB(hue, Mathf.Clamp01(sat * colorBoost), Mathf.Clamp01(val * colorBoost));
    }

    void OnDestroy()
    {
        if (mats != null) foreach (Material m in mats) Destroy(m);
    }
}
