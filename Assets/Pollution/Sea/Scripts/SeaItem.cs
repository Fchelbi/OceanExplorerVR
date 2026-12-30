using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// A piece of trash in the sea. Physics stays cheap (the Rigidbody is kinematic while it floats):
///   Floats = on:  at the water surface it bobs gently (sine wave), it does not sink and does not drift.
///   Floats = off: under water it sinks SLOWLY (high drag) to the sea floor and stays there.
/// Out of the water (carried to the beach, dropped above a bin) it falls normally, so it can go into a bin.
/// Nothing happens while it is held (XR grab or G key).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class SeaItem : MonoBehaviour
{
    public bool floats = true;
    public float waterY = -1f;
    [Tooltip("How deep the center floats under the surface (metres).")]
    public float sink = 0.03f;
    public float bobHeight = 0.035f;
    public float bobSpeed = 1.3f;

    Rigidbody rb;
    XRGrabInteractable grab;
    Terrain terrain;
    float phase, dragAir, angularAir;
    bool floating;
    Quaternion baseRot;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
        terrain = Terrain.activeTerrain;
        phase = Random.value * 6.28f;
        dragAir = rb.linearDamping;
        angularAir = rb.angularDamping;
    }

    void Start()
    {
        if (floats && transform.position.y <= waterY + 0.2f && DeepEnough()) StartFloating();
    }

    void FixedUpdate()
    {
        bool held = (grab != null && grab.isSelected) || DesktopControls.IsCarried(gameObject);
        if (held) { floating = false; return; }

        Vector3 p = rb.position;
        bool inWater = p.y <= waterY + 0.02f && DeepEnough();
        if (!inWater)
        {
            floating = false;
            if (rb.isKinematic) rb.isKinematic = false;                // released above the beach / a bin: fall
            rb.linearDamping = dragAir;
            rb.angularDamping = angularAir;
            return;
        }

        if (floats)
        {
            if (!floating) StartFloating();
            float t = Time.time * bobSpeed + phase;
            rb.MovePosition(new Vector3(p.x, waterY - sink + Mathf.Sin(t) * bobHeight, p.z));
            rb.MoveRotation(baseRot * Quaternion.Euler(Mathf.Sin(t * 0.8f) * 7f, 0f, Mathf.Cos(t * 0.6f) * 7f));
        }
        else
        {
            if (rb.isKinematic) rb.isKinematic = false;                // sinks slowly to the floor
            rb.linearDamping = 4f;
            rb.angularDamping = 4f;
        }
    }

    void StartFloating()
    {
        floating = true;
        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        rb.isKinematic = true;
        bool flat = GetComponent<LieFlat>() != null;                         // bag, crushed can, net: already flat
        baseRot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Quaternion.Euler(flat ? 0f : 90f, 0f, 0f);   // lying on the water
    }

    /// <summary>Water deeper than 15 cm here (else it is wet sand: the trash lies on it).</summary>
    bool DeepEnough()
    {
        if (terrain == null) return true;
        float floor = terrain.SampleHeight(transform.position) + terrain.transform.position.y;
        return floor < waterY - 0.15f;
    }
}
