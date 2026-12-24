using UnityEngine;

/// <summary>
/// "Look at your watch": the wrist panel is almost invisible, and becomes clear only when
///   1. you look toward it (the angle between your view and the panel is small), and
///   2. the panel faces you (you turned your wrist toward your eyes).
/// It changes the alpha (transparency) of a Canvas Group smoothly, so it does not cover your view.
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class WristPanelVisibility : MonoBehaviour
{
    [Tooltip("Max angle (degrees) between your view and the panel to show it.")]
    public float lookAngle = 25f;
    [Range(0f, 1f)] public float hiddenAlpha = 0.08f;
    [Tooltip("Speed of the fade in / fade out.")]
    public float fadeSpeed = 6f;

    CanvasGroup group;
    Transform head;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.alpha = hiddenAlpha;
        group.interactable = false;
        group.blocksRaycasts = false;
    }

    void LateUpdate()
    {
        if (head == null) { if (Camera.main == null) return; head = Camera.main.transform; }

        Vector3 toPanel = (transform.position - head.position).normalized;
        bool looking = Vector3.Angle(head.forward, toPanel) < lookAngle;
        bool facing = Vector3.Dot(transform.forward, toPanel) > 0.2f;   // its readable side is toward the eyes
        float target = looking && facing ? 1f : hiddenAlpha;
        group.alpha = Mathf.MoveTowards(group.alpha, target, fadeSpeed * Time.deltaTime);
    }
}
