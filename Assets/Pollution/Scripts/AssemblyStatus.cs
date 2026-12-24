using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class AssemblyStatus : MonoBehaviour
{
    [SerializeField] private XRSocketInteractor[] sockets;
    [SerializeField] private GameObject successIndicator;

    /// <summary>Announced once when the 3 sockets become full (the green ball appears). Used by PollutionAudio.</summary>
    public static event System.Action Completed;
    private bool wasComplete;

    private void Update()
    {
        bool complete = sockets != null && sockets.Length == 3;
        if (complete)
        {
            foreach (var socket in sockets)
            {
                if (socket == null || !socket.hasSelection)
                {
                    complete = false;
                    break;
                }
            }
        }
        if (successIndicator != null && successIndicator.activeSelf != complete)
            successIndicator.SetActive(complete);

        if (complete && !wasComplete) Completed?.Invoke();
        wasComplete = complete;
    }
}