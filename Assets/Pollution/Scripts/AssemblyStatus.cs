using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class AssemblyStatus : MonoBehaviour
{
    [SerializeField] private XRSocketInteractor[] sockets;
    [SerializeField] private GameObject successIndicator;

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
    }
}