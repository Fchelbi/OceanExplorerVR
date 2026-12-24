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
    [SerializeField] private Color deadColor = Color.gray;
    [Tooltip("On: each coral gets back the color of its own material. Off: uses Healthy Colors below.")]
    [SerializeField] private bool useMaterialColors = true;
    [SerializeField] private Color[] healthyColors;
    [Tooltip("Size of a dead coral, compared to its normal size.")]
    [SerializeField] private float deadSize = 0.8f;
    [SerializeField] private float checkInterval = 0.5f;

    /// <summary>0 = polluted (grey reef), 1 = all trash sorted (colorful reef). Other scripts can read it.</summary>
    public float Health { get; private set; }

    private Material[] materials;     // one copy per coral, so each one can have its own color
    private Color[] healthyTargets;   // the real color of each coral
    private Vector3[] baseScales;     // the normal size of each coral
    private int initialTrash = 0;
    private int lastRemaining = -1;
    private float nextCheck;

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
            healthyTargets[i] = ownColor ? materials[i].color : healthyColors[i % healthyColors.Length];
            baseScales[i] = corals[i].transform.localScale;
        }

        UpdateCorals(0f);   // the beach starts polluted: grey reef from the first frame
    }

    void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        int remaining = CountTrash();

        if (remaining > initialTrash) initialTrash = remaining;   // the trash at the start (or the most seen)
        if (initialTrash == 0 || remaining == lastRemaining) return;
        lastRemaining = remaining;

        Health = 1f - (float)remaining / initialTrash;
        UpdateCorals(Health);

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

    void UpdateCorals(float health)
    {
        float sizeFactor = Mathf.Lerp(deadSize, 1f, health);

        for (int i = 0; i < corals.Length; i++)
        {
            if (corals[i] == null) continue;
            materials[i].color = Color.Lerp(deadColor, healthyTargets[i], health);
            corals[i].transform.localScale = baseScales[i] * sizeFactor;   // grows on the spot, stays on the sea floor
        }
    }
}
