using UnityEngine;

/// <summary>
/// Anime une surface d'eau dont l'animation est stockée en blend shapes (morph Alembic : chaque blend shape
/// est une "image" de la vague). Le script passe d'une forme à la suivante en fondu, en boucle.
/// A mettre sur PlaneShape_0 et PlaneShape_1 (ou sur un parent : tous les SkinnedMeshRenderer enfants sont animés).
/// Tourne en LateUpdate, donc il a le dernier mot même si un Animator touche aussi aux poids.
/// </summary>
public class WaveMorphLoop : MonoBehaviour
{
    [Tooltip("Nombre de blend shapes (images) parcourues par seconde.")]
    public float framesPerSecond = 4f;

    [Tooltip("Aller-retour (0..14..0) au lieu de reboucler 14 -> 0 : évite un saut si la séquence n'est pas cyclique.")]
    public bool pingPong = true;

    [Tooltip("Intensité de la vague (1 = forme d'origine).")]
    [Range(0f, 2f)] public float amplitude = 1f;

    [Tooltip("Décalage de départ en secondes (pour désynchroniser deux vagues).")]
    public float timeOffset = 0f;

    [Tooltip("Mouvement lissé : interpolation courbe (Catmull-Rom) entre les images et demi-tour en douceur " +
             "en mode aller-retour. Évite les saccades quand framesPerSecond est bas. Désactivé = comportement d'origine.")]
    public bool smoothInterpolation = false;

    SkinnedMeshRenderer[] renderers;
    float[] weights;

    void Awake()
    {
        renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var r in renderers)
            r.updateWhenOffscreen = true; // les bornes ne suivent pas les blend shapes : évite que la vague disparaisse
    }

    void LateUpdate()
    {
        float t = (Time.time + timeOffset) * framesPerSecond;
        foreach (var r in renderers)
        {
            var mesh = r.sharedMesh;
            if (mesh == null) continue;
            int count = mesh.blendShapeCount;
            if (count == 0) continue;

            if (smoothInterpolation && count > 1)
            {
                ApplySmooth(r, mesh, count, t);
                continue;
            }

            float pos;
            if (count == 1) pos = 0f;
            else if (pingPong) pos = Mathf.PingPong(t, count - 1);
            else pos = Mathf.Repeat(t, count);

            int a = Mathf.FloorToInt(pos) % count;
            int b = (a + 1) % count;
            float blend = pos - Mathf.Floor(pos);

            for (int s = 0; s < count; s++)
            {
                float max = mesh.GetBlendShapeFrameWeight(s, mesh.GetBlendShapeFrameCount(s) - 1);
                float w = 0f;
                if (s == a) w += 1f - blend;
                if (s == b) w += blend;
                r.SetBlendShapeWeight(s, w * max * amplitude);
            }
        }
    }

    // Interpolation Catmull-Rom sur 4 images voisines (vitesse continue d'une image à l'autre).
    // En aller-retour, la position suit un cosinus : ralentit en douceur avant chaque demi-tour.
    void ApplySmooth(SkinnedMeshRenderer r, Mesh mesh, int count, float t)
    {
        float pos;
        if (pingPong)
        {
            float span = count - 1;
            pos = span * 0.5f * (1f - Mathf.Cos(Mathf.PI * t / span));
        }
        else pos = Mathf.Repeat(t, count);

        int i1 = Mathf.FloorToInt(pos);
        float f = pos - i1;
        float f2 = f * f, f3 = f2 * f;
        float w0 = -0.5f * f3 + f2 - 0.5f * f;
        float w1 = 1.5f * f3 - 2.5f * f2 + 1f;
        float w2 = -1.5f * f3 + 2f * f2 + 0.5f * f;
        float w3 = 0.5f * f3 - 0.5f * f2;

        if (weights == null || weights.Length < count) weights = new float[count];
        System.Array.Clear(weights, 0, count);
        weights[Index(i1 - 1, count)] += w0;
        weights[Index(i1, count)] += w1;
        weights[Index(i1 + 1, count)] += w2;
        weights[Index(i1 + 2, count)] += w3;

        for (int s = 0; s < count; s++)
        {
            float max = mesh.GetBlendShapeFrameWeight(s, mesh.GetBlendShapeFrameCount(s) - 1);
            r.SetBlendShapeWeight(s, weights[s] * max * amplitude);
        }
    }

    int Index(int i, int count) => pingPong ? Mathf.Clamp(i, 0, count - 1) : ((i % count) + count) % count;
}
