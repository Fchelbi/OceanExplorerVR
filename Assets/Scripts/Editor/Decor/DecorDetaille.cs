using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Remplace le visuel des décors faits de formes simples (phare, ponton, rocher, bouées, boule)
/// par des maillages low poly détaillés, construits par code (Blender n'étant pas disponible).
/// Les anciens visuels sont seulement désactivés (retour arrière possible) ; positions, tailles,
/// colliders, scripts, Grab et Socket ne sont pas modifiés.
/// Menu : OceanExplorer > Décor.
/// </summary>
public static class DecorDetaille
{
    public const string Dossier = "Assets/AssetsItaf/Decor";
    const string Phare = "Assets/AssetsItaf/Phare/";

    static Vector2 V(float r, float y) => new Vector2(r, y);

    // ---------------------------------------------------------------- matériaux (URP Lit, couleurs unies comme l'île)
    public static Material Mat(string nom, Color c, float lisse = 0.25f, float metal = 0f, Color? emission = null)
    {
        string p = $"{Dossier}/{nom}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null)
        {
            System.IO.Directory.CreateDirectory(Dossier);
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, p);
        }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", lisse); m.SetFloat("_Metallic", metal);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetKeyword(new UnityEngine.Rendering.LocalKeyword(m.shader, "_EMISSION"), true); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }   // sinon URP retire _EMISSION au réimport
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }
    public static Material Existant(string nom) => AssetDatabase.LoadAssetAtPath<Material>(Phare + nom + ".mat");

    static Material Decor(string nom) => AssetDatabase.LoadAssetAtPath<Material>($"{Dossier}/{nom}.mat");   // sans changer ses réglages

    /// <summary>Crée (ou remplace) l'enfant "nom" de parent avec ce maillage, enregistré comme asset.</summary>
    public static GameObject Poser(Transform parent, string nom, Mesh mesh, Material[] mats, bool statique, bool ombres = true)
    {
        var ancien = parent.Find(nom); if (ancien) Object.DestroyImmediate(ancien.gameObject);
        string p = $"{Dossier}/{mesh.name}.asset";
        var dejà = AssetDatabase.LoadAssetAtPath<Mesh>(p);
        if (dejà != null) AssetDatabase.DeleteAsset(p);   // recréé : CopySerialized ne renvoie pas le maillage à la carte graphique
        System.IO.Directory.CreateDirectory(Dossier); AssetDatabase.CreateAsset(mesh, p);
        var go = new GameObject(nom);
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        r.shadowCastingMode = ombres ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
        if (statique) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
        Undo.RegisterCreatedObjectUndo(go, "Décor détaillé");
        return go;
    }

    /// <summary>Désactive un ancien visuel : l'objet entier s'il n'a ni collider ni enfant utile, sinon seulement son rendu.</summary>
    public static void Desactiver(Transform t)
    {
        if (t == null) return;
        bool garder = t.GetComponent<Collider>() != null || t.childCount > 0;
        if (garder) { var r = t.GetComponent<MeshRenderer>(); if (r) { Undo.RecordObject(r, "Décor"); r.enabled = false; } }
        else { Undo.RecordObject(t.gameObject, "Décor"); t.gameObject.SetActive(false); }
    }

    // ================================================================ PHARE
    [MenuItem("OceanExplorer/Décor/1 - Phare détaillé")]
    public static void MenuPhare() { var p = GameObject.Find("Phare"); if (p) Debug.Log("Phare : " + ConstruirePhare(p.transform, new Vector3(7886f, 6730f, -2800f)) + " triangles"); }

    /// <summary>Construit le phare détaillé. vers = point du monde vers lequel la porte est tournée (départ du joueur).</summary>
    public static int ConstruirePhare(Transform phare, Vector3 vers)
    {
        // 0 blanc, 1 rouge, 2 métal sombre, 3 pierre, 4 bois foncé, 5 laiton, 6 fenêtre éclairée
        var mats = new[]
        {
            Existant("PhareBlanc"), Existant("PhareRouge"), Existant("MetalSombre"),
            Mat("Pierre", new Color(0.62f, 0.6f, 0.56f), 0.12f),
            Mat("BoisFonce", new Color(0.42f, 0.27f, 0.15f), 0.15f),
            Mat("Laiton", new Color(0.85f, 0.65f, 0.28f), 0.65f, 0.85f),
            Mat("FenetreLumiere", new Color(0.95f, 0.72f, 0.36f), 0.85f, 0f, new Color(0.9f, 0.55f, 0.2f)),
        };
        var m = new MaillageLowPoly(mats.Length);
        Vector3 loc = phare.InverseTransformPoint(vers);
        float porte = Mathf.Atan2(loc.x, loc.z) * Mathf.Rad2Deg;
        const int SEG = 16; float pas = 360f / SEG, a0 = porte - pas * 0.5f;   // une face pile en face de la porte
        float R(float y) => Mathf.Lerp(1.85f, 1.42f, (y - 1f) / 9.8f);
        float Apo(float y) => R(y) * Mathf.Cos(pas * 0.5f * Mathf.Deg2Rad);   // distance au centre d'une face
        Vector3 Rad(float ang) => new Vector3(Mathf.Sin(ang * Mathf.Deg2Rad), 0, Mathf.Cos(ang * Mathf.Deg2Rad));
        Quaternion Rot(float ang) => Quaternion.Euler(0, ang, 0);

        // ---- socle de pierre (deux gradins)
        m.Revolution(3, new[] { V(2.35f, 0.4f), V(2.35f, 0.72f), V(2.2f, 0.78f), V(2.2f, 0.95f), V(2.05f, 1.02f), V(0, 1.02f) }, SEG, a0);

        // ---- tour : 5 bandes blanches et rouges, légèrement conique, moulures aux jonctions
        float[] lim = { 1f, 3f, 5f, 7f, 9f, 10.8f };
        for (int b = 0; b < 5; b++)
            m.Revolution(b % 2 == 0 ? 0 : 1, new[] { V(R(lim[b]), lim[b]), V(R(lim[b + 1]), lim[b + 1]) }, SEG, a0);
        foreach (float y in new[] { 3f, 5f, 7f, 9f })
            m.Revolution(0, new[] { V(R(y), y - 0.06f), V(R(y) + 0.05f, y - 0.05f), V(R(y) + 0.05f, y + 0.05f), V(R(y), y + 0.06f) }, SEG, a0);

        // ---- corniche évasée et consoles sous le balcon
        m.Revolution(0, new[] { V(R(10.8f), 10.8f), V(1.5f, 10.9f), V(1.98f, 11.0f) }, SEG, a0);
        for (int i = 0; i < SEG; i++)
        {
            float ang = porte + pas * i;
            m.Pave(0, Rad(ang) * 1.72f + Vector3.up * 10.86f, new Vector3(0.14f, 0.26f, 0.42f), Rot(ang));
        }

        // ---- balcon : plancher, poteaux, deux lisses
        m.Revolution(2, new[] { V(0, 11.0f), V(2.6f, 11.0f), V(2.66f, 11.1f), V(2.6f, 11.2f), V(0, 11.2f) }, SEG, a0);
        var haut = new List<Vector3>(); var milieu = new List<Vector3>();
        for (int i = 0; i < SEG; i++)
        {
            float ang = a0 + pas * i; Vector3 d = Rad(ang) * 2.5f;
            m.Pave(2, d + Vector3.up * 11.66f, new Vector3(0.06f, 0.92f, 0.06f), Rot(ang));
            haut.Add(d + Vector3.up * 12.12f); milieu.Add(d + Vector3.up * 11.68f);
        }
        for (int i = 0; i < SEG; i++)
        {
            if (i == 1) continue;   // ouverture en face de l'échelle (porte + 22,5°), voir ConstruireEchelle
            m.Poutre(2, haut[i], haut[(i + 1) % SEG], 0.09f, 0.06f, Vector3.up);
            m.Poutre(2, milieu[i], milieu[(i + 1) % SEG], 0.04f, 0.04f, Vector3.up);
        }

        // ---- porte en planches tournée vers le ponton
        {
            Vector3 d = Rad(porte), t = Rad(porte + 90f); Quaternion q = Rot(porte);
            float ap = Apo(1.05f);   // la tour est conique : on se cale sur le bas, le plus large
            Vector3 P(float lat, float y, float prof) => d * (ap + prof) + t * lat + Vector3.up * y;
            m.Pave(4, P(0f, 1.88f, 0.01f), new Vector3(0.82f, 1.7f, 0.03f), q);     // fond derrière les planches
            m.Pave(3, P(-0.47f, 1.88f, 0.06f), new Vector3(0.14f, 1.76f, 0.2f), q);   // chambranle gauche
            m.Pave(3, P(0.47f, 1.88f, 0.06f), new Vector3(0.14f, 1.76f, 0.2f), q);    // chambranle droit
            m.Pave(3, P(0f, 2.82f, 0.07f), new Vector3(1.12f, 0.16f, 0.24f), q);      // linteau
            m.Pave(3, P(0f, 1.0f, 0.22f), new Vector3(1.2f, 0.1f, 0.5f), q);          // marche
            for (int k = 0; k < 4; k++)                                                // 4 planches
                m.Pave(4, P(-0.3f + 0.2f * k, 1.88f, 0.045f), new Vector3(0.185f, 1.68f, 0.05f), q);
            m.Pave(4, P(0f, 1.38f, 0.085f), new Vector3(0.78f, 0.1f, 0.03f), q);      // traverses
            m.Pave(4, P(0f, 2.36f, 0.085f), new Vector3(0.78f, 0.1f, 0.03f), q);
            m.Pave(5, P(0.27f, 1.9f, 0.12f), new Vector3(0.07f, 0.18f, 0.06f), q);    // poignée
        }

        // ---- fenêtres (cadre de la couleur opposée à la bande)
        void Fenetre(float y, float ang, int cadre)
        {
            Vector3 d = Rad(ang), t = Rad(ang + 90f); Quaternion q = Rot(ang);
            float ap = Apo(y - 0.4f) + 0.01f;
            Vector3 P(float lat, float yy, float prof) => d * (ap + prof) + t * lat + Vector3.up * yy;
            m.Pave(6, P(0, y, 0.0f), new Vector3(0.44f, 0.7f, 0.03f), q);                 // vitre éclairée
            m.Pave(cadre, P(-0.26f, y, 0.03f), new Vector3(0.08f, 0.86f, 0.08f), q);      // cadre
            m.Pave(cadre, P(0.26f, y, 0.03f), new Vector3(0.08f, 0.86f, 0.08f), q);
            m.Pave(cadre, P(0, y + 0.39f, 0.03f), new Vector3(0.6f, 0.08f, 0.08f), q);
            m.Pave(3, P(0, y - 0.42f, 0.07f), new Vector3(0.66f, 0.07f, 0.2f), q);        // appui en pierre
            m.Pave(2, P(0, y, 0.03f), new Vector3(0.03f, 0.7f, 0.03f), q);                // croisillon
            m.Pave(2, P(0, y + 0.08f, 0.03f), new Vector3(0.44f, 0.03f, 0.03f), q);
        }
        Fenetre(4.1f, porte, 0);
        Fenetre(6.1f, porte + 157.5f, 1);
        Fenetre(6.1f, porte - 90f, 1);
        Fenetre(8.1f, porte, 0);

        // ---- lanterne : soubassement rouge avec porte de service, parapet, sol intérieur
        m.Revolution(1, new[] { V(1.6f, 11.2f), V(1.6f, 12.14f), V(1.98f, 12.2f), V(1.98f, 12.72f), V(2.06f, 12.75f), V(2.06f, 12.82f), V(1.86f, 12.82f), V(1.86f, 12.26f), V(0, 12.26f) }, SEG, a0);
        {
            float ang = porte + 180f; Vector3 d = Rad(ang); Quaternion q = Rot(ang);
            float ap = 1.6f * Mathf.Cos(pas * 0.5f * Mathf.Deg2Rad);
            m.Pave(4, d * (ap + 0.01f) + Vector3.up * 11.62f, new Vector3(0.5f, 0.8f, 0.05f), q);
            m.Pave(2, d * (ap + 0.03f) + Vector3.up * 12.06f, new Vector3(0.6f, 0.06f, 0.06f), q);
        }
        // support en laiton sous la boule (le Socket est à y 13.95, la boule mesure 3,1 m de diamètre)
        m.Revolution(5, new[] { V(0.55f, 12.26f), V(0.55f, 12.3f), V(0.3f, 12.36f), V(0.42f, 12.44f), V(0, 12.44f) }, 12, 0);
        // 8 montants fins (lanterne ouverte) et cercle supérieur
        for (int i = 0; i < 8; i++)
        {
            float ang = porte + 22.5f + 45f * i; Vector3 d = Rad(ang) * 2.0f;
            m.Poutre(2, d + Vector3.up * 12.82f, d + Vector3.up * 15.6f, 0.1f, 0.1f, Vector3.forward);
        }
        m.Revolution(2, new[] { V(1.9f, 15.6f), V(2.12f, 15.6f), V(2.12f, 15.74f), V(1.9f, 15.74f), V(1.9f, 15.6f) }, SEG, a0);

        // ---- toit : avant-toit, pente en coupole, nervures, boule d'aération, paratonnerre et girouette
        m.Revolution(1, new[] { V(1.9f, 15.74f), V(2.45f, 15.74f), V(2.45f, 15.85f), V(1.95f, 16.15f), V(1.25f, 16.58f), V(0.6f, 16.86f), V(0.22f, 16.97f), V(0, 16.99f) }, SEG, a0);
        for (int i = 0; i < 8; i++)
        {
            float ang = porte + 22.5f + 45f * i; Vector3 d = Rad(ang);
            m.Poutre(2, d * 2.42f + Vector3.up * 15.9f, d * 1.96f + Vector3.up * 16.19f, 0.06f, 0.05f, Vector3.up);
            m.Poutre(2, d * 1.96f + Vector3.up * 16.19f, d * 1.25f + Vector3.up * 16.62f, 0.06f, 0.05f, Vector3.up);
            m.Poutre(2, d * 1.25f + Vector3.up * 16.62f, d * 0.6f + Vector3.up * 16.9f, 0.06f, 0.05f, Vector3.up);
        }
        var boule = new List<Vector2>();
        for (int k = 0; k <= 6; k++) { float a = Mathf.PI * k / 6f; boule.Add(V(Mathf.Sin(a) * 0.24f, 17.2f - Mathf.Cos(a) * 0.24f)); }
        m.Cylindre(2, Vector3.up * 16.95f, Vector3.up * 17.0f, 0.12f, 8);
        m.Revolution(2, boule, 10, 0);
        m.Cylindre(2, Vector3.up * 17.4f, Vector3.up * 18.15f, 0.035f, 6, 0.01f);
        m.Pave(2, Vector3.up * 17.78f, new Vector3(0.62f, 0.03f, 0.03f));
        m.Pave(2, Vector3.up * 17.78f, new Vector3(0.03f, 0.03f, 0.62f));
        m.Pave(1, Vector3.up * 17.95f + Rad(porte + 40f) * 0.12f, new Vector3(0.03f, 0.14f, 0.42f), Rot(porte + 40f));   // girouette

        var mesh = m.Construire("PhareDetaille");
        int tris = m.Triangles;
        Poser(phare, "Phare détaillé", mesh, mats, true);

        // anciens visuels désactivés (colliders et scripts gardés)
        foreach (var n in new[] { "Tour/Bande 1", "Tour/Bande 2", "Tour/Bande 3", "Tour/Bande 4", "Tour/Bande 5", "Tour/Galerie",
                                  "Lanterne/Toit", "Lanterne/Pointe", "Lanterne/Montant 1", "Lanterne/Montant 2", "Lanterne/Montant 3", "Lanterne/Montant 4" })
            Desactiver(phare.Find(n));
        EditorSceneManager.MarkSceneDirty(phare.gameObject.scene);
        return tris;
    }

    // ================================================================ PONTON
    [MenuItem("OceanExplorer/Décor/2 - Ponton détaillé")]
    public static void MenuPonton() { var p = GameObject.Find("Ponton"); if (p) Debug.Log("Ponton : " + ConstruirePonton(p.transform) + " triangles"); }

    /// <summary>
    /// Ponton : vraies planches séparées (clouées), longerons, traverses, poteaux en bois avec cordes,
    /// poteaux bas pour ne pas cacher la bouée, amarre qui plonge dans l'eau, anneau d'amarrage, taquet, échelle.
    /// Repère local du ponton : plancher de x -1 à 1, z -3,5 à 3,5, dessus à y 0,30 (le joueur marche dessus).
    /// </summary>
    public static int ConstruirePonton(Transform ponton)
    {
        // 0 bois, 1 bois des planches (clair), 2 bois grisé, 3 bois foncé, 4 métal sombre, 5 corde
        var mats = new[]
        {
            Existant("Bois"),
            Mat("BoisPlanche", new Color(0.56f, 0.4f, 0.25f), 0.14f),
            Mat("BoisGrise", new Color(0.5f, 0.44f, 0.37f), 0.1f),
            Mat("BoisFonce", new Color(0.42f, 0.27f, 0.15f), 0.15f),
            Existant("MetalSombre"),
            Mat("Corde", new Color(0.76f, 0.64f, 0.44f), 0.08f),
        };
        var m = new MaillageLowPoly(mats.Length);
        var rnd = new System.Random(42);
        float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        const float dessus = 0.30f, ep = 0.06f;

        // ---- planches : 26 planches de 24 cm, joints de 2,5 cm, légères irrégularités
        int nb = 26; float pasZ = 7.0f / nb;
        for (int i = 0; i < nb; i++)
        {
            float z = -3.5f + pasZ * (i + 0.5f);
            float l = 2.06f + R(-0.04f, 0.04f), dx = R(-0.025f, 0.025f), h = R(-0.006f, 0.004f);
            int mat = i % 5 == 3 ? 2 : (i % 3 == 1 ? 0 : 1);
            var q = Quaternion.Euler(R(-0.6f, 0.6f), R(-1.2f, 1.2f), R(-0.5f, 0.5f));
            m.Pave(mat, new Vector3(dx, dessus - ep * 0.5f + h, z), new Vector3(l, ep, pasZ - 0.025f), q);
            foreach (float x in new[] { -0.85f, 0.85f })                                   // 2 clous sur chaque longeron
                foreach (float dz in new[] { -0.06f, 0.06f })
                    m.Pave(4, new Vector3(x + dx * 0.5f, dessus + h + 0.002f, z + dz), new Vector3(0.022f, 0.008f, 0.022f));
        }
        // ---- longerons et traverses sous le plancher
        foreach (float x in new[] { -0.85f, 0.85f })
            m.Pave(3, new Vector3(x, dessus - ep - 0.08f, 0), new Vector3(0.12f, 0.16f, 7.0f));
        foreach (float z in new[] { -3f, -1f, 1f, 3f })
            m.Pave(3, new Vector3(0, dessus - ep - 0.22f, z), new Vector3(2.0f, 0.12f, 0.12f));

        // ---- poteaux : aux mêmes z que les anciens pieux, au bord du plancher, dépassant de 65 cm
        foreach (float x in new[] { -1.07f, 1.07f })
            foreach (float z in new[] { -3f, -1f, 1f, 3f })
            {
                float rr = 0.1f;
                float th = x < 0 ? 0.33f : 0.52f;   // côté bouée « Plonger » : têtes de pieux à ras du plancher, pour ne pas la cacher
                var b = new Vector3(x, -2.25f, z); var t = new Vector3(x, th, z);
                m.Cylindre(0, b, t, rr, 8);
                m.Revolution(3, new[] { V(rr, th), V(rr * 0.55f, th + 0.08f), V(0, th + 0.1f) }, 8, 0, new Vector3(x, 0, z));   // tête biseautée
                m.Pave(4, new Vector3(x * 0.96f, dessus - 0.12f, z), new Vector3(0.05f, 0.05f, 0.05f));                // boulon
                if (x > 0) for (int k = 0; k < 3; k++)                                                                 // tours de corde
                    m.Anneau(5, new Vector3(x, 0.38f + k * 0.04f, z), rr + 0.018f, 0.02f, 10, 5);
                // algues / usure au niveau de l'eau
                m.Cylindre(2, new Vector3(x, -0.55f, z), new Vector3(x, -0.25f, z), rr + 0.012f, 8);
            }
        // ---- amarre : de l'anneau du dernier poteau côté boule jusque dans l'eau (pas de main courante : elle cachait la bouée)
        {
            var pts = new List<Vector3>();
            var depart = new Vector3(1.19f, 0.36f, 3f); var fin = new Vector3(2.6f, -0.45f, 4.6f);
            for (int k = 0; k <= 10; k++) { float u = k / 10f; pts.Add(Vector3.Lerp(depart, fin, u) + Vector3.down * (0.25f * 4f * u * (1 - u))); }
            m.Tube(5, pts, 0.026f, 6);
        }
        // ---- anneau d'amarrage côté boule et taquet avec corde enroulée
        m.Anneau(4, new Vector3(1.19f, 0.36f, 3f), 0.09f, 0.014f, 12, 5, Quaternion.Euler(0, 0, 90));
        m.Pave(4, new Vector3(1.16f, 0.43f, 3f), new Vector3(0.04f, 0.06f, 0.06f));
        m.Pave(4, new Vector3(0.7f, dessus + 0.02f, 2.6f), new Vector3(0.08f, 0.04f, 0.3f));      // taquet
        m.Pave(4, new Vector3(0.7f, dessus + 0.06f, 2.6f), new Vector3(0.06f, 0.04f, 0.42f));
        for (int k = 0; k < 4; k++)                                                                 // rouleau de corde
            m.Anneau(5, new Vector3(0.62f, dessus + 0.025f + k * 0.04f, 2.15f), 0.2f - k * 0.025f, 0.022f, 14, 5);
        // ---- échelle au bout du ponton, qui descend dans l'eau
        foreach (float x in new[] { -0.28f, 0.28f })
            m.Poutre(4, new Vector3(x, dessus + 0.35f, 3.56f), new Vector3(x, -1.2f, 3.62f), 0.05f, 0.05f, Vector3.forward);
        for (int k = 0; k < 5; k++)
        {
            float y = dessus - 0.15f - k * 0.3f;
            m.Cylindre(4, new Vector3(-0.28f, y, 3.58f + k * 0.008f), new Vector3(0.28f, y, 3.58f + k * 0.008f), 0.02f, 6);
        }

        var mesh = m.Construire("PontonDetaille");
        int tris = m.Triangles;
        Poser(ponton, "Ponton détaillé", mesh, mats, true);
        Desactiver(ponton.Find("Plancher"));
        foreach (Transform c in ponton) if (c.name == "Pieu") Desactiver(c);
        EditorSceneManager.MarkSceneDirty(ponton.gameObject.scene);
        return tris;
    }

    // ================================================================ ROCHER
    [MenuItem("OceanExplorer/Décor/3 - Rocher détaillé")]
    public static void MenuRocher() { var p = GameObject.Find("Phare"); if (p) Debug.Log("Rocher : " + ConstruireRocher(p.transform) + " triangles"); }

    /// <summary>
    /// Rocher sous le phare : masse principale en dôme irrégulier, 3 blocs aux places des anciennes sphères,
    /// galets, 3 teintes de gris selon l'orientation, algues et brins d'algues autour de la ligne d'eau (y local ≈ -0,3).
    /// Les colliders d'origine (capsule + 3 sphères) sont gardés, seuls leurs rendus sont coupés.
    /// </summary>
    public static int ConstruireRocher(Transform phare)
    {
        var mats = new[]
        {
            Mat("RocherClair", new Color(0.68f, 0.66f, 0.63f), 0.12f),
            Mat("RocherMoyen", new Color(0.52f, 0.5f, 0.48f), 0.1f),
            Mat("RocherFonce", new Color(0.36f, 0.35f, 0.34f), 0.08f),
            Mat("AlgueFoncee", new Color(0.16f, 0.33f, 0.18f), 0.35f),
            Mat("AlgueClaire", new Color(0.36f, 0.56f, 0.24f), 0.2f),
            Mat("RocherMouille", new Color(0.22f, 0.25f, 0.26f), 0.6f),
        };
        const float eau = -0.3f;
        var m = new MaillageLowPoly(mats.Length);
        var rnd = new System.Random(7);
        float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        int Choix(Vector3 c, Vector3 n)
        {
            float h = Mathf.Abs(Mathf.Sin(c.x * 12.9898f + c.z * 78.233f + c.y * 37.719f) * 43758.5453f) % 1f;   // bruit par face
            if (c.y < eau - 0.45f) return 5;                                     // sous l'eau : roche mouillée
            if (c.y < eau + 0.35f) return n.y > -0.3f ? (h < 0.55f ? 3 : (h < 0.8f ? 4 : 5)) : 5;   // ligne d'eau : algues
            if (c.y < eau + 0.6f && h < 0.3f) return 3;                          // quelques algues un peu plus haut
            if (n.y > 0.75f) return h < 0.7f ? 0 : 1;                            // dessus éclairé
            if (n.y > 0.25f) return h < 0.55f ? 1 : (h < 0.85f ? 0 : 2);
            return h < 0.6f ? 2 : 1;                                             // flancs raides
        }
        // décalage aléatoire de chaque sommet : casse l'aspect de sphère géodésique régulière
        float Jit(Vector3 d) { float h = Mathf.Abs(Mathf.Sin(Vector3.Dot(d, new Vector3(127.1f, 311.7f, 74.7f))) * 43758.5453f) % 1f; return 1f + (h - 0.5f) * 0.16f; }
        // ---- masse principale (le haut, sous le socle du phare, reste vers y 0,8)
        m.Rocher(Choix, new Vector3(0, -1.15f, 0), new Vector3(4.5f, 2.05f, 4.3f), 3, 0.3f, 11,
            d => Jit(d) * (d.y > 0.55f ? Mathf.Lerp(1f, 0.93f, (d.y - 0.55f) / 0.45f) : 1f));
        // ---- 3 blocs (mêmes places que les anciennes sphères) et blocs secondaires
        m.Rocher(Choix, new Vector3(2.6f, 0.25f, 1.5f), new Vector3(1.65f, 1.1f, 1.45f), 2, 0.38f, 21, Jit);
        m.Rocher(Choix, new Vector3(-2.4f, 0.05f, 2.2f), new Vector3(1.45f, 0.95f, 1.75f), 2, 0.38f, 22, Jit);
        m.Rocher(Choix, new Vector3(-1.5f, -0.25f, -3.0f), new Vector3(1.85f, 0.85f, 1.25f), 2, 0.38f, 23, Jit);
        m.Rocher(Choix, new Vector3(3.3f, -0.35f, -1.6f), new Vector3(1.2f, 0.8f, 1.0f), 2, 0.4f, 24, Jit);
        m.Rocher(Choix, new Vector3(0.6f, -0.45f, 3.9f), new Vector3(1.1f, 0.6f, 0.9f), 2, 0.4f, 25, Jit);
        // ---- galets autour, à la ligne d'eau
        for (int i = 0; i < 14; i++)
        {
            float a = R(0, Mathf.PI * 2), d = R(4.0f, 5.2f), t = R(0.22f, 0.5f);
            m.Rocher(Choix, new Vector3(Mathf.Cos(a) * d, eau + R(-0.15f, 0.12f), Mathf.Sin(a) * d), new Vector3(t * R(1f, 1.5f), t * R(0.55f, 0.8f), t), 1, 0.25f, 100 + i);
        }
        // ---- brins d'algues (lames fines, double face) autour de l'eau
        for (int i = 0; i < 60; i++)
        {
            float a = R(0, Mathf.PI * 2), d = R(3.7f, 4.7f);
            var pied = new Vector3(Mathf.Cos(a) * d, eau + R(-0.25f, 0.1f), Mathf.Sin(a) * d);
            var dehors = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var cote = Vector3.Cross(Vector3.up, dehors) * R(0.05f, 0.08f);
            float h = R(0.35f, 0.75f);
            var milieu = pied + Vector3.up * h * 0.55f + dehors * R(0.08f, 0.2f) + cote * R(-1.5f, 1.5f);
            var bout = pied + Vector3.up * h + dehors * R(0.2f, 0.4f) + cote * R(-2.5f, 2.5f);
            int mt = i % 3 == 0 ? 4 : 3;
            m.Tri(mt, pied - cote, milieu - cote * 0.6f, pied + cote); m.Tri(mt, pied + cote, milieu - cote * 0.6f, pied - cote);
            m.Tri(mt, pied + cote, milieu - cote * 0.6f, milieu + cote * 0.6f); m.Tri(mt, milieu + cote * 0.6f, milieu - cote * 0.6f, pied + cote);
            m.Tri(mt, milieu - cote * 0.6f, bout, milieu + cote * 0.6f); m.Tri(mt, milieu + cote * 0.6f, bout, milieu - cote * 0.6f);
        }

        var mesh = m.Construire("RocherDetaille");
        int tris = m.Triangles;
        var groupe = phare.Find("Rocher");
        Poser(groupe, "Rocher détaillé", mesh, mats, true);
        foreach (var n in new[] { "Rocher Base", "Rocher Bloc 1", "Rocher Bloc 2", "Rocher Bloc 3" }) Desactiver(groupe.Find(n));
        CollisionsRocher(groupe, mesh);
        EditorSceneManager.MarkSceneDirty(phare.gameObject.scene);
        return tris;
    }

    [MenuItem("OceanExplorer/Décor/3b - Collisions du rocher")]
    public static void MenuCollisionsRocher()
    {
        var p = GameObject.Find("Phare"); if (!p) return;
        var groupe = p.transform.Find("Rocher");
        CollisionsRocher(groupe, groupe.Find("Rocher détaillé").GetComponent<MeshFilter>().sharedMesh);
        EditorSceneManager.MarkSceneDirty(p.scene);
    }

    /// <summary>
    /// Un collider convexe (plein : on ne peut pas se retrouver coincé dedans) par masse de pierre visible.
    /// Les anciens colliders capsule / sphères dépassaient de plus d'un mètre et barraient l'accès à la tour : désactivés.
    /// Le maillage commence par les 6 masses, dans l'ordre de ConstruireRocher (facettes : 3 sommets par triangle).
    /// </summary>
    static void CollisionsRocher(Transform groupe, Mesh visuel)
    {
        foreach (var n in new[] { "Rocher Base", "Rocher Bloc 1", "Rocher Bloc 2", "Rocher Bloc 3" })
        {
            var t = groupe.Find(n); var ancien = t ? t.GetComponent<Collider>() : null;
            if (ancien) { Undo.RecordObject(ancien, "Collisions du rocher"); ancien.enabled = false; }
        }
        var vieux = groupe.Find("Collisions du rocher"); if (vieux) Undo.DestroyObjectImmediate(vieux.gameObject);
        var go = new GameObject("Collisions du rocher"); go.transform.SetParent(groupe, false); go.layer = groupe.gameObject.layer;
        Undo.RegisterCreatedObjectUndo(go, "Collisions du rocher");
        var sommets = visuel.vertices; int debut = 0;
        int[] tris = { 1280, 320, 320, 320, 320, 320 };
        for (int k = 0; k < tris.Length; k++)
        {
            var pts = new List<Vector3>(); var idx = new List<int>(); var vus = new Dictionary<Vector3, int>();
            for (int i = 0; i < tris[k] * 3; i++)
            {
                var s = sommets[debut + i];
                if (!vus.TryGetValue(s, out int j)) { j = pts.Count; pts.Add(s); vus[s] = j; }
                idx.Add(j);
            }
            debut += tris[k] * 3;
            var mesh = new Mesh { name = "CollisionRocher" + (k + 1) };
            mesh.SetVertices(pts); mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
            string p = $"{Dossier}/{mesh.name}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(p) != null) AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(mesh, p);
            var mc = go.AddComponent<MeshCollider>(); mc.convex = true; mc.sharedMesh = mesh;
        }
    }

    // ================================================================ ÉCHELLE
    [MenuItem("OceanExplorer/Décor/6 - Échelle du phare")]
    public static void MenuEchelle() { var p = GameObject.Find("Phare"); if (p) Debug.Log("Échelle : " + ConstruireEchelle(p.transform, new Vector3(7886f, 6730f, -2800f)) + " triangles"); }

    /// <summary>
    /// Échelle du pied du phare au balcon, à gauche de la porte vue du ponton : montants, barreaux, fixations à la tour,
    /// plateforme d'arrivée dans l'ouverture de la rambarde, passerelle en planches depuis le bout du ponton.
    /// </summary>
    public static int ConstruireEchelle(Transform phare, Vector3 vers)
    {
        // 0 métal sombre (rambarde), 1 rouge, 2 planches, 3 bois foncé, 4 laiton, 5 métal clair (barreaux bien visibles)
        var mats = new[]
        {
            Existant("MetalSombre"), Existant("PhareRouge"), Decor("BoisPlanche"), Decor("BoisFonce"), Decor("Laiton"),
            Mat("MetalEchelle", new Color(0.93f, 0.9f, 0.82f), 0.4f, 0.1f),
        };
        var m = new MaillageLowPoly(mats.Length);
        Vector3 loc = phare.InverseTransformPoint(vers);
        float porte = Mathf.Atan2(loc.x, loc.z) * Mathf.Rad2Deg, angle = porte + 22.5f;
        const float rEch = 3.2f, demi = 0.27f, pied = 0.3f, balcon = 11.2f, bout = 3.1f, demiPl = 0.488f;
        float RTour(float y) => Mathf.Lerp(1.85f, 1.42f, (y - 1f) / 9.8f);

        // ---- passerelle, dans l'axe du ponton
        m.M = Matrix4x4.Rotate(Quaternion.Euler(0, porte, 0));
        const float px0 = 0.36f, px1 = 2.0f, pz0 = 2.78f, pz1 = 3.86f;
        int nb = 7; float pas = (px1 - px0) / nb;
        for (int i = 0; i < nb; i++)
            m.Pave(2, new Vector3(px0 + pas * (i + 0.5f), pied - 0.03f, (pz0 + pz1) * 0.5f + (i % 2 == 0 ? 0.012f : -0.012f)), new Vector3(pas - 0.022f, 0.06f, pz1 - pz0));
        foreach (float z in new[] { pz0 + 0.14f, pz1 - 0.14f })
            m.Pave(3, new Vector3((px0 + px1) * 0.5f, pied - 0.13f, z), new Vector3(px1 - px0, 0.14f, 0.1f));
        foreach (float x in new[] { px0 + 0.1f, px1 - 0.06f })
            foreach (float z in new[] { pz0 + 0.1f, pz1 - 0.06f })
                m.Cylindre(3, new Vector3(x, -2.0f, z), new Vector3(x, pied - 0.06f, z), 0.07f, 8);

        // ---- échelle
        m.M = Matrix4x4.Rotate(Quaternion.Euler(0, angle, 0));
        const float hautMontant = 12.25f;
        foreach (float x in new[] { -demi, demi })
        {
            m.Poutre(1, new Vector3(x, pied, rEch), new Vector3(x, hautMontant, rEch), 0.07f, 0.1f, Vector3.forward);
            m.Pave(0, new Vector3(x, pied + 0.03f, rEch), new Vector3(0.16f, 0.06f, 0.2f));              // patin
            // main courante : du haut du montant à la rambarde
            m.Poutre(0, new Vector3(x, hautMontant - 0.03f, rEch), new Vector3(Mathf.Sign(x) * demiPl, 12.12f, bout - 0.04f), 0.05f, 0.05f, Vector3.up);
        }
        for (float y = pied + 0.3f; y < balcon - 0.05f; y += 0.303f)
            m.Cylindre(5, new Vector3(-demi, y, rEch), new Vector3(demi, y, rEch), 0.028f, 6);
        // ---- fixations : deux bras, une entretoise et une jambe de force, tous les 2 m (au-dessus de la porte)
        foreach (float y in new[] { 3.7f, 5.8f, 7.9f, 9.9f })
        {
            float rt = RTour(y) * 0.98f - 0.04f, rb = RTour(y - 0.7f) * 0.98f - 0.04f;
            foreach (float x in new[] { -demi, demi })
            {
                m.Poutre(0, new Vector3(x, y, rt), new Vector3(x, y, rEch), 0.05f, 0.05f, Vector3.up);
                m.Poutre(0, new Vector3(x, y - 0.7f, rb), new Vector3(x, y, rEch - 0.25f), 0.04f, 0.04f, Vector3.up);
                m.Pave(0, new Vector3(x, y, rt + 0.05f), new Vector3(0.14f, 0.2f, 0.06f));                 // platine
                m.Pave(4, new Vector3(x, y, rEch), new Vector3(0.1f, 0.09f, 0.13f));                        // collier
            }
            m.Poutre(0, new Vector3(-demi, y, 2.4f), new Vector3(demi, y, 2.4f), 0.04f, 0.04f, Vector3.up);
        }
        // ---- plateforme d'arrivée : plancher, rambardes des deux côtés, consoles
        m.Pave(0, new Vector3(0, balcon - 0.1f, (2.4f + bout) * 0.5f), new Vector3(demiPl * 2f + 0.06f, 0.196f, bout - 2.4f));
        m.Pave(4, new Vector3(0, balcon - 0.03f, bout + 0.005f), new Vector3(demi * 2f, 0.06f, 0.03f));     // nez de marche
        foreach (float x in new[] { -demiPl, demiPl })
        {
            m.Pave(0, new Vector3(x, 11.66f, bout - 0.04f), new Vector3(0.06f, 0.92f, 0.06f));
            m.Poutre(0, new Vector3(x, 12.12f, 2.452f), new Vector3(x, 12.12f, bout - 0.01f), 0.09f, 0.06f, Vector3.up);
            m.Poutre(0, new Vector3(x, 11.68f, 2.452f), new Vector3(x, 11.68f, bout - 0.01f), 0.04f, 0.04f, Vector3.up);
            m.Poutre(0, new Vector3(x * 0.8f, 10.1f, RTour(10.1f) * 0.98f - 0.04f), new Vector3(x * 0.8f, 11.02f, bout - 0.12f), 0.07f, 0.07f, Vector3.up);
        }
        m.M = Matrix4x4.identity;

        var mesh = m.Construire("EchellePhareDetaille");
        var go = Poser(phare, "Échelle du phare", mesh, mats, true);

        // ---- colliders simples et script
        GameObject Boite(string nom, float ang, Vector3 c, Vector3 s)
        {
            var b = new GameObject(nom); b.transform.SetParent(go.transform, false); b.layer = go.layer;
            b.transform.localRotation = Quaternion.Euler(0, ang, 0);
            var bc = b.AddComponent<BoxCollider>(); bc.center = c; bc.size = s; return b;
        }
        Boite("Collision passerelle", porte, new Vector3((px0 + px1) * 0.5f, pied - 0.06f, (pz0 + pz1) * 0.5f), new Vector3(px1 - px0, 0.12f, pz1 - pz0));
        Boite("Collision échelle", angle, new Vector3(0, (pied + balcon) * 0.5f - 0.05f, rEch), new Vector3(demi * 2f + 0.07f, balcon - pied - 0.1f, 0.1f));
        Boite("Collision plateforme", angle, new Vector3(0, balcon - 0.1f, (2.4f + bout) * 0.5f), new Vector3(demiPl * 2f, 0.2f, bout - 2.4f));
        var repere = new GameObject("Pied de l'échelle"); repere.transform.SetParent(go.transform, false);
        repere.transform.localPosition = Quaternion.Euler(0, angle, 0) * new Vector3(0, pied + 0.5f, rEch);
        var e = go.AddComponent<EchellePhare>();
        e.angle = angle; e.hauteurPied = pied; e.hauteurBalcon = balcon; e.pied = repere.transform;
        EditorSceneManager.MarkSceneDirty(phare.gameObject.scene);
        return m.Triangles;
    }

    // ================================================================ BOUÉES
    [MenuItem("OceanExplorer/Décor/4 - Bouées détaillées")]
    public static void MenuBouees() { Debug.Log("Bouées : " + ConstruireBouees() + " triangles par bouée"); }

    /// <summary>
    /// Vraie bouée marine : flotteur rouge et blanc avec défense en caoutchouc, pont, structure en treillis
    /// (4 montants, cerclages, croisillons), plateforme, petite lanterne jaune lumineuse et anneau de levage.
    /// Même maillage pour « Plonger » et « Remonter ». Textes, colliders, scripts et sons inchangés.
    /// </summary>
    public static int ConstruireBouees()
    {
        // 0 rouge, 1 blanc, 2 métal sombre, 3 caoutchouc, 4 lumière jaune, 5 laiton, 6 coque sous l'eau
        var mats = new[]
        {
            Existant("PhareRouge"), Existant("PhareBlanc"), Existant("MetalSombre"),
            Mat("Caoutchouc", new Color(0.1f, 0.1f, 0.11f), 0.3f),
            Mat("BoueeLumiere", new Color(1f, 0.79f, 0.24f), 0.8f, 0f, new Color(1.6f, 1.05f, 0.3f)),
            Mat("Laiton", new Color(0.78f, 0.6f, 0.26f), 0.65f, 0.8f),
            Mat("CoqueSombre", new Color(0.35f, 0.1f, 0.09f), 0.35f),
        };
        var m = new MaillageLowPoly(mats.Length);
        const int seg = 16;
        // ---- flotteur : quille sombre, corps rouge, bande blanche, épaule rouge, pont
        m.Revolution(6, new[] { V(0f, -0.24f), V(0.2f, -0.24f), V(0.34f, -0.16f), V(0.42f, -0.04f), V(0.44f, 0.04f) }, seg);
        m.Revolution(0, new[] { V(0.44f, 0.04f), V(0.46f, 0.14f), V(0.46f, 0.26f) }, seg);
        m.Revolution(1, new[] { V(0.46f, 0.26f), V(0.455f, 0.36f) }, seg);
        m.Revolution(0, new[] { V(0.455f, 0.36f), V(0.43f, 0.45f), V(0.36f, 0.5f), V(0.36f, 0.53f), V(0f, 0.53f) }, seg);
        // ---- défense en caoutchouc et petits taquets de la défense
        m.Anneau(3, new Vector3(0, 0.2f, 0), 0.475f, 0.045f, 20, 6);
        for (int i = 0; i < 8; i++)
        {
            var q = Quaternion.Euler(0, i * 45f + 22.5f, 0);
            m.Pave(2, q * new Vector3(0, 0.2f, 0.47f), new Vector3(0.05f, 0.11f, 0.03f), q);
        }
        // ---- pont : liston métallique et 2 œillets de levage
        m.Anneau(2, new Vector3(0, 0.525f, 0), 0.36f, 0.018f, 20, 5);
        foreach (float a in new[] { 90f, 270f })
        {
            var q = Quaternion.Euler(0, a, 0);
            m.Anneau(5, q * new Vector3(0, 0.585f, 0.33f), 0.05f, 0.012f, 10, 5, q * Quaternion.Euler(0, 0, 0) * Quaternion.Euler(0, 90, 0) * Quaternion.Euler(90, 0, 0));
            m.Pave(2, q * new Vector3(0, 0.54f, 0.33f), new Vector3(0.08f, 0.025f, 0.05f), q);
        }
        // ---- structure en treillis : 4 montants, 2 cerclages, croisillons
        var bas = new Vector3[4]; var haut = new Vector3[4]; var mi = new Vector3[4];
        for (int i = 0; i < 4; i++)
        {
            var q = Quaternion.Euler(0, i * 90f + 45f, 0);
            bas[i] = q * new Vector3(0, 0.53f, 0.27f); haut[i] = q * new Vector3(0, 1.3f, 0.13f);
            mi[i] = Vector3.Lerp(bas[i], haut[i], 0.5f);
            m.Cylindre(0, bas[i], haut[i], 0.025f, 6);
            m.Pave(2, bas[i] + Vector3.up * 0.015f, new Vector3(0.07f, 0.03f, 0.07f), q);   // pied boulonné
        }
        m.Anneau(1, new Vector3(0, 0.915f, 0), 0.2f, 0.02f, 16, 5);
        m.Anneau(0, new Vector3(0, 1.12f, 0), 0.16f, 0.018f, 16, 5);
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            m.Cylindre(2, bas[i], mi[j], 0.012f, 5);
            m.Cylindre(2, bas[j], mi[i], 0.012f, 5);
        }
        // ---- plaque de marque blanche et rouge entre les montants (repère de jour)
        for (int i = 0; i < 4; i++)
        {
            var q = Quaternion.Euler(0, i * 90f, 0);
            m.Pave(1, q * new Vector3(0, 1.0f, 0.15f), new Vector3(0.2f, 0.14f, 0.012f), q);
            m.Pave(0, q * new Vector3(0, 1.0f, 0.157f), new Vector3(0.2f, 0.045f, 0.004f), q);
        }
        // ---- plateforme, lanterne (socle, lentille lumineuse, barreaux, chapeau), anneau de levage
        m.Revolution(2, new[] { V(0f, 1.29f), V(0.17f, 1.29f), V(0.17f, 1.32f), V(0f, 1.32f) }, seg);
        m.Revolution(2, new[] { V(0.08f, 1.32f), V(0.085f, 1.36f), V(0f, 1.36f) }, 10);
        m.Revolution(4, new[] { V(0f, 1.36f), V(0.07f, 1.37f), V(0.085f, 1.41f), V(0.085f, 1.45f), V(0.07f, 1.49f), V(0f, 1.5f) }, 10);
        for (int i = 0; i < 4; i++)
        {
            var q = Quaternion.Euler(0, i * 90f + 45f, 0);
            m.Cylindre(2, q * new Vector3(0, 1.36f, 0.095f), q * new Vector3(0, 1.5f, 0.095f), 0.008f, 4);
        }
        m.Revolution(0, new[] { V(0f, 1.5f), V(0.11f, 1.5f), V(0.1f, 1.525f), V(0.05f, 1.55f), V(0f, 1.555f) }, 10);
        m.Anneau(5, new Vector3(0, 1.59f, 0), 0.035f, 0.009f, 10, 4, Quaternion.Euler(90, 0, 0));
        // ---- garde-corps de la plateforme
        m.Anneau(2, new Vector3(0, 1.34f, 0), 0.165f, 0.008f, 16, 4);

        var mesh = m.Construire("BoueeDetaillee");
        int tris = m.Triangles;
        GameObject modele = null;
        foreach (var n in new[] { "Bouee Plonger", "Bouee Remonter" })
        {
            var b = GameObject.Find(n)?.transform; if (b == null) continue;
            GameObject go;
            if (modele == null) { go = Poser(b, "Bouée détaillée", mesh, mats, false); modele = go; }
            else
            {
                var ancien = b.Find("Bouée détaillée"); if (ancien) Object.DestroyImmediate(ancien.gameObject);
                go = Object.Instantiate(modele, b, false); go.name = "Bouée détaillée"; go.layer = b.gameObject.layer;
                Undo.RegisterCreatedObjectUndo(go, "Décor détaillé");
            }
            go.transform.SetSiblingIndex(0);   // premier rendu trouvé : la balise et la flèche visent toute la bouée
            foreach (var old in new[] { "Corps", "Bande", "Mat", "Boule" }) Desactiver(b.Find(old));
        }
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        return tris;
    }

    // ================================================================ BOULE
    [MenuItem("OceanExplorer/Décor/5 - Boule détaillée")]
    public static void MenuBoule() { Debug.Log("Boule : " + ConstruireBoule() + " triangles"); }

    /// <summary>
    /// Boule du phare (repère local : rayon 0,5) : verre turquoise lumineux à facettes, cœur brillant taillé
    /// (renderer piloté par PhareActivation), fine armature en métal doré. Rigidbody, collider, Grab, attache,
    /// flottaison (GlobeReturnHome) inchangés. L'ancienne sphère « Coeur du Phare » est gardée, rendu coupé.
    /// </summary>
    public static int ConstruireBoule()
    {
        var b = GameObject.Find("GlobeDesVagues").transform;
        var vieux = b.Find("Coeur du Phare");
        // cœur opaque émissif : PhareActivation règle son _EmissionColor (repos / allumé) comme pour l'ancienne sphère
        var matCoeur = Mat("CoeurBrillant", new Color(1f, 0.82f, 0.3f), 0.85f, 0f, new Color(1f, 0.7f, 0.2f));

        // ---- verre : copie du matériau Vitre, teinté turquoise, très lisse (reflets), légère lueur ; dessiné après le cœur
        string pv = $"{Dossier}/VerreBoule.mat";
        var verre = AssetDatabase.LoadAssetAtPath<Material>(pv);
        if (verre == null) { verre = new Material(Existant("Vitre")); AssetDatabase.CreateAsset(verre, pv); }
        verre.CopyPropertiesFromMaterial(Existant("Vitre"));
        verre.SetColor("_BaseColor", new Color(0.55f, 0.93f, 0.95f, 0.22f));
        verre.SetFloat("_Smoothness", 0.97f); verre.SetFloat("_Metallic", 0.1f);
        verre.EnableKeyword("_EMISSION"); verre.SetColor("_EmissionColor", new Color(0.03f, 0.2f, 0.2f)); verre.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        verre.renderQueue = 3010; verre.enableInstancing = true;
        EditorUtility.SetDirty(verre);
        var or = Mat("OrBoule", new Color(1f, 0.78f, 0.32f), 0.7f, 0.55f);

        // ---- maillage du verre : sphère à facettes (20 x 12)
        var mv = new MaillageLowPoly(1);
        var prof = new List<Vector2>();
        for (int i = 0; i <= 12; i++) { float a = -90f + 180f * i / 12f; prof.Add(V(0.49f * Mathf.Cos(a * Mathf.Deg2Rad), 0.49f * Mathf.Sin(a * Mathf.Deg2Rad))); }
        prof[0] = V(0, -0.49f); prof[12] = V(0, 0.49f);
        mv.Revolution(0, prof, 20, 9f);
        // ---- cœur taillé : pierre à facettes
        var mc = new MaillageLowPoly(1);
        mc.Rocher((c, n) => 0, Vector3.zero, new Vector3(0.27f, 0.31f, 0.27f), 1, 0.12f, 5);
        // ---- armature dorée
        var ma = new MaillageLowPoly(1);
        for (int i = 0; i < 4; i++) ma.Anneau(0, Vector3.zero, 0.5f, 0.011f, 32, 5, Quaternion.Euler(0, i * 45f, 0) * Quaternion.Euler(0, 0, 90));   // méridiens
        ma.Anneau(0, Vector3.zero, 0.505f, 0.017f, 32, 6);                                                                                      // équateur
        foreach (float y in new[] { -0.3f, 0.3f }) ma.Anneau(0, new Vector3(0, y, 0), Mathf.Sqrt(0.25f - y * y) + 0.004f, 0.008f, 28, 5);    // tropiques
        ma.Revolution(0, new[] { V(0f, 0.47f), V(0.13f, 0.47f), V(0.12f, 0.5f), V(0.07f, 0.535f), V(0.03f, 0.545f), V(0f, 0.55f) }, 12);         // calotte haute
        ma.Revolution(0, new[] { V(0f, -0.56f), V(0.03f, -0.55f), V(0.08f, -0.53f), V(0.12f, -0.5f), V(0.13f, -0.47f), V(0f, -0.47f) }, 12);      // calotte basse
        ma.Revolution(0, new[] { V(0f, -0.63f), V(0.02f, -0.6f), V(0.025f, -0.56f), V(0f, -0.56f) }, 8);                                        // pointe
        ma.Anneau(0, new Vector3(0, 0.6f, 0), 0.045f, 0.01f, 12, 5, Quaternion.Euler(90, 0, 0));                                                   // anneau
        for (int i = 0; i < 8; i++)                                                                                                             // rivets
            ma.Rocher((c, n) => 0, Quaternion.Euler(0, i * 45f, 0) * new Vector3(0, 0, 0.52f), Vector3.one * 0.022f, 0, 0.05f, i);

        int tris = mv.Triangles + mc.Triangles + ma.Triangles;
        var gVerre = Poser(b, "Verre de la boule", mv.Construire("BouleVerre"), new[] { verre }, false, false);
        var gCoeur = Poser(b, "Coeur brillant", mc.Construire("BouleCoeur"), new[] { matCoeur }, false, false);
        var gArm = Poser(b, "Armature dorée", ma.Construire("BouleArmature"), new[] { or }, false, true);
        gVerre.transform.SetSiblingIndex(0);   // premier rendu trouvé : la balise entoure toute la boule
        gCoeur.transform.SetSiblingIndex(1); gArm.transform.SetSiblingIndex(2);
        Desactiver(vieux);
        // PhareActivation fait briller le nouveau cœur
        foreach (var pa in Object.FindObjectsByType<PhareActivation>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(pa);
            var pr = so.FindProperty("boule");
            if (pr != null && (pr.objectReferenceValue == null || pr.objectReferenceValue == vieux.GetComponent<MeshRenderer>()))
            { pr.objectReferenceValue = gCoeur.GetComponent<MeshRenderer>(); so.ApplyModifiedProperties(); }
        }
        EditorSceneManager.MarkSceneDirty(b.gameObject.scene);
        return tris;
    }
}
