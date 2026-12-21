using UnityEngine;

/// <summary>
/// Moves this object along a horizontal ellipse around a center point,
/// with a gentle vertical wave, always facing its direction of travel.
/// </summary>
public class SharkOrbit : MonoBehaviour
{
    [Tooltip("World-space center of the orbit.")]
    public Vector3 center = Vector3.zero;

    [Tooltip("Ellipse radius along world X.")]
    public float radiusX = 3000f;

    [Tooltip("Ellipse radius along world Z.")]
    public float radiusZ = 1400f;

    [Tooltip("Degrees of orbit per second. Negative swims the other way.")]
    public float angularSpeed = 6f;

    [Tooltip("Starting angle in degrees, to spread several sharks around the orbit.")]
    public float phase = 0f;

    [Tooltip("Height of the vertical wave.")]
    public float bobAmplitude = 80f;

    [Tooltip("Vertical waves per orbit.")]
    public float bobFrequency = 3f;

    [Tooltip("Extra rotation applied after facing the travel direction, to match the model's forward axis.")]
    public Vector3 modelRotationOffset = Vector3.zero;

    float angle;

    void OnEnable()
    {
        angle = phase;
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
        Vector3 ahead = PointAt(angle + Mathf.Sign(angularSpeed == 0f ? 1f : angularSpeed) * 2f);
        transform.position = pos;

        Vector3 dir = ahead - pos;
        if (dir.sqrMagnitude > 1e-6f)
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler(modelRotationOffset);
    }

    Vector3 PointAt(float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float y = bobAmplitude * Mathf.Sin(rad * bobFrequency);
        return center + new Vector3(Mathf.Cos(rad) * radiusX, y, Mathf.Sin(rad) * radiusZ);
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
