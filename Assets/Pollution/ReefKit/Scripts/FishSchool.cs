using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A small school of fish swimming in circles around this point, each at its own distance, height and speed.
/// The tails wiggle. Everything is in LOCAL space: if the ReefKit group is scaled, the school scales too.
/// The fish are the children of this object (made by Tools > Ocean Explorer > Build Reef Kit).
/// </summary>
public class FishSchool : MonoBehaviour
{
    public float radius = 1.6f;
    public float speed = 0.6f;          // metres per second
    public float heightRange = 0.25f;
    public float tailAngle = 25f;
    public float tailSpeed = 9f;

    class Fish { public Transform body, tail; public Quaternion tailRest; public float r, h, phase, speedFactor; }
    readonly List<Fish> fish = new List<Fish>();

    void Start()
    {
        foreach (Transform child in transform)
        {
            var f = new Fish
            {
                body = child,
                r = radius * Random.Range(0.6f, 1f),
                h = Random.Range(-heightRange, heightRange),
                phase = Random.Range(0f, Mathf.PI * 2f),
                speedFactor = Random.Range(0.85f, 1.15f)
            };
            foreach (Transform t in child.GetComponentsInChildren<Transform>(true))
                if (t.name == "Tail") { f.tail = t; f.tailRest = t.localRotation; }
            fish.Add(f);
        }
    }

    void Update()
    {
        float t = Time.time;
        foreach (Fish f in fish)
        {
            if (!f.body.gameObject.activeInHierarchy) continue;
            float a = f.phase + t * speed * f.speedFactor / f.r;
            f.body.localPosition = new Vector3(Mathf.Cos(a) * f.r, f.h + Mathf.Sin(t * 0.8f + f.phase) * 0.08f, Mathf.Sin(a) * f.r);
            Vector3 along = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));   // direction of the circle
            f.body.localRotation = Quaternion.LookRotation(along, Vector3.up);
            if (f.tail != null)
            {
                Vector3 axis = f.tail.parent.InverseTransformDirection(f.body.up);
                f.tail.localRotation = Quaternion.AngleAxis(Mathf.Sin(t * tailSpeed + f.phase) * tailAngle, axis) * f.tailRest;
            }
        }
    }
}
