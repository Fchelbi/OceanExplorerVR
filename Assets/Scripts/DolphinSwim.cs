using UnityEngine;

/// <summary>
/// Realistic swimming body for a static (unrigged) dolphin mesh, deformed smoothly every frame.
/// Dolphins swim with an up-and-down (dorsoventral) stroke: the front of the body stays almost still, the
/// bend grows along the back third (tail stock and flukes), and the wave is longer than the body. Each cross
/// section is tilted along the spine curve (not just shifted), so the flukes pitch like real ones, and the
/// normals follow, so the lighting moves with the body.
/// The owner (DolphinPod) drives it each frame: Speed01 sets the beat rate and strength, Turn bends the body
/// sideways into turns, Airborne makes it stop beating and glide with a slight arch, as dolphins do in a leap.
/// The object's local +Z must point to the head and local +Y up (DolphinPod's pivot does this).
/// Model files are never modified: each dolphin gets its own copy of the mesh, removed on disable.
/// </summary>
public class DolphinSwim : MonoBehaviour
{
    [Tooltip("Vertical tail movement at the flukes, as a fraction of body length (peak, one side).")]
    [Range(0f, 0.25f)] public float tailAmplitude = 0.1f;

    [Tooltip("Number of waves along the body (dolphins: about 0.6 to 0.8, the wave is longer than the body).")]
    public float wavesAlongBody = 0.7f;

    [Tooltip("Where along the body (0 head, 1 tail) the bend starts.")]
    [Range(0f, 0.9f)] public float bendStart = 0.35f;

    [Tooltip("Small up-and-down nod of the head, against the tail, as a fraction of body length.")]
    [Range(0f, 0.05f)] public float headNod = 0.012f;

    [Tooltip("Tail beats per second when slow and when at full speed.")]
    public Vector2 beatRate = new Vector2(0.9f, 2.2f);

    [Tooltip("Sideways bend into turns, as a fraction of body length at the tail.")]
    [Range(0f, 0.3f)] public float turnBend = 0.12f;

    [Tooltip("Upward arch of the body while gliding in the air, as a fraction of body length.")]
    [Range(0f, 0.1f)] public float airArch = 0.035f;

    // Set by the owner every frame.
    [System.NonSerialized] public float Speed01 = 0.6f;
    [System.NonSerialized] public float Turn;        // -1 (left) .. 1 (right)
    [System.NonSerialized] public bool Airborne;
    [System.NonSerialized] public float Boost;       // 0..1, extra-strong strokes (before a leap)

    MeshFilter filter;
    Mesh original, work;
    Vector3[] srcV, srcN, outV, outN;
    float[] u, env, envD;
    Matrix4x4 toPivot, fromPivot;
    float length, centreY;
    float phase, amp, rate, turn, arch;

    [Header("Optimisation")]
    [Tooltip("Plus petit que ce nombre de pixels à l'écran : le corps n'ondule plus (le dauphin nage et saute toujours).")]
    public float minPixels = 8f;
    [Tooltip("Plus petit que ce nombre de pixels : ondulation recalculée une image sur quatre.")]
    public float smallPixels = 40f;
    [Tooltip("Plus petit que ce nombre de pixels : ondulation recalculée une image sur deux.")]
    public float mediumPixels = 120f;
    const int Samples = 256;
    readonly float[] lutY = new float[Samples + 1], lutCos = new float[Samples + 1], lutSin = new float[Samples + 1],
        lutX = new float[Samples + 1], lutCosX = new float[Samples + 1], lutSinX = new float[Samples + 1];
    int[] lutIndex; float[] lutFrac;
    Renderer rend; float worldLength; int frameOffset;

