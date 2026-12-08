using UnityEngine;

// À mettre sur "XR Origin (XR Rig)" : le rig VR suit le véhicule choisi.
// Le nom de la classe reste CameraFollow pour que le GameManager fonctionne sans changement.
public class CameraFollow : MonoBehaviour
{
    public Transform target;                                    // véhicule suivi (rempli par le GameManager)
    public string anchorName = "DriverPoint";                   // point cherché dans le véhicule (sol sous les pieds du pilote)
    public Vector3 fallbackOffset = new Vector3(0f, 0.3f, 0f);  // utilisé si le véhicule n'a pas de DriverPoint

    Transform lastTarget;
    Transform anchor;

    void LateUpdate()
    {
        if (target == null) return;   // avant le choix du véhicule, le rig reste sur la plage

        // on cherche le DriverPoint une seule fois par véhicule
        if (target != lastTarget)
        {
            lastTarget = target;
            anchor = target.Find(anchorName);
        }

        // le rig tourne avec le véhicule (axe Y seulement), le casque gère le reste
        Quaternion yaw = Quaternion.Euler(0f, target.eulerAngles.y, 0f);
        Vector3 pos = (anchor != null) ? anchor.position : target.position + yaw * fallbackOffset;

        // pas de lissage en VR : un retard de la caméra provoque le mal des transports
        transform.SetPositionAndRotation(pos, yaw);
    }
}