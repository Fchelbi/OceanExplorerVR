using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;

/// <summary>
/// Garantit que les deux manettes s'affichent, avec un vrai casque comme avec le XR Device Simulator.
/// - Vrai casque : le simulateur est éteint avant son démarrage. Sinon il retire le vrai casque et
///   ajoute ses propres manettes, qui prennent la place des vraies.
/// - Simulateur : les appareils simulés restés d'une partie précédente sont retirés. Jamais suivis,
///   ils feraient croire au XR Input Modality Manager qu'aucune manette n'est présente.
/// A placer sur l'objet "XR Device Simulator". Passe avant tous les scripts du simulateur (-29995).
/// </summary>
[DefaultExecutionOrder(-30100)]
public class CasqueOuSimulateur : MonoBehaviour
{
    void Awake()
    {
        if (VraiCasque())
        {
            gameObject.SetActive(false);
            return;
        }
        foreach (var d in InputSystem.devices.Where(d => d is XRSimulatedHMD || d is XRSimulatedController).ToArray())
            InputSystem.RemoveDevice(d);
    }

    /// <summary>Vrai si un casque réel a été initialisé au lancement (OpenXR).</summary>
    public static bool VraiCasque()
    {
        var reglages = XRGeneralSettings.Instance;
        return reglages != null && reglages.Manager != null && reglages.Manager.activeLoader != null;
    }
}
