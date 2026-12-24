using UnityEngine;

/// <summary>
/// Garde le joueur dans le décor au-dessus de l'eau : à l'intérieur d'une ellipse horizontale
/// (le bord du ciel, réduit d'une marge) et sous une hauteur maximale. Sous l'eau, DomeBoundary s'en charge.
/// A placer sur le XR Origin. S'exécute après les déplacements de l'image (comme DomeBoundary).
/// </summary>
[DefaultExecutionOrder(10001)]
public class ZoneJoueur : MonoBehaviour
{
    [Tooltip("Centre horizontal de la zone (x, z monde).")]
    public Vector2 centre = new Vector2(-56f, -72f);
    [Tooltip("Demi-axes horizontaux de la zone (x, z), en mètres monde.")]
    public Vector2 demiAxes = new Vector2(9316f * 0.95f, 9293f * 0.95f);
    [Tooltip("La limite horizontale ne s'applique qu'au-dessus de cette hauteur (surface de l'eau).")]
    public float hauteurEau = 6000f;
    [Tooltip("Hauteur maximale de l'origine du joueur (m monde).")]
    public float hauteurMax = 12000f;

    void LateUpdate()
    {
        Vector3 p = transform.position;
        bool changed = false;
        if (p.y > hauteurMax) { p.y = hauteurMax; changed = true; }
        if (p.y > hauteurEau && demiAxes.x > 0f && demiAxes.y > 0f)
        {
            float dx = (p.x - centre.x) / demiAxes.x, dz = (p.z - centre.y) / demiAxes.y;
            float k = dx * dx + dz * dz;
            if (k > 1f)
            {
                float s = 1f / Mathf.Sqrt(k);
                p.x = centre.x + (p.x - centre.x) * s;
                p.z = centre.y + (p.z - centre.y) * s;
                changed = true;
            }
        }
        if (!changed) return;
        transform.position = p;
        Physics.SyncTransforms();
    }
}
