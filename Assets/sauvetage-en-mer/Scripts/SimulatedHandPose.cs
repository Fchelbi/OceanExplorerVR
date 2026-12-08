using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

// À mettre sur "XR Origin (XR Rig)".
// Le simulateur XR place les manettes collées au visage. Ce script les descend et les écarte,
// comme de vraies mains. Avec un vrai casque, il ne fait rien.
public class SimulatedHandPose : MonoBehaviour
{
    [Tooltip("Décalage de la manette droite par rapport à la position du simulateur (x est inversé pour la gauche)")]
    public Vector3 handOffset = new Vector3(0.1f, -0.08f, 0.15f);

    Transform head;
    Transform leftPivot;
    Transform rightPivot;

    void Start()
    {
        XRInputModalityManager hands = GetComponent<XRInputModalityManager>();
        if (XRInteractionSimulator.instance == null || hands == null
            || hands.leftController == null || hands.rightController == null)
        {
            enabled = false;
            return;
        }

        head = GetComponentInChildren<Camera>().transform;
        leftPivot = CreatePivot(hands.leftController.transform, "Left Hand Pivot");
        rightPivot = CreatePivot(hands.rightController.transform, "Right Hand Pivot");
        UpdatePivots();
    }

    static Transform CreatePivot(Transform controller, string pivotName)
    {
        Transform pivot = new GameObject(pivotName).transform;
        pivot.SetParent(controller.parent, false);
        controller.SetParent(pivot, false);
        return pivot;
    }

    void Update()
    {
        UpdatePivots();
    }

    // Le décalage tourne avec la tête, pour que les mains restent toujours devant le joueur
    void UpdatePivots()
    {
        Quaternion yaw = Quaternion.Euler(0f, head.localEulerAngles.y, 0f);
        Vector3 offset = handOffset;
        RescueTool vehicle = GameManager.Instance != null ? GameManager.Instance.ActiveTool : null;
        if (vehicle != null) offset.y += vehicle.handHeight;   // réglage propre au véhicule

        rightPivot.localPosition = yaw * offset;
        leftPivot.localPosition = yaw * new Vector3(-offset.x, offset.y, offset.z);
    }
}
