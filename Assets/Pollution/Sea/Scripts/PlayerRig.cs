using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Moves the player (the XR Origin) from code: carried by the boat, kept under the surface while swimming,
/// teleported by the test keys. Works in VR (simulator / headset) and in the desktop mode.
/// The Character Controller is switched off during the move, so it does not undo it.
/// </summary>
public static class PlayerRig
{
    static XROrigin origin;
    static DesktopControls desktop;

    public static XROrigin Origin
    {
        get
        {
            if (origin == null) origin = Object.FindAnyObjectByType<XROrigin>();
            return origin;
        }
    }

    public static Transform Head => Origin != null && Origin.Camera != null ? Origin.Camera.transform : null;

    /// <summary>Moves the rig by delta (world metres).</summary>
    public static void Move(Vector3 delta)
    {
        if (Origin == null || delta == Vector3.zero) return;
        Transform t = Origin.transform;
        var body = t.GetComponent<CharacterController>();
        bool on = body != null && body.enabled;
        if (on) body.enabled = false;
        t.position += delta;
        if (on) body.enabled = true;
    }

    /// <summary>Turns the rig around a vertical axis through pivot (the desktop mouse look follows).</summary>
    public static void Turn(float degrees, Vector3 pivot)
    {
        if (Origin == null || Mathf.Abs(degrees) < 1e-4f) return;
        Transform t = Origin.transform;
        var body = t.GetComponent<CharacterController>();
        bool on = body != null && body.enabled;
        if (on) body.enabled = false;
        t.RotateAround(pivot, Vector3.up, degrees);
        if (on) body.enabled = true;
        if (desktop == null) desktop = Object.FindAnyObjectByType<DesktopControls>();
        if (desktop != null) desktop.AddYaw(degrees);
    }

    /// <summary>Puts the player's FEET at `feet`, the head above it, looking along `look` (flat).</summary>
    public static void Teleport(Vector3 feet, Vector3 look)
    {
        Transform head = Head;
        if (head == null) return;
        look.y = 0f;
        if (look.sqrMagnitude > 1e-4f)
        {
            Vector3 now = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            Turn(Vector3.SignedAngle(now, look, Vector3.up), head.position);
        }
        Vector3 offset = feet - head.position;
        offset.y = feet.y - Origin.transform.position.y;
        Move(offset);
        if (desktop == null) desktop = Object.FindAnyObjectByType<DesktopControls>();
        if (desktop != null) desktop.SyncLook();
    }
}
