using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cheap side-to-side swimming for many copies of the same static fish. In Play mode it bends the
/// meshes of this object and its children into a few poses of one swimming cycle (a wave from head
/// to tail, as BodyUndulation does), computed once and shared by every fish with the same model and
/// settings. Each fish then only switches to the pose for its own time, so a hundred fish cost little.
/// Model files are never modified; the original meshes are put back on disable.
/// </summary>
public class BakedUndulation : MonoBehaviour
{
    [Tooltip("Body axis in this object's local space, pointing from tail to head.")]
    public Vector3 headAxis = Vector3.forward;

    [Tooltip("Side axis in this object's local space (the direction the body bends).")]
    public Vector3 sideAxis = Vector3.right;

    [Tooltip("Side movement at the tail, as a fraction of body length.")]
    [Range(0f, 0.2f)] public float amplitude = 0.06f;

    [Tooltip("Number of waves along the body.")]
    public float wavesAlongBody = 1f;

    [Tooltip("How much the head moves compared with the tail (0 = head still).")]
    [Range(0f, 1f)] public float headWeight = 0.1f;

    [Tooltip("Number of poses per swimming cycle. More is smoother but uses more memory.")]
    [Range(4, 24)] public int poses = 12;

    [Tooltip("Tail beats per second.")]
    public float frequency = 2f;

    [Tooltip("Offset in seconds, so the fish do not beat in sync.")]
    public float timeOffset = 0f;

    class Baked { public Mesh[][] frames; }   // [part][pose]

    static readonly Dictionary<string, Baked> Cache = new Dictionary<string, Baked>();

    MeshFilter[] filters;
    Mesh[] originals;
    Baked baked;
    int current = -1;

    void OnEnable()
    {
        if (!Application.isPlaying)
            return;

        var list = new List<MeshFilter>();
        foreach (var mf in GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null && mf.sharedMesh.isReadable)
                list.Add(mf);
        if (list.Count == 0)
            return;

        filters = list.ToArray();
        originals = new Mesh[filters.Length];
        var partToRoot = new Matrix4x4[filters.Length];
        var key = new System.Text.StringBuilder();
        key.Append(headAxis).Append(sideAxis).Append(amplitude).Append('|').Append(wavesAlongBody)
           .Append('|').Append(headWeight).Append('|').Append(poses).Append('|');
        for (int i = 0; i < filters.Length; i++)
        {
            originals[i] = filters[i].sharedMesh;
            partToRoot[i] = transform.worldToLocalMatrix * filters[i].transform.localToWorldMatrix;
            key.Append(originals[i].GetHashCode()).Append(':');
            for (int c = 0; c < 16; c++)
                key.Append(Mathf.Round(partToRoot[i][c] * 1000f)).Append(',');
        }

        if (!Cache.TryGetValue(key.ToString(), out baked))
        {
            baked = Bake(originals, partToRoot);
            Cache[key.ToString()] = baked;
        }
        current = -1;
    }

    void OnDisable()
    {
        if (filters == null) return;
        for (int i = 0; i < filters.Length; i++)
            if (filters[i] != null) filters[i].sharedMesh = originals[i];
        filters = null;
        baked = null;
    }

    void Update()
    {
        if (baked == null) return;
        float cycle = Mathf.Repeat((Time.time + timeOffset) * frequency, 1f);
        int pose = Mathf.Min((int)(cycle * poses), poses - 1);
        if (pose == current) return;
        current = pose;
        for (int i = 0; i < filters.Length; i++)
            filters[i].sharedMesh = baked.frames[i][pose];
    }

    Baked Bake(Mesh[] meshes, Matrix4x4[] partToRoot)
    {
        Vector3 head = headAxis.normalized;
        var rootSpace = new Vector3[meshes.Length][];
        float minA = float.MaxValue, maxA = float.MinValue;
        for (int p = 0; p < meshes.Length; p++)
        {
            var v = meshes[p].vertices;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = partToRoot[p].MultiplyPoint3x4(v[i]);
                float a = Vector3.Dot(v[i], head);
                minA = Mathf.Min(minA, a);
                maxA = Mathf.Max(maxA, a);
            }
            rootSpace[p] = v;
        }
        float length = Mathf.Max(maxA - minA, 1e-4f);
        Vector3 side = sideAxis.normalized * (amplitude * length);

        var result = new Baked { frames = new Mesh[meshes.Length][] };
        for (int p = 0; p < meshes.Length; p++)
        {
            var rootToPart = partToRoot[p].inverse;
            Vector3 sidePart = rootToPart.MultiplyVector(side);
            var src = rootSpace[p];
            var work = new Vector3[src.Length];
            result.frames[p] = new Mesh[poses];
            for (int f = 0; f < poses; f++)
            {
                float phase = (float)f / poses;
                for (int i = 0; i < src.Length; i++)
                {
                    float u = (maxA - Vector3.Dot(src[i], head)) / length;   // 0 at the head, 1 at the tail
                    float weight = Mathf.Lerp(headWeight, 1f, u * u);
                    float wave = Mathf.Sin(2f * Mathf.PI * (wavesAlongBody * u - phase));
                    work[i] = rootToPart.MultiplyPoint3x4(src[i]) + sidePart * (weight * wave);
                }
                var mesh = Instantiate(meshes[p]);
                mesh.name = meshes[p].name + " (swim pose " + f + ")";
                mesh.vertices = work;
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);   // the GPU copy is all that is needed: frees the CPU copy
                result.frames[p][f] = mesh;
            }
        }
        return result;
    }
}
