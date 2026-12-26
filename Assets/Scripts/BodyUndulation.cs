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
        // Pré-calculé une fois (optimisation) : sommets d'origine et onde décomposée,
        // sin(k·u − φ) = sin(k·u)·cos φ − cos(k·u)·sin φ : plus aucun sinus par sommet et par image.
        public Vector3[] basePart;
        public float[] wSin, wCos;
        public Bounds bornes;
    }

    [Tooltip("Au-delà de cette distance (m) de la caméra, l'ondulation est mise à jour une image sur 2 ; au-delà du double, une sur 4.")]
    public float distanceDetail = 1500f;
    int decalage;
    static Transform cameraCache;
    static int compteur;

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
            int n = p.rootSpace.Length;
            p.basePart = p.original.vertices;
            p.wSin = new float[n]; p.wCos = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = p.u[i];
                float w = Mathf.Lerp(headWeight, 1f, u * u);
                float a = 2f * Mathf.PI * wavesAlongBody * u;
                p.wSin[i] = w * Mathf.Sin(a); p.wCos[i] = w * Mathf.Cos(a);
            }
            p.bornes = p.original.bounds;
        }
        decalage = (compteur++) % 4;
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

        // Les poissons lointains ondulent moins souvent : à cette distance la différence ne se voit pas.
        if (cameraCache == null && Camera.main != null) cameraCache = Camera.main.transform;
        if (cameraCache != null)
        {
            float d2 = (transform.position - cameraCache.position).sqrMagnitude, dd = distanceDetail * distanceDetail;
            int pas = d2 < dd ? 1 : (d2 < 4f * dd ? 2 : 4);
            if (pas > 1 && (Time.frameCount + decalage) % pas != 0) return;
        }

        Vector3 side = sideAxis.normalized * (amplitude * bodyLength);
        float phase = 2f * Mathf.PI * (Time.time + timeOffset) * frequency;
        float cp = Mathf.Cos(phase), sp = Mathf.Sin(phase);

        foreach (var p in parts)
        {
            Vector3 sidePart = p.rootToPart.MultiplyVector(side);
            var b = p.basePart; var ws = p.wSin; var wc = p.wCos; var work = p.work;
            for (int i = 0; i < work.Length; i++)
            {
                float k = ws[i] * cp - wc[i] * sp;
                work[i] = new Vector3(b[i].x + sidePart.x * k, b[i].y + sidePart.y * k, b[i].z + sidePart.z * k);
            }
            p.runtime.SetVertices(work);
            // bornes fixes élargies de l'amplitude (au lieu d'un recalcul complet à chaque image)
            var bo = p.bornes; bo.Expand(new Vector3(Mathf.Abs(sidePart.x), Mathf.Abs(sidePart.y), Mathf.Abs(sidePart.z)) * 2f);
            p.runtime.bounds = bo;
        }
    }
}
