using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Bonus: a sea turtle trapped in a lost fishing net ("ghost net") at the water's edge.
///   Trapped : it struggles (flippers and head move fast and small).
///   The player GRABS the net (XR Grab Interactable, or G in desktop mode): the turtle is free.
///   Free    : happy sound + voice "Merci ! Tu as sauvé une tortue." + sparkles, it turns to the sea, crawls
///             on the sand, then swims down into the water and disappears. When the player lets go of the
///             net, the net disappears in sparkles (removed from the sea).
/// GuidedPath listens to Rescued: +50 points and a bonus line on the final screen.
/// </summary>
public class TurtleRescue : MonoBehaviour
{
    public static TurtleRescue Instance { get; private set; }
    /// <summary>Raised once, when the turtle is freed.</summary>
    public static event System.Action Rescued;
    public bool Saved { get; private set; }

    public Transform turtle;
    public XRGrabInteractable net;
    public PollutionAudio voice;
    public AudioClip happySound;
    public AudioClip thanksVoice;      // "Merci ! Tu as sauvé une tortue."

    [Header("Escape")]
    public Vector3 seaDirection = Vector3.forward;
    public float waterY;
    public float crawlSpeed = 0.35f;
    public float swimSpeed = 0.6f;
    public float swimTime = 14f;

    readonly List<Transform> flippers = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();
    Transform head;
    Quaternion headRest;
    float freedAt;
    bool gone;

    void Awake()
    {
        Instance = this;
        foreach (Transform t in turtle.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.StartsWith("Flipper")) { flippers.Add(t); rest.Add(t.localRotation); }
            if (t.name == "Head") { head = t; headRest = t.localRotation; }
        }
    }

    void OnEnable()
    {
        if (net == null) return;
        net.selectEntered.AddListener(OnNetGrabbed);
        net.selectExited.AddListener(OnNetReleased);
    }

    void OnDisable()
    {
        if (net != null)
        {
            net.selectEntered.RemoveListener(OnNetGrabbed);
            net.selectExited.RemoveListener(OnNetReleased);
        }
        if (Instance == this) Instance = null;
    }

    void OnNetGrabbed(SelectEnterEventArgs args) => Free();
    void OnNetReleased(SelectExitEventArgs args)
    {
        if (isActiveAndEnabled) StartCoroutine(Dissolve(net.transform, false));
        else net.gameObject.SetActive(false);                    // the turtle is already gone
    }

    /// <summary>Desktop mode (G key): frees the turtle, the net flies up and disappears.</summary>
    public void FreeDesktop()
    {
        Free();
        StartCoroutine(Dissolve(net.transform, true));
    }

    void Free()
    {
        if (Saved) return;
        Saved = true;
        freedAt = Time.time;
        net.transform.SetParent(null, true);                      // the net stays in the hand, the turtle leaves
        if (happySound != null) AudioSource.PlayClipAtPoint(happySound, turtle.position);
        if (voice != null && thanksVoice != null) voice.SayLine(thanksVoice);
        Sparkles.Burst(turtle.position + Vector3.up * 0.3f, new Color(0.4f, 1f, 0.7f), 50, 1.5f, 0.07f);
        Rescued?.Invoke();
    }

    IEnumerator Dissolve(Transform t, bool flyUp)
    {
        yield return new WaitForSeconds(0.3f);
        Vector3 start = t.localScale, pos = t.position;
        Sparkles.Burst(t.position, new Color(0.5f, 0.9f, 1f), 30, 1f, 0.06f);
        for (float k = 0f; k < 1f; k += Time.deltaTime / 0.6f)
        {
            t.localScale = start * (1f - k);
            if (flyUp) t.position = pos + Vector3.up * k * 0.6f;
            yield return null;
        }
        t.gameObject.SetActive(false);
    }

    void Update()
    {
        if (gone) return;
        if (!Saved) { Struggle(); return; }

        float t = Time.time - freedAt;
        // 1. Turn to the sea (first second), 2. crawl / swim forward, 3. disappear at the end.
        Quaternion toSea = Quaternion.LookRotation(new Vector3(seaDirection.x, 0f, seaDirection.z), Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, toSea, 120f * Time.deltaTime);

        Vector3 p = transform.position;
        float ground = GroundY(p);
        bool inWater = ground < waterY - 0.25f;
        if (t > 0.8f) p += transform.forward * (inWater ? swimSpeed : crawlSpeed) * Time.deltaTime;
        float targetY = inWater ? Mathf.Max(ground + 0.15f, waterY - 0.7f) : ground;
        p.y = Mathf.MoveTowards(p.y, targetY, Time.deltaTime * (inWater ? 0.3f : 2f));
        transform.position = p;
        Flap(inWater ? 3f : 5f, inWater ? 35f : 22f);

        if (t > swimTime)
        {
            float k = Mathf.Clamp01((t - swimTime) / 1.5f);
            transform.localScale = Vector3.one * (1f - k);
            if (k >= 1f) { gone = true; gameObject.SetActive(false); }
        }
    }

    void Struggle()
    {
        Flap(9f, 14f);
        if (head != null)
            head.localRotation = headRest * Quaternion.Euler(0f, Mathf.Sin(Time.time * 6f) * 12f, Mathf.Sin(Time.time * 4f) * 6f);
    }

    void Flap(float speed, float angle)
    {
        for (int i = 0; i < flippers.Count; i++)
        {
            Transform f = flippers[i];
            bool front = f.name.Length > 7 && f.name[7] == 'F';
            float side = f.name.EndsWith("L") ? 1f : -1f;
            float a = Mathf.Sin(Time.time * speed + (front ? 0f : 1.5f) + i) * angle * (front ? 1f : 0.6f) * side;
            Vector3 axis = f.parent.InverseTransformDirection(transform.forward);
            f.localRotation = Quaternion.AngleAxis(a, axis) * rest[i];
        }
    }

    float GroundY(Vector3 p)
    {
        Terrain sand = Terrain.activeTerrain;
        if (sand != null) return sand.SampleHeight(p) + sand.transform.position.y;
        return Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 10f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : p.y;
    }
}
