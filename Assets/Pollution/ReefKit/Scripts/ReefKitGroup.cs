using UnityEngine;

/// <summary>
/// The root of the Reef Kit in a scene. Change "Kit Scale" to resize EVERYTHING (corals, beach details,
/// fish paths, turtle circle, crab walk): for my teammate's underwater world, which is about 60x bigger, use 60.
/// All Reef Kit scripts work in local space, so they follow this scale.
/// </summary>
[ExecuteAlways]
public class ReefKitGroup : MonoBehaviour
{
    [Min(0.01f)] public float kitScale = 1f;

    void OnValidate() => transform.localScale = Vector3.one * kitScale;
}
