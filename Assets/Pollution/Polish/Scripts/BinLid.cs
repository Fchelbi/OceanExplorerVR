using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The lid of a recycling bin (Blender model RecycleBin, part "Lid", turns around its hinge at the back).
///   - It OPENS when the player brings a piece of trash (held in the hand) near the bin, and closes after.
///   - Good sort (SortingBin.SortedHere = true): stays open a moment + a burst of sparkles of the bin color.
///   - Wrong sort: the lid shakes ("no!") + a small grey puff.
///   - Always Open: for the boat bins (sockets), the lid stays open.
/// The hinge axis is the bin's left-right line, found from the front direction the tool saved (Front Local).
/// </summary>
public class BinLid : MonoBehaviour
{
    public Transform lid;
    [Tooltip("Direction of the bin's front (the side with the symbol and the label), in this object's space.")]
    public Vector3 frontLocal = Vector3.forward;
    public float openAngle = 105f;
    [Tooltip("The lid opens when held trash is closer than this (metres).")]
    public float openDistance = 1.6f;
    public float speed = 360f;        // degrees per second
    public bool alwaysOpen;
    public Color sparkleColor = Color.yellow;

    static readonly string[] TrashTags = { "Plastic", "Glass", "Metal" };
    static readonly List<GameObject> heldTrash = new List<GameObject>();
    static int heldFrame = -1;

    SortingBin bin;
    Quaternion closed;
    Vector3 axis;                     // hinge axis, in the lid's parent space
    float angle, holdOpenUntil, shakeUntil, nextScan;
    bool trashNear;

    void Awake()
    {
        bin = GetComponent<SortingBin>();
        if (lid == null) { enabled = false; return; }
        closed = lid.localRotation;
        Vector3 front = transform.TransformDirection(frontLocal); front.y = 0f; front.Normalize();
        Vector3 axisWorld = Vector3.Cross(Vector3.up, front);
        // Choose the turn direction that LIFTS the front edge of the lid.
        Vector3 edge = front * 0.3f;
        if ((Quaternion.AngleAxis(30f, axisWorld) * edge).y < 0f) axisWorld = -axisWorld;
        axis = lid.parent.InverseTransformDirection(axisWorld);
        if (alwaysOpen) angle = openAngle;
        Apply(0f);
    }

    void OnEnable() { if (bin != null) bin.SortedHere += OnSorted; }
    void OnDisable() { if (bin != null) bin.SortedHere -= OnSorted; }

    void OnSorted(bool good, string tag)
    {
        holdOpenUntil = Time.time + 1.2f;
        Vector3 top = TopOfBin();
        if (good) Sparkles.Burst(top, sparkleColor, 40, 1.8f, 0.07f);
        else
        {
            shakeUntil = Time.time + 0.6f;
            Sparkles.Burst(top, new Color(0.45f, 0.45f, 0.45f), 10, 0.5f, 0.05f);
        }
    }

    void Update()
    {
        if (!alwaysOpen && Time.time >= nextScan)
        {
            nextScan = Time.time + 0.15f;
            trashNear = HeldTrashNear();
        }
        bool open = alwaysOpen || trashNear || Time.time < holdOpenUntil;
        angle = Mathf.MoveTowards(angle, open ? openAngle : 0f, speed * Time.deltaTime);
        float shake = Time.time < shakeUntil ? Mathf.Sin(Time.time * 45f) * 8f * (shakeUntil - Time.time) / 0.6f : 0f;
        Apply(shake);
    }

    void Apply(float extra) => lid.localRotation = Quaternion.AngleAxis(Mathf.Max(0f, angle + extra), axis) * closed;

    /// <summary>True if a piece of trash held in a hand (not in a socket) is near this bin.</summary>
    bool HeldTrashNear()
    {
        if (heldFrame != Time.frameCount)               // one search per frame for all the bins
        {
            heldFrame = Time.frameCount;
            heldTrash.Clear();
            foreach (string t in TrashTags)
                foreach (GameObject g in GameObject.FindGameObjectsWithTag(t))
                    if (g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected
                        && !(grab.firstInteractorSelecting is XRSocketInteractor))
                        heldTrash.Add(g);
        }
        Vector3 p = transform.position;
        foreach (GameObject g in heldTrash)
        {
            if (g == null) continue;
            Vector3 d = g.transform.position - p; d.y = 0f;
            if (d.sqrMagnitude < openDistance * openDistance) return true;
        }
        return false;
    }

    Vector3 TopOfBin()
    {
        Bounds b = new Bounds(transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return new Vector3(b.center.x, b.max.y, b.center.z);
    }
}
