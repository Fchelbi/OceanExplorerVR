using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Boule attrapable en VR : la ramène doucement à sa position de départ
/// si elle s'éloigne trop (et qu'aucune main ne la tient).
/// Peut aussi placer sa position de départ devant la tête du joueur au lancement.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class GlobeReturnHome : MonoBehaviour
{
    [Header("Position de départ")]
    [Tooltip("Au lancement, place la boule devant la caméra du joueur (utile car la hauteur de la tête change entre simulateur et casque).")]
    public bool placeInFrontOfCameraOnStart = true;
    [Tooltip("Distance devant la tête, en mètres.")]
    public float distanceInFront = 0.45f;
    [Tooltip("Hauteur sous les yeux, en mètres.")]
    public float heightBelowEyes = 0.25f;
    [Tooltip("Attente avant de se placer, pour laisser le suivi du casque démarrer.")]
    public float placeDelay = 0.5f;

    [Header("Retour automatique")]
    [Tooltip("Au-delà de cette distance (en mètres) de la position de départ, la boule revient.")]
    public float maxDistance = 2f;
    [Tooltip("Durée du retour, en secondes.")]
    public float returnDuration = 1f;

    Rigidbody body;
    XRGrabInteractable grab;
    Vector3 homePosition;
    Quaternion homeRotation;
    bool returning;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        SetHomeHere();
    }

    IEnumerator Start()
    {
        if (!placeInFrontOfCameraOnStart) yield break;
        yield return new WaitForSeconds(placeDelay);

        var cam = Camera.main;
        if (cam == null || grab.isSelected) yield break;

        Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f) flatForward = cam.transform.parent ? cam.transform.parent.forward : Vector3.forward;
        flatForward.Normalize();

        transform.position = cam.transform.position + flatForward * distanceInFront + Vector3.down * heightBelowEyes;
        StopMotion();
        SetHomeHere();
    }

    /// <summary>Enregistre la position actuelle comme position de départ.</summary>
    public void SetHomeHere()
    {
        homePosition = transform.position;
        homeRotation = transform.rotation;
    }

    void FixedUpdate()
    {
        if (returning || grab.isSelected) return;
        if ((transform.position - homePosition).sqrMagnitude > maxDistance * maxDistance)
            StartCoroutine(ReturnHome());
    }

    IEnumerator ReturnHome()
    {
        // Le Rigidbody reste non cinématique : on le pilote par sa vitesse,
        // pour ne pas perturber le Grab si le joueur la rattrape en route.
        returning = true;
        StopMotion();

        Vector3 fromPos = body.position;
        Quaternion fromRot = body.rotation;
        float duration = Mathf.Max(0.05f, returnDuration);
        for (float t = 0f; t < duration; t += Time.fixedDeltaTime)
        {
            yield return new WaitForFixedUpdate();
            if (grab.isSelected) { returning = false; yield break; } // rattrapée en route
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t + Time.fixedDeltaTime) / duration));
            Vector3 target = Vector3.Lerp(fromPos, homePosition, k);
            body.linearVelocity = (target - body.position) / Time.fixedDeltaTime;
            body.MoveRotation(Quaternion.Slerp(fromRot, homeRotation, k));
        }
        yield return new WaitForFixedUpdate();
        if (!grab.isSelected)
        {
            body.position = homePosition;
            body.rotation = homeRotation;
            transform.SetPositionAndRotation(homePosition, homeRotation);
            StopMotion();
        }
        returning = false;
    }

    void StopMotion()
    {
        if (body.isKinematic) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }
}
