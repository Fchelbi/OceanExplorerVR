using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(XRSimpleInteractable))]
public class DiveButton : MonoBehaviour
{
    [SerializeField] private string sceneName = "itaf";
    private XRSimpleInteractable button;

    private void Awake() => button = GetComponent<XRSimpleInteractable>();
    private void OnEnable() => button.selectEntered.AddListener(OnPressed);
    private void OnDisable() => button.selectEntered.RemoveListener(OnPressed);

    private void OnPressed(SelectEnterEventArgs args)
    {
        Debug.Log("Plongée !");
        SceneManager.LoadScene(sceneName);
    }
}