using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A crab walking sideways on the sand, back and forth, with small pauses; its legs move.
/// It stays on the ground (Terrain height). Local space: scales with the ReefKit group.
/// It is hidden until the beach is clean (ReefLife "Appear When Beach Clean" on the same object).
/// </summary>
public class CrabWalk : MonoBehaviour
{
    public float distance = 1.2f;
    public float speed = 0.35f;
    public float legAngle = 18f;

    Vector3 start;
    float phase;
    readonly List<Transform> legs = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();

    void Start()
    {
        start = transform.localPosition;
        phase = Random.Range(0f, 10f);
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Leg")) { legs.Add(t); rest.Add(t.localRotation); }
    }

    void Update()
    {
        float t = Time.time + phase;
        float walk = Mathf.Sin(t * speed / distance * 2f);           // -1..1: back and forth
        float moving = Mathf.Abs(Mathf.Cos(t * speed / distance * 2f));
        Vector3 side = transform.localRotation * Vector3.right;       // crabs walk sideways
        transform.localPosition = start + side * (walk * distance);

        Terrain ground = Terrain.activeTerrain;
        if (ground != null)
        {
            Vector3 p = transform.position;
            p.y = ground.SampleHeight(p) + ground.transform.position.y;
            transform.position = p;
        }

        for (int i = 0; i < legs.Count; i++)
        {
            Vector3 axis = legs[i].parent.InverseTransformDirection(transform.forward);
            legs[i].localRotation = Quaternion.AngleAxis(Mathf.Sin(t * 14f + i * 1.7f) * legAngle * moving, axis) * rest[i];
        }
    }
}
