using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Boule « cœur du phare » :
/// - flotte à sa place sur les vagues (suit la hauteur réelle de l'eau + léger balancement) ;
/// - ne bouge plus toute seule quand une main ou le Socket la tient ;
/// - si on la lâche ailleurs, elle revient flotter à sa place après un court délai ;
/// - n'entre jamais en collision avec le corps du joueur (elle ne le pousse pas).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class GlobeReturnHome : MonoBehaviour
{
    [Header("Flottaison")]
    [Tooltip("Surfaces d'eau animées. Vide : les PlaneShape animées de la scène sont trouvées automatiquement.")]
    public SkinnedMeshRenderer[] waveSurfaces;
    [Tooltip("Hauteur du centre de la boule au-dessus de l'eau, pour une boule de 1 m (proportionnelle à la taille).")]
    public float floatOffset = 0.15f;
    [Tooltip("Amplitude du balancement pour une boule de 1 m (proportionnelle à la taille).")]
    public float bobAmplitude = 0.06f;
    [Tooltip("Durée d'un balancement, en secondes.")]
    public float bobPeriod = 3.5f;

    [Header("Retour")]
    [Tooltip("Délai avant que la boule lâchée ailleurs revienne flotter, en secondes.")]
    public float returnDelay = 1.5f;
    [Tooltip("Durée du retour, en secondes.")]
    public float returnDuration = 1.5f;

    [Header("Obstacles ignorés")]
    [Tooltip("Décors que la boule traverse (phare, échelle, ponton) : elle ne s'y coince ni tenue, ni en revenant.")]
    public Transform[] sansCollision;

    enum State { Floating, Held, Dropped, Returning }

    Rigidbody body;
    XRGrabInteractable grab;
    WaterSurfaceSampler water;
    Vector3 home;          // position de repos (x, z utilisés ; y recalculé avec l'eau)
    Quaternion homeRotation;
    State state = State.Floating;
    float timer;
    Vector3 returnFrom;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        home = transform.position;
        homeRotation = transform.rotation;
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnSelectEntered);
        grab.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnSelectEntered);
        grab.selectExited.RemoveListener(OnSelectExited);
    }

    // Les réglages sont donnés pour une boule de 1 m : ils suivent l'échelle de l'objet.
    float SizeFactor => Mathf.Abs(transform.lossyScale.y);

    void Start()
    {
        var surfaces = new List<SkinnedMeshRenderer>();
        if (waveSurfaces != null && waveSurfaces.Length > 0) surfaces.AddRange(waveSurfaces);
        else
            foreach (var smr in FindObjectsByType<SkinnedMeshRenderer>())
                if (smr.GetComponentInParent<WaveMorphLoop>() != null) surfaces.Add(smr);
        water = new WaterSurfaceSampler(surfaces, home);

        // Ne jamais pousser le joueur
        var myCollider = GetComponent<Collider>();
        foreach (var cc in FindObjectsByType<CharacterController>())
            if (myCollider != null) Physics.IgnoreCollision(myCollider, cc, true);

        if (myCollider != null && sansCollision != null)
            foreach (var racine in sansCollision)
                if (racine != null)
                    foreach (var c in racine.GetComponentsInChildren<Collider>(true))
                        if (!c.isTrigger && c != myCollider) Physics.IgnoreCollision(myCollider, c, true);   // le Socket (trigger) reste actif

        transform.position = FloatTarget();
        body.position = transform.position;
    }

    void OnSelectEntered(SelectEnterEventArgs args) => state = State.Held;

    void OnSelectExited(SelectExitEventArgs args)
    {
        if (grab.isSelected) return; // passée d'une main à l'autre
        state = State.Dropped;
        timer = 0f;
    }

    /// <summary>Position de flottaison actuelle (suit les vagues).</summary>
    Vector3 FloatTarget()
    {
        float y = home.y;
        if (water != null && water.IsValid) y = water.SampleHeight() + floatOffset * SizeFactor;
        y += Mathf.Sin(Time.time * 2f * Mathf.PI / Mathf.Max(0.1f, bobPeriod)) * bobAmplitude * SizeFactor;
        return new Vector3(home.x, y, home.z);
    }

    void FixedUpdate()
    {
        if (grab.isSelected) { state = State.Held; return; }

        switch (state)
        {
            case State.Floating:
                DriveTo(FloatTarget(), homeRotation, 1f);
                break;

            case State.Dropped:
                timer += Time.fixedDeltaTime;
                if (timer >= returnDelay)
                {
                    state = State.Returning;
                    timer = 0f;
                    returnFrom = body.position;
                }
                break;

            case State.Returning:
                timer += Time.fixedDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(timer / Mathf.Max(0.05f, returnDuration)));
                DriveTo(Vector3.Lerp(returnFrom, FloatTarget(), k), Quaternion.Slerp(body.rotation, homeRotation, k), 1f);
                if (k >= 1f) state = State.Floating;
                break;

            case State.Held:
                // Plus tenue et pas encore notifiée : on la considère lâchée
                state = State.Dropped;
                timer = 0f;
                break;
        }
    }

    // Pilote le Rigidbody (non cinématique) par sa vitesse : compatible avec le Grab.
    void DriveTo(Vector3 target, Quaternion rotation, float strength)
    {
        if (body.isKinematic) { body.MovePosition(target); body.MoveRotation(rotation); return; }
        body.linearVelocity = (target - body.position) * (strength / Time.fixedDeltaTime);
        body.angularVelocity = Vector3.zero;
        body.MoveRotation(rotation);
    }
}
