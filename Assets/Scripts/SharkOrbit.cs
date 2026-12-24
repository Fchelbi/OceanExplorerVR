using UnityEngine;

/// <summary>
/// Moves this object along a horizontal path (an ellipse or a figure eight) around a center point,
/// with a gentle vertical wave, always facing its direction of travel.
/// Several objects can share one path, each with its own place in the group (schoolOffset).
/// </summary>
public class SharkOrbit : MonoBehaviour
{
    public enum PathShape { Ellipse, FigureEight }

    [Tooltip("Shape of the path.")]
    public PathShape shape = PathShape.Ellipse;

    [Tooltip("World-space center of the orbit.")]
    public Vector3 center = Vector3.zero;

    [Tooltip("Path radius along X (before Path Yaw).")]
    public float radiusX = 3000f;

    [Tooltip("Path radius along Z (before Path Yaw).")]
    public float radiusZ = 1400f;

    [Tooltip("Degrees of orbit per second. Negative swims the other way.")]
    public float angularSpeed = 6f;

    [Tooltip("Starting angle in degrees, to spread several sharks around the orbit.")]
    public float phase = 0f;

    [Tooltip("Height of the vertical wave.")]
    public float bobAmplitude = 80f;

    [Tooltip("Vertical waves per orbit.")]
    public float bobFrequency = 3f;

    [Tooltip("Rotation of the path around the vertical axis, in degrees.")]
    public float pathYaw = 0f;

    [Tooltip("Place in a group sharing this path: X = to the right, Y = up, Z = ahead, relative to the direction of travel.")]
    public Vector3 schoolOffset = Vector3.zero;

    [Tooltip("Extra rotation applied after facing the travel direction, to match the model's forward axis.")]
    public Vector3 modelRotationOffset = Vector3.zero;

    float angle;
    bool angleInit;

    float Direction => angularSpeed < 0f ? -1f : 1f;

    void OnEnable()
    {
        // Après une pause, le requin reprend là où il était (pas de retour au point de départ).
        if (!angleInit) { angle = phase; angleInit = true; }
        Apply();
    }

    void Update()
    {
        angle += angularSpeed * Time.deltaTime;
        Apply();
    }

    void Apply()
    {
        Vector3 pos = PointAt(angle);
        Vector3 ahead = PointAt(angle + Direction * 2f);
        transform.position = pos;

        Vector3 dir = ahead - pos;
        if (dir.sqrMagnitude > 1e-6f)
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(modelRotationOffset);
    }

    /// <summary>World position on the path at the given angle, including the school offset.</summary>
    public Vector3 PointAt(float degrees)
    {
        Vector3 basePoint = PathPoint(degrees);
        if (schoolOffset == Vector3.zero)
            return basePoint;

        Vector3 forward = PathPoint(degrees + Direction * 1f) - basePoint;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-6f)
            forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return basePoint + right * schoolOffset.x + Vector3.up * schoolOffset.y + forward * schoolOffset.z;
    }

    Vector3 PathPoint(float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float y = bobAmplitude * Mathf.Sin(rad * bobFrequency);
        Vector3 flat = shape == PathShape.FigureEight
            ? new Vector3(Mathf.Cos(rad) * radiusX, 0f, Mathf.Sin(2f * rad) * radiusZ)
            : new Vector3(Mathf.Cos(rad) * radiusX, 0f, Mathf.Sin(rad) * radiusZ);
        return center + Quaternion.Euler(0f, pathYaw, 0f) * flat + Vector3.up * y;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Vector3 prev = PointAt(0f);
        for (int i = 1; i <= 64; i++)
        {
            Vector3 p = PointAt(i * 360f / 64f);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
