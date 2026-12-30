using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Guided boat ride (no steering: the boat moves by itself, the navigation module of the team is not touched).
///   AtShore : the rowing boat waits at the shore. The player teleports onto the glowing circle inside it.
///   ToSea   : "Allons nettoyer la mer !" — the boat slowly follows the path to the polluted area, then stops.
///   AtSea   : floating trash all around. The player takes it with the ray (one click) and drops it in the
///             sorting crate of the boat (3 compartments = 3 Sorting Bins: plastique, verre, métal).
///   ToWreck : when the sea area is clean (SeaTrash zone Sea), the boat goes back to the wreck.
///   AtWreck : the player teleports onto the deck for the boat-bins step.
/// The player is carried by the boat (moved by the same amount each frame). Only the boat MODEL rocks gently
/// (roll, pitch, small bob): the player's view stays level (more comfortable in VR).
/// </summary>
public class BoatRide : MonoBehaviour
{
    public enum State { AtShore, ToSea, AtSea, ToWreck, AtWreck }

    [Header("Parts")]
    public Transform model;                  // the rocking model (child)
    public Transform seat;                   // where the player stands
    public TeleportationAnchor anchor;
    public SortingBin[] crates;

    [Header("Path (world points, made by the Sea 3 tool)")]
    public Vector3[] toSea;
    public Vector3[] toWreck;
    public float speed = 1.1f;
    [Tooltip("Degrees per second when the boat turns.")]
    public float turnSpeed = 18f;

    [Header("Rocking")]
    public float rockAngle = 2.5f;
    public float bob = 0.03f;

    [Header("Voice")]
    public PollutionAudio voice;
    public AudioClip startVoice;             // "Allons nettoyer la mer !"
    public AudioClip cleanVoice;             // "Bravo, la mer est propre ! On retourne à l'épave."

    public static BoatRide Instance { get; private set; }
    public State Current { get; private set; } = State.AtShore;
    /// <summary>True while the player stands in the boat.</summary>
    public bool PlayerAboard { get; private set; }
    /// <summary>The boat is going to / waiting at the polluted area (step "Nettoie la mer").</summary>
    public bool AtOrToSea => Current == State.ToSea || Current == State.AtSea;

    Vector3[] path;
    int next;
    float moved, aboardTime, cleanTime = -1f;
    Vector3 modelPos;
    Quaternion modelRot;

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    void Start()
    {
        if (model != null) { modelPos = model.localPosition; modelRot = model.localRotation; }
        foreach (SortingBin c in crates) if (c != null) c.SortedHere += (good, tag) => OnSorted(c, good, tag);
    }

    void OnSorted(SortingBin crate, bool good, string tag)
    {
        if (!good) return;
        Color col = tag == "Plastic" ? new Color(1f, 0.82f, 0.25f) : tag == "Glass" ? new Color(0.36f, 0.89f, 0.48f) : new Color(0.31f, 0.66f, 1f);
        Sparkles.Burst(crate.transform.position + Vector3.up * 0.15f, col, 25, 1.2f, 0.05f);
    }

    /// <summary>Starts the ride to the sea (or straight back to the wreck if the sea is already clean).</summary>
    public void StartRide()
    {
        if (Current != State.AtShore) return;
        if (voice != null && startVoice != null) voice.SayLine(startVoice);
        Go(State.ToSea, toSea);
    }

    void Go(State s, Vector3[] p)
    {
        Current = s;
        path = p;
        next = 0;
        moved = 0f;
    }

    void Update()
    {
        // Is the player in the boat? (head above the hull, not too high)
        Transform head = PlayerRig.Head;
        if (head != null)
        {
            Vector3 local = transform.InverseTransformPoint(head.position);
            PlayerAboard = Mathf.Abs(local.x) < 0.75f && Mathf.Abs(local.z) < 1.6f && local.y > 0f && local.y < 2.6f;
        }
        aboardTime = PlayerAboard ? aboardTime + Time.deltaTime : 0f;

        switch (Current)
        {
            case State.AtShore:
                if (aboardTime > 0.6f) StartRide();
                break;
            case State.ToSea:
                if (Follow()) Current = State.AtSea;
                break;
            case State.AtSea:
                if (SeaTrash.RemainingOf(SeaTrash.Zone.Sea) == 0)
                {
                    if (cleanTime < 0f)
                    {
                        cleanTime = Time.time;
                        if (voice != null && cleanVoice != null) voice.SayLine(cleanVoice);
                    }
                    if (Time.time - cleanTime > 2.5f) Go(State.ToWreck, toWreck);
                }
                break;
            case State.ToWreck:
                if (Follow()) Current = State.AtWreck;
                break;
        }
        Rock();
    }

    /// <summary>Moves along the path; true when the last point is reached.</summary>
    bool Follow()
    {
        if (path == null || next >= path.Length) return true;
        Vector3 pos = transform.position;
        Quaternion rot = transform.rotation;

        Vector3 target = new Vector3(path[next].x, pos.y, path[next].z);
        Vector3 to = target - pos;
        float left = to.magnitude;
        for (int i = next + 1; i < path.Length; i++) left += Vector3.Distance(path[i - 1], path[i]);

        // Soft start (2 s) and soft stop (last 3 m).
        float v = speed * Mathf.Clamp01(moved / (speed * 2f) + 0.15f) * Mathf.Clamp(left / 3f, 0.12f, 1f);
        float step = Mathf.Min(v * Time.deltaTime, to.magnitude);
        Vector3 newPos = pos + (to.sqrMagnitude > 1e-6f ? to.normalized * step : Vector3.zero);
        moved += step;
        Quaternion newRot = rot;
        if (to.sqrMagnitude > 0.04f)
            newRot = Quaternion.RotateTowards(rot, Quaternion.LookRotation(new Vector3(to.x, 0f, to.z), Vector3.up), turnSpeed * Time.deltaTime);

        // Carry the player: same move, same turn around the boat.
        if (PlayerAboard)
        {
            float yaw = Mathf.DeltaAngle(rot.eulerAngles.y, newRot.eulerAngles.y);
            PlayerRig.Turn(yaw, pos);
            PlayerRig.Move(newPos - pos);
        }
        transform.SetPositionAndRotation(newPos, newRot);

        if (to.magnitude < 0.05f) next++;
        return next >= path.Length;
    }

    void Rock()
    {
        if (model == null) return;
        float t = Time.time;
        model.localRotation = modelRot * Quaternion.Euler(Mathf.Sin(t * 0.9f) * rockAngle * 0.6f, 0f, Mathf.Sin(t * 0.7f + 1f) * rockAngle);
        model.localPosition = modelPos + Vector3.up * (Mathf.Sin(t * 1.1f) * bob);
    }
}
