using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRGrabInteractable))]
public class GrabLogger : MonoBehaviour
{
    private XRGrabInteractable grab;

    private void Awake() => grab = GetComponent<XRGrabInteractable>();

    private void OnEnable()
    {
        grab.selectEntered.AddListener(OnGrab);
        grab.selectExited.AddListener(OnRelease);
    }

    private void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnGrab);
        grab.selectExited.RemoveListener(OnRelease);
    }

    private void OnGrab(SelectEnterEventArgs args)
        => Debug.Log($"{name} sélectionné par {args.interactorObject.transform.name}");

    private void OnRelease(SelectExitEventArgs args)
        => Debug.Log($"{name} : fin de sélection");
}