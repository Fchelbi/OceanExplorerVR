using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Light swimming undulation for static (non-skinned) fish meshes.
/// In Play mode only, it bends the meshes of this object and its children sideways with a
/// wave that travels from head to tail and grows toward the tail. Each MeshFilter gets a
/// runtime copy of its mesh; the original meshes are put back on disable. Model files are never modified.
/// </summary>
public class BodyUndulation : MonoBehaviour
{
    [Tooltip("Body axis in this object's local space, pointing from tail to head.")]
    public Vector3 headAxis = Vector3.up;

    [Tooltip("Side axis in this object's local space (the direction the body bends).")]
    public Vector3 sideAxis = Vector3.right;

    [Tooltip("Side movement at the tail, as a fraction of body length.")]
    [Range(0f, 0.2f)] public float amplitude = 0.05f;

    [Tooltip("Number of waves along the body.")]
    public float wavesAlongBody = 1f;

    [Tooltip("Tail beats per second.")]
    public float frequency = 2f;

    [Tooltip("How much the head moves compared with the tail (0 = head still).")]
    [Range(0f, 1f)] public float headWeight = 0.15f;

    [Tooltip("Offset in seconds, so several fish do not beat in sync.")]
    public float timeOffset = 0f;

    class Part
    {
        public MeshFilter filter;
        public Mesh original;
        public Mesh runtime;
        public Vector3[] rootSpace;   // original vertices in this object's local space
        public float[] u;             // 0 at head, 1 at tail
        public Vector3[] work;
        public Matrix4x4 rootToPart;
    }

    readonly List<Part> parts = new List<Part>();
    float bodyLength;

    void OnEnable()
    {
        // Préparé une seule fois : une pause (AnimauxSelonZone) ne recopie pas les maillages à la reprise.
        if (!Application.isPlaying || parts.Count > 0)
            return;

        Vector3 head = headAxis.normalized;
        float minA = float.MaxValue, maxA = float.MinValue;

        foreach (var mf in GetComponentsInChildren<MeshFilter>())
        {
            var mesh = mf.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                continue;

            Matrix4x4 partToRoot = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var verts = mesh.vertices;
            var part = new Part
            {
                filter = mf,
                original = mesh,
                runtime = Instantiate(mesh),
                rootSpace = new Vector3[verts.Length],
                u = new float[verts.Length],
                work = new Vector3[verts.Length],
                rootToPart = partToRoot.inverse
            };
            part.runtime.name = mesh.name + " (undulating)";
            part.runtime.MarkDynamic();

            for (int i = 0; i < verts.Length; i++)
            {
                part.rootSpace[i] = partToRoot.MultiplyPoint3x4(verts[i]);
                float a = Vector3.Dot(part.rootSpace[i], head);
                minA = Mathf.Min(minA, a);
                maxA = Mathf.Max(maxA, a);
            }
            parts.Add(part);
        }

        bodyLength = Mathf.Max(maxA - minA, 1e-4f);
        foreach (var p in parts)
        {
            for (int i = 0; i < p.rootSpace.Length; i++)
                p.u[i] = (maxA - Vector3.Dot(p.rootSpace[i], head)) / bodyLength;
            p.filter.sharedMesh = p.runtime;
        }
    }

    // En pause, le poisson garde sa dernière pose ; les maillages d'origine sont remis à la destruction.
    void OnDestroy()
    {
        foreach (var p in parts)
        {
            if (p.filter != null)
                p.filter.sharedMesh = p.original;
            if (p.runtime != null)
                Destroy(p.runtime);
        }
        parts.Clear();
    }

    void Update()
    {
        if (parts.Count == 0)
            return;

        Vector3 side = sideAxis.normalized * (amplitude * bodyLength);
        float phase = (Time.time + timeOffset) * frequency;

        foreach (var p in parts)
        {
            Vector3 sidePart = p.rootToPart.MultiplyVector(side);
            for (int i = 0; i < p.work.Length; i++)
            {
                float u = p.u[i];
                float weight = Mathf.Lerp(headWeight, 1f, u * u);
                float wave = Mathf.Sin(2f * Mathf.PI * (wavesAlongBody * u - phase));
                p.work[i] = p.rootToPart.MultiplyPoint3x4(p.rootSpace[i]) + sidePart * (weight * wave);
            }
            p.runtime.vertices = p.work;
            p.runtime.RecalculateBounds();
        }
    }
}
