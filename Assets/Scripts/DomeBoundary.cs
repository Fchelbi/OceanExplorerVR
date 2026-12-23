using UnityEngine;

/// <summary>
/// Keeps the XR Origin inside the dome (an ellipsoid), so no locomotion can take the player outside it.
/// Put it on the XR Origin. It runs in LateUpdate with a late execution order, after every move of the frame
/// (continuous move and teleport through XRBodyTransformer, KeyboardCameraMove, ...), and pulls the origin back
/// onto the ellipsoid (shrunk by the margin) if it went past it. With a CharacterController on the same object,
/// the physics transforms are synced after a correction so the controller does not put the old position back.
/// </summary>
[DefaultExecutionOrder(10000)]
public class DomeBoundary : MonoBehaviour
{
    [Tooltip("Centre of the dome ellipsoid, in world space.")]
    public Vector3 center = new Vector3(-25.35f, 5750.73f, -116.47f);

    [Tooltip("Semi-axes of the dome ellipsoid along world X, Y and Z.")]
    public Vector3 semiAxes = new Vector3(10053.8f, 14402.99f, 9911.5f);

    [Tooltip("Margin kept inside the dome, as a fraction of each semi-axis (0.03 = 3 percent).")]
    [Range(0f, 0.5f)] public float margin = 0.03f;

    void LateUpdate()
    {
        Vector3 p = transform.position;
        Vector3 limit = semiAxes * (1f - margin);
        if (limit.x <= 0f || limit.y <= 0f || limit.z <= 0f) return;

        Vector3 d = p - center;
        float k = (d.x / limit.x) * (d.x / limit.x) + (d.y / limit.y) * (d.y / limit.y) + (d.z / limit.z) * (d.z / limit.z);
        if (k <= 1f) return;

        // Back onto the ellipsoid surface: sideways only (same height) when possible, so walking against the
        // wall does not lift or drop the player; along the line to the centre if the height itself is outside.
        float ky = (d.y / limit.y) * (d.y / limit.y);
        float kxz = k - ky;
        if (ky < 1f && kxz > 1e-8f)
        {
            float s = Mathf.Sqrt((1f - ky) / kxz);
            d.x *= s;
            d.z *= s;
        }
        else
            d /= Mathf.Sqrt(k);
        transform.position = center + d;
        Physics.SyncTransforms();
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f);
        Gizmos.matrix = Matrix4x4.TRS(center, Quaternion.identity, semiAxes * (1f - margin));
        Gizmos.DrawWireSphere(Vector3.zero, 1f);
    }
}
