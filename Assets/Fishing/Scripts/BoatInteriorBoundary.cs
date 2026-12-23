using UnityEngine;

/// <summary>
/// Keeps the tracked player viewpoint inside the walkable area of Bateau_Joueur.
/// The bounds are expressed in Bateau_Joueur local coordinates.
/// </summary>
public sealed class BoatInteriorBoundary : MonoBehaviour
{
    [SerializeField] private Transform xrOrigin;
    [SerializeField] private Camera trackedCamera;

    [Header("Interior bounds in boat-local coordinates")]
    [SerializeField] private float minX = 4.6f;
    [SerializeField] private float maxX = 5.74f;
    [SerializeField] private float minZ = 1.1f;
    [SerializeField] private float maxZ = 3.4f;

    private float originLocalY;

    private void Awake()
    {
        if (xrOrigin == null)
        {
            var child = transform.Find("XR Origin (XR Rig)");
            if (child != null)
                xrOrigin = child;
        }

        if (trackedCamera == null && xrOrigin != null)
            trackedCamera = xrOrigin.GetComponentInChildren<Camera>(true);

        if (xrOrigin == null || trackedCamera == null)
        {
            Debug.LogError("BoatInteriorBoundary could not find the XR Origin and its camera.", this);
            enabled = false;
            return;
        }

        originLocalY = transform.InverseTransformPoint(xrOrigin.position).y;
    }

    private void OnEnable()
    {
        Application.onBeforeRender += ConstrainPlayer;
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= ConstrainPlayer;
    }

    private void LateUpdate()
    {
        ConstrainPlayer();
    }

    private void ConstrainPlayer()
    {
        if (xrOrigin == null || trackedCamera == null)
            return;

        var headInBoat = transform.InverseTransformPoint(trackedCamera.transform.position);
        var clampedX = Mathf.Clamp(headInBoat.x, minX, maxX);
        var clampedZ = Mathf.Clamp(headInBoat.z, minZ, maxZ);

        if (!Mathf.Approximately(clampedX, headInBoat.x) || !Mathf.Approximately(clampedZ, headInBoat.z))
        {
            var localCorrection = new Vector3(clampedX - headInBoat.x, 0f, clampedZ - headInBoat.z);
            xrOrigin.position += transform.TransformVector(localCorrection);
        }

        var originInBoat = transform.InverseTransformPoint(xrOrigin.position);
        if (!Mathf.Approximately(originInBoat.y, originLocalY))
        {
            originInBoat.y = originLocalY;
            xrOrigin.position = transform.TransformPoint(originInBoat);
        }
    }
}
