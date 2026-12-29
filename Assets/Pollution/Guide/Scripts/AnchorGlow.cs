using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// A teleport anchor (glowing circle made in Blender): it "breathes" slowly so the player notices it,
/// and grows a bit when the teleport ray points at it (XR Teleportation Anchor hovered).
/// The chevron on the circle shows where the player will look after the teleport.
/// </summary>
[RequireComponent(typeof(TeleportationAnchor))]
public class AnchorGlow : MonoBehaviour
{
    public Transform pad;
    public float pulseSpeed = 2f;
    [Range(0f, 0.3f)] public float pulse = 0.06f;
    public float hoverScale = 1.2f;

    TeleportationAnchor anchor;
    Vector3 baseScale;
    float hover;

    void Awake()
    {
        anchor = GetComponent<TeleportationAnchor>();
        if (pad != null) baseScale = pad.localScale;
    }

    void Update()
    {
        if (pad == null) return;
        hover = Mathf.MoveTowards(hover, anchor.isHovered ? 1f : 0f, Time.deltaTime * 6f);
        float k = 1f + Mathf.Sin(Time.time * pulseSpeed * Mathf.PI) * pulse;
        pad.localScale = baseScale * k * Mathf.Lerp(1f, hoverScale, hover);
    }
}
