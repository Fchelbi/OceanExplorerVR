using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

/// <summary>
/// Taille du joueur. Le XR Origin est agrandi d'un facteur (160 au-dessus de l'eau, 1 sous l'eau) :
/// mains, yeux, capsule de collision et rayon suivent ce facteur, les proportions restent justes.
/// Les réglages qui ne suivent pas l'échelle tout seuls (portée du rayon, largeur de la ligne,
/// distances d'affichage de la caméra) sont recalculés ici à partir de leur valeur pour l'échelle 1.
/// A placer sur le XR Origin. L'échelle ne doit changer que pendant un écran noir (voir PlongeeSurface).
/// </summary>
[DefaultExecutionOrder(-50)]
public class EchelleJoueur : MonoBehaviour
{
    [Tooltip("Echelle au lancement (le joueur démarre sur le ponton).")]
    public float echelleDepart = 160f;

    [Header("Caméra")]
    public Camera cam;
    [Tooltip("Distance d'affichage lointaine maximale (m), quelle que soit l'échelle.")]
    public float farMax = 60000f;

    struct CurveBase { public CurveVisualController c; public float maxDist, resting, extRate, startOff, endOff; public float[] widths; }

    readonly List<(CurveInteractionCaster caster, float dist)> casters = new List<(CurveInteractionCaster, float)>();
    readonly List<CurveBase> curves = new List<CurveBase>();
    float baseNear, baseFar;
    bool captured;

    public float Echelle { get; private set; } = 1f;

    void Awake()
    {
        Capture();
        Appliquer(echelleDepart);
    }

    void Capture()
    {
        if (captured) return;
        captured = true;
        if (cam == null) cam = GetComponentInChildren<Camera>(true);
        if (cam != null) { baseNear = cam.nearClipPlane; baseFar = cam.farClipPlane; }
        foreach (var c in GetComponentsInChildren<CurveInteractionCaster>(true)) casters.Add((c, c.castDistance));
        foreach (var v in GetComponentsInChildren<CurveVisualController>(true))
        {
            var props = Props(v);
            var w = new float[props.Length * 2];
            for (int i = 0; i < props.Length; i++) { w[2 * i] = props[i].startWidth; w[2 * i + 1] = props[i].endWidth; }
            curves.Add(new CurveBase
            {
                c = v, maxDist = v.maxVisualCurveDistance, resting = v.restingVisualLineLength, extRate = v.extensionRate,
                startOff = v.curveStartOffset, endOff = v.curveEndOffset, widths = w
            });
        }
    }

    static LineProperties[] Props(CurveVisualController v) => new[]
    {
        v.noValidHitProperties, v.uiHitProperties, v.uiPressHitProperties, v.selectHitProperties, v.hoverHitProperties
    };

    /// <summary>Change la taille du joueur (à appeler écran noir).</summary>
    public void Appliquer(float echelle)
    {
        Capture();
        echelle = Mathf.Max(0.01f, echelle);
        Echelle = echelle;
        transform.localScale = Vector3.one * echelle;

        if (cam != null)
        {
            cam.nearClipPlane = baseNear * echelle;
            cam.farClipPlane = Mathf.Min(farMax, Mathf.Max(baseFar, baseFar * echelle));
        }
        foreach (var (caster, dist) in casters)
            if (caster != null) caster.castDistance = dist * echelle;
        foreach (var b in curves)
        {
            if (b.c == null) continue;
            b.c.maxVisualCurveDistance = b.maxDist * echelle;
            b.c.restingVisualLineLength = b.resting * echelle;
            b.c.extensionRate = b.extRate * echelle;
            b.c.curveStartOffset = b.startOff * echelle;
            b.c.curveEndOffset = b.endOff * echelle;
            var props = Props(b.c);
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i] == null) continue;
                props[i].startWidth = b.widths[2 * i] * echelle;
                props[i].endWidth = b.widths[2 * i + 1] * echelle;
            }
        }
        Physics.SyncTransforms();
    }
}
