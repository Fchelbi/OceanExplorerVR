using System.Collections;
using UnityEngine;

/// <summary>
/// Au lancement, place cet objet par rapport à la tête du joueur (caméra),
/// pour qu'il reste à portée de main quelle que soit la hauteur du casque.
/// </summary>
public class PlaceRelativeToHead : MonoBehaviour
{
    [Tooltip("Distance devant la tête, en mètres.")]
    public float forward = 0.55f;
    [Tooltip("Décalage sur le côté, en mètres (positif = à droite).")]
    public float right = 0.35f;
    [Tooltip("Distance sous les yeux, en mètres.")]
    public float below = 0.45f;
    [Tooltip("Attente avant de se placer, pour laisser le suivi du casque démarrer.")]
    public float delay = 0.5f;

    IEnumerator Start()
    {
        yield return new WaitForSeconds(delay);

        var cam = Camera.main;
        if (cam == null) yield break;

        Vector3 flatForward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f) flatForward = cam.transform.parent ? cam.transform.parent.forward : Vector3.forward;
        flatForward.Normalize();
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatForward);

        transform.position = cam.transform.position + flatForward * forward + flatRight * right + Vector3.down * below;
        transform.rotation = Quaternion.LookRotation(-flatForward, Vector3.up);
    }
}
