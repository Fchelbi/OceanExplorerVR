using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Walk ↔ swim. The player's HEAD (camera) decides:
///   - head goes under the water surface (Water Y)           → SWIM: no gravity, move where you look (up/down too), slower;
///   - head above the water and the water is shallow (< Stand Depth) → WALK again (you can stand on the sand).
/// While swimming in deep water the head cannot go higher than the surface (+ Surface Limit): you float at the top.
/// VR (XR Interaction Simulator or headset): the Continuous Move Provider gets "Enable Fly" (it then moves along the
///   head direction, up and down too) and a lower Move Speed; the Gravity Provider is paused.
/// Desktop mode: DesktopControls reads SwimMode.Swimming (arrows move along the camera, no gravity).
/// Other scripts listen to Underwater (UnderwaterFX: fog, sounds, bubbles, first-dive voice).
/// </summary>
[DefaultExecutionOrder(50)]
public class SwimMode : MonoBehaviour
{
    [Tooltip("Height of the sea surface (the water plane).")]
    public float waterY = -1f;
    [Tooltip("Swim speed compared to the walk speed.")]
    [Range(0.2f, 1f)] public float swimSpeedFactor = 0.55f;
    [Tooltip("Back to walking when the water is less deep than this (metres): you can stand.")]
    public float standDepth = 1.3f;
    [Tooltip("While swimming in deep water, the head stays at most this high above the surface (metres).")]
    public float surfaceLimit = 0.1f;

    /// <summary>True while the player swims (no gravity, moves where he looks).</summary>
    public static bool Swimming { get; private set; }
    /// <summary>True while the camera is under the water surface.</summary>
    public static bool Underwater { get; private set; }
    /// <summary>The water height of the active SwimMode (-1 if none).</summary>
    public static float WaterY { get; private set; } = -1f;
    public static event System.Action<bool> SwimChanged;
    public static event System.Action<bool> UnderwaterChanged;

    ContinuousMoveProvider[] moves;
    float[] walkSpeeds;
    GravityProvider gravity;
    bool gravityWas = true;
    Terrain terrain;

    void Start()
    {
        WaterY = waterY;
        terrain = Terrain.activeTerrain;
        moves = FindObjectsByType<ContinuousMoveProvider>(FindObjectsInactive.Include);
        walkSpeeds = new float[moves.Length];
        for (int i = 0; i < moves.Length; i++) walkSpeeds[i] = moves[i].moveSpeed;
        gravity = FindAnyObjectByType<GravityProvider>(FindObjectsInactive.Include);
        if (gravity != null) gravityWas = gravity.useGravity;
    }

    void Update()
    {
        Transform head = PlayerRig.Head;
        if (head == null) return;
        float y = head.position.y;

        bool under = y < waterY;
        if (under != Underwater)
        {
            Underwater = under;
            UnderwaterChanged?.Invoke(under);
        }

        if (!Swimming && y < waterY - 0.05f) SetSwim(true);
        else if (Swimming && y > waterY && Depth(head.position) < standDepth) SetSwim(false);
    }

    void LateUpdate()
    {
        if (!Swimming) return;
        Transform head = PlayerRig.Head;
        float excess = head != null ? head.position.y - (waterY + surfaceLimit) : 0f;
        if (excess > 0f) PlayerRig.Move(Vector3.down * excess);       // float at the surface, not above it
    }

    /// <summary>Water depth under this point (0 on the sand).</summary>
    public float Depth(Vector3 p)
    {
        if (terrain == null) return 10f;
        return Mathf.Max(0f, waterY - (terrain.SampleHeight(p) + terrain.transform.position.y));
    }

    void SetSwim(bool on)
    {
        Swimming = on;
        for (int i = 0; i < moves.Length; i++)
        {
            if (moves[i] == null) continue;
            moves[i].enableFly = on;
            moves[i].moveSpeed = on ? walkSpeeds[i] * swimSpeedFactor : walkSpeeds[i];
        }
        if (gravity != null) gravity.useGravity = on ? false : gravityWas;
        SwimChanged?.Invoke(on);
        Debug.Log(on ? "SwimMode: SWIM (no gravity, move where you look)." : "SwimMode: WALK.");
    }

    void OnDisable()
    {
        if (Swimming) SetSwim(false);
        if (Underwater) { Underwater = false; UnderwaterChanged?.Invoke(false); }
    }
}
