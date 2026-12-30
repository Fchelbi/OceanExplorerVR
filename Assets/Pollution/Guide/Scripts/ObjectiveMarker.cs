using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// "Where do I go now?" A yellow arrow floats (bobs and turns) above the NEXT target, and a ring pulses on the
/// ground around it. The target follows the guided path (GuidedPath.Step):
///   step 0  the metal detector on the sand
///   step 1  the nearest beach / shore / reef trash -> when a trash is in the hand: the nearest bin of its color
///   step 2  the teleport circle in the rowing boat -> in the boat: the nearest sea trash, or the crate compartment
///   step 3  the nearest trash left    -> when a trash is in the hand: the boat bin of its type that is still empty
///   step 4  the dive station (button)
/// Light for the Quest: 2 small meshes, 2 materials, the target is searched only 4 times per second.
/// </summary>
public class ObjectiveMarker : MonoBehaviour
{
    public GuidedPath guide;
    public Transform arrow;
    public Transform ring;
    public Renderer ringRenderer;

    [Header("Look")]
    [Tooltip("Height of the arrow tip above the top of the target (metres).")]
    public float height = 0.35f;
    public float bob = 0.08f;
    public float spinSpeed = 90f;
    [Tooltip("Seconds of one ring pulse.")]
    public float pulseTime = 1.6f;

    static readonly string[] TrashTags = { "Plastic", "Glass", "Metal" };
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    Transform target;
    Renderer[] targetRenderers;
    float nextSearch;
    Material ringMat;
    Color ringColor;
    TrashSpawner spawner;
    readonly List<SortingBin> bins = new List<SortingBin>();

    void Start()
    {
        if (guide == null) guide = FindAnyObjectByType<GuidedPath>();
        spawner = FindAnyObjectByType<TrashSpawner>();
        bins.AddRange(FindObjectsByType<SortingBin>(FindObjectsInactive.Exclude));
        if (ringRenderer != null)
        {
            ringMat = ringRenderer.material;                   // own copy: its alpha is animated
            ringColor = ringMat.GetColor(BaseColor);
        }
    }

    void Update()
    {
        if (Time.time >= nextSearch)
        {
            nextSearch = Time.time + 0.25f;
            Transform t = FindTarget();
            if (t != target)
            {
                target = t;
                targetRenderers = t != null ? t.GetComponentsInChildren<Renderer>() : null;
            }
        }

        bool show = target != null && target.gameObject.activeInHierarchy;
        arrow.gameObject.SetActive(show);
        ring.gameObject.SetActive(show);
        if (!show) return;

        Bounds b = TargetBounds();
        float t01 = (Time.time % pulseTime) / pulseTime;
        arrow.position = new Vector3(b.center.x, b.max.y + height + Mathf.Sin(Time.time * 3f) * bob, b.center.z);
        arrow.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

        float size = Mathf.Max(b.extents.x, b.extents.z) * 2f * 1.3f + 0.3f;
        ring.position = new Vector3(b.center.x, b.min.y + 0.02f, b.center.z);
        ring.localScale = Vector3.one * size * (0.7f + 0.6f * t01);
        if (ringMat != null)
        {
            Color c = ringColor;
            c.a *= 1f - t01;                                   // grows and fades
            ringMat.SetColor(BaseColor, c);
        }
    }

    Bounds TargetBounds()
    {
        var b = new Bounds(target.position, Vector3.zero);
        bool any = false;
        if (targetRenderers != null)
            foreach (Renderer r in targetRenderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
        return b;
    }

    // ---------------- What is the next target? ----------------

    Transform FindTarget()
    {
        int step = guide != null ? guide.Step : 1;
        GameObject held = HeldTrash();
        switch (step)
        {
            case 0:
                return DetectorDevice.Instance != null && !DetectorDevice.Instance.Held ? DetectorDevice.Instance.transform : null;
            case 1:
            {
                if (held != null) return BinFor(held.tag);
                var list = new List<GameObject>();
                if (spawner != null) list.AddRange(spawner.Spawned);
                if (SeaTrash.Instance != null) list.AddRange(SeaTrash.Instance.Left(SeaTrash.Zone.Shore, SeaTrash.Zone.Reef));
                Transform beach = Nearest(list);
                return beach != null ? beach : Nearest(AllFreeTrash());
            }
            case 2:
            {
                BoatRide boat = BoatRide.Instance;
                if (boat != null && !boat.PlayerAboard) return boat.anchor != null ? boat.anchor.transform : boat.transform;
                if (held != null) return BinFor(held.tag);
                return SeaTrash.Instance != null ? Nearest(SeaTrash.Instance.Left(SeaTrash.Zone.Sea)) : null;
            }
            case 3:
                if (held != null) return BoatBinFor(held.tag);
                return Nearest(AllFreeTrash());
            default:
                DiveButton dive = FindAnyObjectByType<DiveButton>();
                return dive != null ? dive.transform : null;
        }
    }

    /// <summary>The trash in the player's hand (VR grab or G key), or null.</summary>
    public static GameObject HeldTrash()
    {
        foreach (string tag in TrashTags)
            foreach (GameObject g in GameObject.FindGameObjectsWithTag(tag))
            {
                if (DesktopControls.IsCarried(g)) return g;
                if (g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected
                    && !(grab.firstInteractorSelecting is XRSocketInteractor)) return g;
            }
        return null;
    }

    static List<GameObject> AllFreeTrash()
    {
        var list = new List<GameObject>();
        foreach (string tag in TrashTags)
            foreach (GameObject g in GameObject.FindGameObjectsWithTag(tag))
                if (!(g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected)) list.Add(g);
        return list;
    }

    Transform Nearest(IReadOnlyList<GameObject> list)
    {
        if (list == null) return null;
        Vector3 me = Camera.main != null ? Camera.main.transform.position : transform.position;
        Transform best = null;
        float bestD = float.MaxValue;
        foreach (GameObject g in list)
        {
            if (g == null || !g.activeInHierarchy) continue;
            if (g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected) continue;
            float d = (g.transform.position - me).sqrMagnitude;
            if (d < bestD) { bestD = d; best = g.transform; }
        }
        return best;
    }

    /// <summary>The nearest bin of this color (a beach bin, or a compartment of the boat crate).</summary>
    Transform BinFor(string tag)
    {
        Vector3 me = Camera.main != null ? Camera.main.transform.position : transform.position;
        Transform best = null;
        float bestD = float.MaxValue;
        foreach (SortingBin b in bins)
        {
            if (b == null || b.AcceptedTag != tag) continue;
            float d = (b.transform.position - me).sqrMagnitude;
            if (d < bestD) { bestD = d; best = b.transform; }
        }
        return best;
    }

    static Transform BoatBinFor(string tag)
    {
        GameObject bin = GameObject.Find("Boat_Bin_" + tag);
        if (bin == null) return null;
        var socket = bin.GetComponentInChildren<XRSocketInteractor>();
        return socket != null && socket.hasSelection ? null : bin.transform;   // already full: nothing to show
    }
}
