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

    SkinnedMeshRenderer[] renderers;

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
}
