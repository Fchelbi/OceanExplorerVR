using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Dans le XR Device Simulator, le casque simulé démarre à hauteur 0 (au niveau du sol).
/// Ce script remonte le "Camera Offset" à une hauteur d'yeux réaliste,
/// UNIQUEMENT si le seul casque présent est le casque simulé.
/// Avec un vrai casque, rien n'est modifié : la hauteur réelle du joueur est utilisée.
/// A placer sur le XR Origin.
/// </summary>
public class SimulatorEyeHeight : MonoBehaviour
{
    [Tooltip("Objet 'Camera Offset' du XR Origin.")]
    public Transform cameraOffset;
    [Tooltip("Hauteur des yeux voulue dans le simulateur, en mètres.")]
    public float simulatedEyeHeight = 1.6f;
    [Tooltip("Attente pour laisser les appareils (simulés ou réels) se connecter.")]
    public float delay = 0.5f;

    IEnumerator Start()
    {
        yield return new WaitForSeconds(delay);
        if (cameraOffset == null) yield break;

        bool simulatedHmd = false, realHmd = false;
        foreach (var device in InputSystem.devices)
        {
            if (!(device is UnityEngine.InputSystem.XR.XRHMD)) continue;
            if (device.GetType().Name.Contains("Simulated")) simulatedHmd = true;
            else realHmd = true;
        }

        if (simulatedHmd && !realHmd)
        {
            var p = cameraOffset.localPosition;
            cameraOffset.localPosition = new Vector3(p.x, simulatedEyeHeight, p.z);
        }
    }
}
