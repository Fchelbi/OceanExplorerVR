using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// The red button of the dive station glows on and off ("press me!").
/// When a hand or ray points at the station (XR Simple Interactable hovered) it glows faster and stronger.
/// Pressing it is handled by DiveButton (on the same object as the XR Simple Interactable).
/// </summary>
public class ButtonPulse : MonoBehaviour
{
    public Renderer button;
    public Color glowColor = new Color(1f, 0.1f, 0.08f);
    public float speed = 3f;

    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    Material mat;
    XRSimpleInteractable interactable;

    void Start()
    {
        if (button == null) { enabled = false; return; }
        mat = button.material;                     // a copy for this button only
        mat.EnableKeyword("_EMISSION");
        interactable = GetComponentInParent<XRSimpleInteractable>();
    }

    void Update()
    {
        bool hovered = interactable != null && interactable.isHovered;
        float s = hovered ? speed * 3f : speed;
        float k = 0.5f + 0.5f * Mathf.Sin(Time.time * s);
        mat.SetColor(EmissionColor, glowColor * (hovered ? 1f + k : 0.2f + 0.8f * k));
    }

    void OnDestroy()
    {
        if (mat != null) Destroy(mat);
    }
}
