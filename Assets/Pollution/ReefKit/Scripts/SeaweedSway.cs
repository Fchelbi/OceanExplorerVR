using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Seaweed that sways in the current. Each blade has 4 segments (Seg0..Seg3, made in Blender, each one a child
/// of the previous one): every segment turns a little, a bit later than the one below, so the blade bends like a wave.
/// The movement grows with the cleanliness of the scene: almost still when polluted, gently swaying when clean.
/// </summary>
public class SeaweedSway : MonoBehaviour
{
    [Tooltip("Max angle of each segment (degrees).")]
    public float angle = 7f;
    public float speed = 1.2f;
    [Tooltip("Movement when polluted (0 = still, 1 = full).")]
    [Range(0f, 1f)] public float pollutedMotion = 0.1f;

    readonly List<Transform> segments = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();
    readonly List<float> phase = new List<float>();

    void Start()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Seg"))
            {
                segments.Add(t);
                rest.Add(t.localRotation);
                int level = t.name.Length > 3 ? t.name[3] - '0' : 0;
                Transform blade = t;                                              // the blade this segment belongs to
                while (blade.parent != null && blade.name.StartsWith("Seg")) blade = blade.parent;
                float bladeOffset = (blade.position.x * 3.1f + blade.position.z * 1.7f) % (Mathf.PI * 2f);
                phase.Add(level * 0.7f + bladeOffset);   // wave goes up the blade, each blade at its own moment
            }
    }

    void Update()
    {
        float life = Mathf.Lerp(pollutedMotion, 1f, ReefLife.Health);
        float time = Time.time * speed;
        for (int i = 0; i < segments.Count; i++)
        {
            float a = Mathf.Sin(time + phase[i]) * angle * life;
            float b = Mathf.Sin(time * 0.7f + phase[i] * 1.3f) * angle * 0.5f * life;
            segments[i].localRotation = rest[i] * Quaternion.Euler(a, 0f, b);
        }
    }
}
