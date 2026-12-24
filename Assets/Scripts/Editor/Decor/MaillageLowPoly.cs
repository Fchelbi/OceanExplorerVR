using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Petit constructeur de maillages low poly (facettes plates, comme l'île) utilisé pour fabriquer
/// les décors détaillés directement dans Unity (Blender n'étant pas disponible).
/// Chaque pièce choisit un "sous-maillage" (= un matériau) : un objet entier = un seul maillage,
/// donc peu d'appels de dessin.
/// </summary>
public class MaillageLowPoly
{
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Vector3> n = new List<Vector3>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<List<int>> sous = new List<List<int>>();
    public Matrix4x4 M = Matrix4x4.identity;   // transformation appliquée aux pièces ajoutées

    public MaillageLowPoly(int nbMateriaux) { for (int i = 0; i < nbMateriaux; i++) sous.Add(new List<int>()); }
    public int Triangles { get { int t = 0; foreach (var s in sous) t += s.Count / 3; return t; } }

    // ---------------------------------------------------------------- faces de base
    public void Tri(int m, Vector3 a, Vector3 b, Vector3 c)
    {
        a = M.MultiplyPoint3x4(a); b = M.MultiplyPoint3x4(b); c = M.MultiplyPoint3x4(c);
        Vector3 nn = Vector3.Cross(b - a, c - a);
        if (nn.sqrMagnitude < 1e-14f) return;
        nn.Normalize();
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(c); n.Add(nn); n.Add(nn); n.Add(nn);
        uv.Add(new Vector2(a.x + a.z, a.y)); uv.Add(new Vector2(b.x + b.z, b.y)); uv.Add(new Vector2(c.x + c.z, c.y));
        sous[m].Add(i); sous[m].Add(i + 1); sous[m].Add(i + 2);
    }
    /// <summary>Quadrilatère a-b-c-d (sens horaire vu de l'extérieur, convention Unity).</summary>
    public void Quad(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(m, a, b, c); Tri(m, a, c, d); }

    // ---------------------------------------------------------------- volumes
    /// <summary>Pavé centré en c, tourné de r, de dimensions s.</summary>
    public void Pave(int m, Vector3 c, Vector3 s, Quaternion r)
    {
        Vector3 h = s * 0.5f;
        Vector3 P(float x, float y, float z) => c + r * new Vector3(x * h.x, y * h.y, z * h.z);
        Vector3 p000 = P(-1, -1, -1), p100 = P(1, -1, -1), p010 = P(-1, 1, -1), p110 = P(1, 1, -1);
        Vector3 p001 = P(-1, -1, 1), p101 = P(1, -1, 1), p011 = P(-1, 1, 1), p111 = P(1, 1, 1);
        Quad(m, p000, p010, p110, p100); // -z
        Quad(m, p101, p111, p011, p001); // +z
        Quad(m, p001, p011, p010, p000); // -x
        Quad(m, p100, p110, p111, p101); // +x
        Quad(m, p010, p011, p111, p110); // +y
        Quad(m, p001, p000, p100, p101); // -y
    }
    public void Pave(int m, Vector3 c, Vector3 s) => Pave(m, c, s, Quaternion.identity);

    /// <summary>Pavé allant de a à b (poutre, montant, planche de section l x e).</summary>
    public void Poutre(int m, Vector3 a, Vector3 b, float l, float e, Vector3 haut)
    {
        Vector3 d = b - a; if (d.sqrMagnitude < 1e-10f) return;
        if (Mathf.Abs(Vector3.Dot(d.normalized, haut.normalized)) > 0.99f) haut = Vector3.forward;
        Pave(m, (a + b) * 0.5f, new Vector3(l, e, d.magnitude), Quaternion.LookRotation(d, haut));
    }

    /// <summary>
    /// Solide de révolution autour de l'axe Y : profil (rayon, hauteur) du bas vers le haut.
    /// angle0 (degrés) place la première arête ; facettes plates. Les rayons nuls ferment le volume.
    /// </summary>
    public void Revolution(int m, IList<Vector2> profil, int seg, float angle0 = 0f, Vector3 centre = default, float rayonX = 1f, float rayonZ = 1f)
    {
        for (int k = 0; k + 1 < profil.Count; k++)
        {
            var p0 = profil[k]; var p1 = profil[k + 1];
            for (int i = 0; i < seg; i++)
            {
                float a0 = (angle0 + 360f * i / seg) * Mathf.Deg2Rad, a1 = (angle0 + 360f * (i + 1) / seg) * Mathf.Deg2Rad;
                Vector3 d0 = new Vector3(Mathf.Sin(a0) * rayonX, 0, Mathf.Cos(a0) * rayonZ), d1 = new Vector3(Mathf.Sin(a1) * rayonX, 0, Mathf.Cos(a1) * rayonZ);
                Vector3 b0 = centre + d0 * p0.x + Vector3.up * p0.y, b1 = centre + d1 * p0.x + Vector3.up * p0.y;
                Vector3 h0 = centre + d0 * p1.x + Vector3.up * p1.y, h1 = centre + d1 * p1.x + Vector3.up * p1.y;
                if (p0.x < 1e-5f) Tri(m, b0, h1, h0);
                else if (p1.x < 1e-5f) Tri(m, b0, b1, h0);
                else Quad(m, b0, b1, h1, h0);
            }
        }
    }

    /// <summary>Cylindre (prisme) de a vers b, rayon r, seg côtés, fermé aux deux bouts.</summary>
    public void Cylindre(int m, Vector3 a, Vector3 b, float r, int seg, float r2 = -1f)
    {
        if (r2 < 0f) r2 = r;
        Vector3 d = b - a; float L = d.magnitude; if (L < 1e-6f) return;
        var old = M;
        M = old * Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, d / L), Vector3.one);
        Revolution(m, new[] { new Vector2(0, 0), new Vector2(r, 0), new Vector2(r2, L), new Vector2(0, L) }, seg);
        M = old;
    }

    /// <summary>Tube le long d'une suite de points (cordes, anneaux). fermer = boucle.</summary>
    public void Tube(int m, IList<Vector3> pts, float r, int seg, bool fermer = false)
    {
        int cnt = pts.Count; if (cnt < 2) return;
        var anneaux = new Vector3[cnt][];
        Vector3 prevN = Vector3.zero;
        for (int k = 0; k < cnt; k++)
        {
            Vector3 t;
            if (fermer) t = (pts[(k + 1) % cnt] - pts[(k - 1 + cnt) % cnt]).normalized;
            else t = (pts[Mathf.Min(k + 1, cnt - 1)] - pts[Mathf.Max(k - 1, 0)]).normalized;
            Vector3 nn = k == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right).normalized
                                : Vector3.Cross(Vector3.Cross(t, prevN), t).normalized;   // transport parallèle
            prevN = nn; Vector3 bb = Vector3.Cross(t, nn);
            anneaux[k] = new Vector3[seg];
            for (int i = 0; i < seg; i++) { float a = 2f * Mathf.PI * i / seg; anneaux[k][i] = pts[k] + (nn * Mathf.Cos(a) + bb * Mathf.Sin(a)) * r; }
        }
        int fin = fermer ? cnt : cnt - 1;
        for (int k = 0; k < fin; k++)
        {
            var A = anneaux[k]; var B = anneaux[(k + 1) % cnt];
            for (int i = 0; i < seg; i++) { int j = (i + 1) % seg; Quad(m, A[i], A[j], B[j], B[i]); }
        }
        if (!fermer)
        {
            for (int i = 1; i + 1 < seg; i++) { Tri(m, anneaux[0][0], anneaux[0][i + 1], anneaux[0][i]); Tri(m, anneaux[cnt - 1][0], anneaux[cnt - 1][i], anneaux[cnt - 1][i + 1]); }
        }
    }

    /// <summary>Anneau (tore) horizontal de rayon R et d'épaisseur r.</summary>
    public void Anneau(int m, Vector3 c, float R, float r, int segR, int seg, Quaternion rot = default)
    {
        if (rot == default) rot = Quaternion.identity;
        var pts = new List<Vector3>();
        for (int i = 0; i < segR; i++) { float a = 2f * Mathf.PI * i / segR; pts.Add(c + rot * new Vector3(Mathf.Sin(a) * R, 0, Mathf.Cos(a) * R)); }
        Tube(m, pts, r, seg, true);
    }

    /// <summary>Sphère facettée (icosaèdre subdivisé), avec relief facultatif. choix(centreFace) = sous-maillage.</summary>
    public void Rocher(System.Func<Vector3, Vector3, int> choix, Vector3 c, Vector3 rayons, int subdiv, float relief, int graine, System.Func<Vector3, float> forme = null)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var p = new List<Vector3> { new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1) };
        for (int i = 0; i < p.Count; i++) p[i] = p[i].normalized;
        var f = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
        for (int s = 0; s < subdiv; s++)
        {
            var cache = new Dictionary<long, int>(); var nf = new List<int>();
            int Mid(int a, int b) { long k = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; if (cache.TryGetValue(k, out int r)) return r; p.Add(((p[a] + p[b]) * 0.5f).normalized); cache[k] = p.Count - 1; return p.Count - 1; }
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], cc = f[i + 2], ab = Mid(a, b), bc = Mid(b, cc), ca = Mid(cc, a);
                nf.AddRange(new[] { a, ab, ca, b, bc, ab, cc, ca, bc, ab, bc, ca });
            }
            f = nf;
        }
        var rnd = new System.Random(graine);
        float o1 = (float)rnd.NextDouble() * 100f, o2 = (float)rnd.NextDouble() * 100f, o3 = (float)rnd.NextDouble() * 100f;
        var q = new Vector3[p.Count];
        for (int i = 0; i < p.Count; i++)
        {
            Vector3 d = p[i];
            float bruit = Mathf.PerlinNoise(d.x * 1.7f + o1, d.z * 1.7f + o2) * 0.6f + Mathf.PerlinNoise(d.y * 3.1f + o3, d.x * 3.1f + o1) * 0.4f;
            float k = 1f + (bruit - 0.5f) * 2f * relief;
            if (forme != null) k *= forme(d);
            q[i] = c + Vector3.Scale(d, rayons) * k;
        }
        for (int i = 0; i < f.Count; i += 3)
        {
            Vector3 a = q[f[i]], b = q[f[i + 1]], cc = q[f[i + 2]];
            Vector3 centre = (a + b + cc) / 3f, nn = Vector3.Cross(b - a, cc - a).normalized;
            Tri(choix(centre, nn), a, b, cc);
        }
    }

    public Mesh Construire(string nom)
    {
        var mesh = new Mesh { name = nom };
        if (v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = sous.Count;
        for (int i = 0; i < sous.Count; i++) mesh.SetTriangles(sous[i], i);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }
}
