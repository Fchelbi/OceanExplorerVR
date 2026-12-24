using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The reef shows how clean the beach is.
/// Every half second it counts the trash still in the scene (tags Plastic, Glass, Metal).
/// Trash put in a boat socket counts as cleaned (it stays in the scene, but it is stored).
///   health = 1 - remaining trash / trash at the start      (0 = all trash there, 1 = all sorted)
/// Then each coral and seaweed:
///   - color: from grey (dead) to its real color (the color of its own material, made in Blender);
///   - size:  from a bit smaller (dead) to its normal size (healthy).
/// Sorting trash in the bins destroys it (SortingBin), so the count goes down and the reef comes back to life.
/// </summary>
public class ReefHealth : MonoBehaviour
{
    [Tooltip("Renderers of the corals and seaweed (filled by Tools > Ocean Explorer > Spread the reef).")]
    [SerializeField] private Renderer[] corals;
    [Tooltip("Color of a dead coral: dark, washed-out grey.")]
    [SerializeField] private Color deadColor = new Color(0.32f, 0.32f, 0.30f);
    [Tooltip("How much brighter and more colorful the healthy coral is than its Blender color.")]
    [SerializeField] private float colorBoost = 1.35f;
    [Tooltip("Soft glow of a healthy coral (0 = none). The reef shines when it is saved.")]
    [SerializeField] private float healthyGlow = 0.35f;
    [Tooltip("Seconds for the color to move to the new health (smooth change).")]
    [SerializeField] private float fadeTime = 1.5f;
    [Tooltip("On: each coral gets back the color of its own material. Off: uses Healthy Colors below.")]
    [SerializeField] private bool useMaterialColors = true;
    [SerializeField] private Color[] healthyColors;
    [Tooltip("Size of a dead coral, compared to its normal size.")]
    [SerializeField] private float deadSize = 0.8f;
    [SerializeField] private float checkInterval = 0.5f;

    /// <summary>0 = polluted (grey reef), 1 = all trash sorted (colorful reef). Other scripts can read it.</summary>
    public float Health { get; private set; }

    /// <summary>The reef of this scene (null if there is none). Read by the Reef Kit (ReefLife).</summary>
    public static ReefHealth Current { get; private set; }
    /// <summary>The health shown on screen: it follows Health smoothly (fade).</summary>
    public float ShownHealth => shownHealth;

    void OnEnable() => Current = this;
    void OnDisable() { if (Current == this) Current = null; }

    private Material[] materials;     // one copy per coral, so each one can have its own color
    private Color[] healthyTargets;   // the real color of each coral
    private Vector3[] baseScales;     // the normal size of each coral
    private int initialTrash = 0;
    private int lastRemaining = -1;
    private float nextCheck;
    private float shownHealth;        // the health shown on the corals, moves smoothly toward Health
    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    void Start()
    {
        materials = new Material[corals.Length];
        healthyTargets = new Color[corals.Length];
        baseScales = new Vector3[corals.Length];

        for (int i = 0; i < corals.Length; i++)
        {
            if (corals[i] == null) continue;
            materials[i] = corals[i].material;   // .material = a copy for this coral only
            bool ownColor = useMaterialColors || healthyColors == null || healthyColors.Length == 0;
            healthyTargets[i] = Boost(ownColor ? materials[i].color : healthyColors[i % healthyColors.Length]);
            materials[i].EnableKeyword("_EMISSION");
            baseScales[i] = corals[i].transform.localScale;
        }

        UpdateCorals(0f);   // the beach starts polluted: grey reef from the first frame
    }

    void Update()
    {
        // Smooth color change: the shown health moves toward the real health.
        if (!Mathf.Approximately(shownHealth, Health))
        {
            shownHealth = Mathf.MoveTowards(shownHealth, Health, Time.deltaTime / Mathf.Max(fadeTime, 0.01f));
            UpdateCorals(shownHealth);
        }

        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        int remaining = CountTrash();

        if (remaining > initialTrash) initialTrash = remaining;   // the trash at the start (or the most seen)
        if (initialTrash == 0 || remaining == lastRemaining) return;
        lastRemaining = remaining;

        Health = 1f - (float)remaining / initialTrash;   // Update() fades the corals to it

        int pollution = Mathf.RoundToInt(100f * remaining / initialTrash);
        Debug.Log("Pollution : " + pollution + " %");

        if (remaining == 0)
        {
            Debug.Log("Le récif est sauvé ! Tous les déchets ont été triés.");
        }
    }

    static readonly string[] TrashTags = { "Plastic", "Glass", "Metal" };

    int CountTrash()
    {
        int count = 0;
        foreach (string tag in TrashTags)
            foreach (GameObject trash in GameObject.FindGameObjectsWithTag(tag))
                if (!InSocket(trash)) count++;
        return count;
    }

    /// <summary>True if the trash is held by an XR Socket Interactor (put in a boat bin).</summary>
    static bool InSocket(GameObject trash)
    {
        return trash.TryGetComponent(out XRGrabInteractable grab)
            && grab.isSelected
            && grab.firstInteractorSelecting is XRSocketInteractor;
    }

    /// <summary>Brighter and more saturated version of a color (HSV: Hue, Saturation, Value).</summary>
    Color Boost(Color c)
    {
        Color.RGBToHSV(c, out float hue, out float sat, out float val);
        return Color.HSVToRGB(hue, Mathf.Clamp01(sat * colorBoost), Mathf.Clamp01(Mathf.Max(val * colorBoost, 0.85f)));
    }

    void UpdateCorals(float health)
    {
        float sizeFactor = Mathf.Lerp(deadSize, 1f, health);

        for (int i = 0; i < corals.Length; i++)
        {
            if (corals[i] == null) continue;
            // Ease-in: stays grey longer at the start, colors burst at the end.
            float h = health * health;
            materials[i].color = Color.Lerp(deadColor, healthyTargets[i], h);
            materials[i].SetColor(EmissionColor, healthyTargets[i] * (healthyGlow * h));
            corals[i].transform.localScale = baseScales[i] * sizeFactor;   // grows on the spot, stays on the sea floor
        }
    }
}
