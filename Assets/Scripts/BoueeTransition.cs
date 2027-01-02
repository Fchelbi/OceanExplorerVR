using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Bouée « Plonger » ou « Remonter » : la viser avec le rayon et presser la gâchette ou la poignée (grip).
/// A placer avec un XRSimpleInteractable et un collider.
/// </summary>
[RequireComponent(typeof(XRSimpleInteractable))]
public class BoueeTransition : MonoBehaviour
{
    public PlongeeSurface plongee;
    [Tooltip("Coché : remonter à la surface. Décoché : plonger.")]
    public bool remonter;

    XRSimpleInteractable interactable;

    void Awake() { interactable = GetComponent<XRSimpleInteractable>(); }

    void OnEnable()
    {
        interactable.selectEntered.AddListener(OnActive);
        interactable.activated.AddListener(OnActive);
    }

    void OnDisable()
    {
        interactable.selectEntered.RemoveListener(OnActive);
        interactable.activated.RemoveListener(OnActive);
    }

    void OnActive(BaseInteractionEventArgs args)
    {
        if (MenuPrincipal.Ouvert) return;   // décor en pause
        if (plongee == null) plongee = FindAnyObjectByType<PlongeeSurface>();
        if (plongee == null) return;
        if (remonter) plongee.Remonter(); else plongee.Plonger();
    }
}
