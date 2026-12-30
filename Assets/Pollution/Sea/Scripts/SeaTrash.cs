using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// The trash in the SEA (placed by Tools > Ocean Explorer > Sea 1), in 3 zones:
///   Shore = floating in the shallow water near the beach   → counted with the beach (step 1)
///   Reef  = lying on the sea floor near the reef            → counted with the beach (step 1, swim to get it)
///   Sea   = floating far out, around the boat stop          → step 2 "Nettoie la mer" (boat ride)
/// A piece is "done" when it was sorted (destroyed) or put in a boat bin (socket).
/// ReefHealth counts every trash of the scene by its tag, so the sea trash also changes the reef % and the beach colors.
/// </summary>
public class SeaTrash : MonoBehaviour
{
    public enum Zone { Shore, Reef, Sea }

    public GameObject[] shore = new GameObject[0];
    public GameObject[] reef = new GameObject[0];
    public GameObject[] sea = new GameObject[0];

    public static SeaTrash Instance { get; private set; }

    void OnEnable() => Instance = this;
    void OnDisable() { if (Instance == this) Instance = null; }

    public GameObject[] Items(Zone zone) => zone == Zone.Shore ? shore : zone == Zone.Reef ? reef : sea;

    public int Total(Zone zone) => Items(zone).Length;

    public int Remaining(Zone zone)
    {
        int n = 0;
        foreach (GameObject g in Items(zone)) if (!IsDone(g)) n++;
        return n;
    }

    /// <summary>The trash of these zones that is not done yet.</summary>
    public List<GameObject> Left(params Zone[] zones)
    {
        var list = new List<GameObject>();
        foreach (Zone z in zones)
            foreach (GameObject g in Items(z)) if (!IsDone(g)) list.Add(g);
        return list;
    }

    /// <summary>Sorted (destroyed) or stored in a boat bin (socket).</summary>
    public static bool IsDone(GameObject g)
    {
        return g == null
            || (g.TryGetComponent(out XRGrabInteractable grab) && grab.isSelected && grab.firstInteractorSelecting is XRSocketInteractor);
    }

    // ---- Shortcuts for the guided path (0 if there is no sea trash in the scene) ----
    public static int TotalOf(Zone zone) => Instance != null ? Instance.Total(zone) : 0;
    public static int RemainingOf(Zone zone) => Instance != null ? Instance.Remaining(zone) : 0;
}
