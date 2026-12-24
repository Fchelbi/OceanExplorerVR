using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A sea turtle swimming slowly in a big circle around its start point, gently going up and down,
/// flapping its 4 flippers (FlipperFL/FR/BL/BR made in Blender). Local space: scales with the ReefKit group.
/// </summary>
public class TurtleSwim : MonoBehaviour
{
    public float radius = 4f;
    public float speed = 0.35f;         // metres per second
    public float bob = 0.15f;
    public float flapAngle = 30f;
    public float flapSpeed = 2.2f;

    Vector3 center;
    float angle;
    readonly List<Transform> flippers = new List<Transform>();
    readonly List<Quaternion> rest = new List<Quaternion>();

    void Start()
    {
        center = transform.localPosition;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Flipper")) { flippers.Add(t); rest.Add(t.localRotation); }
    }

    void Update()
    {
        angle += speed / radius * Time.deltaTime;
        transform.localPosition = center + new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(Time.time * 0.5f) * bob, Mathf.Sin(angle) * radius);
        Vector3 along = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        transform.localRotation = Quaternion.LookRotation(along, Vector3.up) * Quaternion.Euler(0f, 0f, -8f);   // leans into the turn

        for (int i = 0; i < flippers.Count; i++)
        {
            Transform f = flippers[i];
            bool front = f.name.Contains("F") && f.name.Length > 7 && f.name[7] == 'F';
            float side = f.name.EndsWith("L") ? 1f : -1f;
            float a = Mathf.Sin(Time.time * flapSpeed + (front ? 0f : 1.5f)) * flapAngle * (front ? 1f : 0.5f) * side;
            Vector3 axis = f.parent.InverseTransformDirection(transform.forward);   // flap up and down
            f.localRotation = Quaternion.AngleAxis(a, axis) * rest[i];
        }
    }
}