    void OnEnable()
    {
        filter = GetComponentInChildren<MeshFilter>();
        if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
        {
            enabled = false;
            return;
        }
        original = filter.sharedMesh;
        work = Instantiate(original);
        work.name = original.name + " (dolphin swim)";
        work.MarkDynamic();

        toPivot = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
        fromPivot = toPivot.inverse;

        var v = original.vertices;
        var n = original.normals;
        bool hasNormals = n != null && n.Length == v.Length;
        srcV = new Vector3[v.Length];
        srcN = new Vector3[v.Length];
        float minZ = float.MaxValue, maxZ = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < v.Length; i++)
        {
            srcV[i] = toPivot.MultiplyPoint3x4(v[i]);
            srcN[i] = hasNormals ? toPivot.MultiplyVector(n[i]).normalized : Vector3.up;
            minZ = Mathf.Min(minZ, srcV[i].z); maxZ = Mathf.Max(maxZ, srcV[i].z);
            minY = Mathf.Min(minY, srcV[i].y); maxY = Mathf.Max(maxY, srcV[i].y);
        }
        length = Mathf.Max(maxZ - minZ, 1e-4f);
        centreY = (minY + maxY) * 0.5f;

        // Static per-vertex terms: position along the body and the bend envelope with its slope.
        u = new float[v.Length]; env = new float[v.Length]; envD = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            float ui = (maxZ - srcV[i].z) / length;   // 0 at the snout, 1 at the fluke tips
            u[i] = ui;
            const float h = 1e-3f;
            env[i] = Envelope(ui);
            envD[i] = (Envelope(ui + h) - Envelope(ui - h)) / (2f * h);
        }

        outV = new Vector3[v.Length];
        outN = new Vector3[v.Length];

        // Optimisation : place de chaque sommet dans la table de la colonne vertébrale (calculée une fois).
        lutIndex = new int[v.Length]; lutFrac = new float[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            float t = Mathf.Clamp01(u[i]) * Samples;
            int j0 = Mathf.Min((int)t, Samples - 1);
            lutIndex[i] = j0; lutFrac[i] = t - j0;
        }
        rend = filter.GetComponent<Renderer>();
        worldLength = length * transform.lossyScale.z;
        frameOffset = Random.Range(0, 4);
        filter.sharedMesh = work;

        // Bounds big enough for every pose, so the dolphin is never culled while it bends.
        var b = original.bounds;
        float meshToPivot = Mathf.Max(((Vector3)toPivot.GetColumn(0)).magnitude, 1e-6f);
        b.Expand(length * 0.6f / meshToPivot);
        work.bounds = b;

        phase = Random.value;
        amp = tailAmplitude;
        rate = beatRate.x;
    }

    void OnDisable()
    {
        if (filter != null && original != null) filter.sharedMesh = original;
        if (work != null) Destroy(work);
        work = null;
    }

    /// <summary>Head: a small, nearly still part; then the bend grows smoothly toward the flukes.</summary>
    float Envelope(float x)
    {
        x = Mathf.Clamp01(x);
        float t = Mathf.Clamp01((x - bendStart) / (1f - bendStart));
        float tail = t * t * (3f - 2f * t);            // smoothstep
        tail = Mathf.Lerp(tail, t * t, 0.5f);          // most of the motion in the tail stock and flukes
        return tail;
    }

    void LateUpdate()
    {
        if (work == null) return;
        float dt = Time.deltaTime;

        // Smoothly follow what the owner asks: faster, stronger strokes when fast or boosting; a glide in the air.
        float s = Mathf.Clamp01(Speed01);
        float wantRate = Airborne ? 0f : Mathf.Lerp(beatRate.x, beatRate.y, s) * (1f + 0.6f * Boost);
        float wantAmp = Airborne ? tailAmplitude * 0.15f : tailAmplitude * Mathf.Lerp(0.65f, 1f, s) * (1f + 0.3f * Boost);
        float k = 1f - Mathf.Exp(-4f * dt);
        rate = Mathf.Lerp(rate, wantRate, k);
        amp = Mathf.Lerp(amp, wantAmp, k);
        turn = Mathf.Lerp(turn, Mathf.Clamp(Turn, -1f, 1f), k);
        arch = Mathf.Lerp(arch, Airborne ? airArch : 0f, 1f - Mathf.Exp(-3f * dt));
        phase = Mathf.Repeat(phase + rate * dt, 1f);

        // Optimisation : le corps n'est pas recalculé quand le dauphin est hors de vue, et moins souvent
        // quand il est loin (le battement continue d'avancer, la nage reste la même).
        if (rend != null && !rend.isVisible) return;
        var cam = Camera.main;
        if (cam != null)
        {
            // Taille du dauphin à l'écran, en pixels : un dauphin minuscule n'a pas besoin d'onduler à chaque image.
            float dist = Mathf.Max(Vector3.Distance(cam.transform.position, transform.position), 1e-3f);
            float px = worldLength / dist * Screen.height / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            if (px < minPixels) return;
            int every = px < smallPixels ? 4 : px < mediumPixels ? 2 : 1;
            if (every > 1 && (Time.frameCount + frameOffset) % every != 0) return;
        }

        float twoPiK = 2f * Mathf.PI * wavesAlongBody;
        float ph = 2f * Mathf.PI * phase;
        float A = amp * length, nod = headNod * length * (amp / Mathf.Max(tailAmplitude, 1e-4f));
        float side = turn * turnBend * length, archL = arch * length;
        float sinMinusPh = Mathf.Sin(-ph);

        // Tout ne dépend que de la position le long du corps (u) : on calcule la colonne vertébrale
        // sur Samples+1 points, puis chaque sommet lit sa valeur (interpolation linéaire), sans sinus ni racine.
        for (int j = 0; j <= Samples; j++)
        {
            float ui = j / (float)Samples;
            float e = Envelope(ui);
            const float h = 1e-3f;
            float eD = (Envelope(ui + h) - Envelope(ui - h)) / (2f * h);
            float wave = Mathf.Sin(twoPiK * ui - ph), waveD = Mathf.Cos(twoPiK * ui - ph) * twoPiK;
            float headW = 1f - Mathf.Clamp01(ui / Mathf.Max(bendStart, 1e-3f));
            float y = A * e * wave - nod * headW * sinMinusPh + archL * (1f - (2f * ui - 1f) * (2f * ui - 1f));
            float dy = A * (eD * wave + e * waveD) - archL * 4f * (2f * ui - 1f);
            float slope = -dy / length;
            float slopeX = -side * 2f * ui / length;
            float cos = 1f / Mathf.Sqrt(1f + slope * slope);
            float cosX = 1f / Mathf.Sqrt(1f + slopeX * slopeX);
            lutY[j] = y; lutCos[j] = cos; lutSin[j] = slope * cos;
            lutX[j] = side * ui * ui; lutCosX[j] = cosX; lutSinX[j] = slopeX * cosX;
        }

        Matrix4x4 m = fromPivot;
        for (int i = 0; i < srcV.Length; i++)
        {
            int j0 = lutIndex[i]; float f = lutFrac[i], g = 1f - f;
            float y = lutY[j0] * g + lutY[j0 + 1] * f;
            float cos = lutCos[j0] * g + lutCos[j0 + 1] * f, sin = lutSin[j0] * g + lutSin[j0 + 1] * f;
            float x = lutX[j0] * g + lutX[j0 + 1] * f;
            float cosX = lutCosX[j0] * g + lutCosX[j0 + 1] * f, sinX = lutSinX[j0] * g + lutSinX[j0 + 1] * f;

            Vector3 p = srcV[i];
            float off = p.y - centreY;
            // Tilt the cross section along the spine curve (pitch), then bend sideways (yaw).
            float pz = p.z - off * sin - p.x * sinX;
            float py = centreY + y + off * cos;
            float px = p.x * cosX + x;
            outV[i] = new Vector3(m.m00 * px + m.m01 * py + m.m02 * pz + m.m03,
                                  m.m10 * px + m.m11 * py + m.m12 * pz + m.m13,
                                  m.m20 * px + m.m21 * py + m.m22 * pz + m.m23);

            Vector3 n = srcN[i];
            float nz = n.z * cos - n.y * sin, ny = n.z * sin + n.y * cos;
            float nx = n.x * cosX + nz * sinX;
            nz = nz * cosX - n.x * sinX;
            outN[i] = new Vector3(m.m00 * nx + m.m01 * ny + m.m02 * nz,
                                  m.m10 * nx + m.m11 * ny + m.m12 * nz,
                                  m.m20 * nx + m.m21 * ny + m.m22 * nz);
        }
        work.SetVertices(outV);
        work.SetNormals(outN);
    }
}
