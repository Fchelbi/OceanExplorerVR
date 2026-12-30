using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
#endif

/// <summary>
/// Quick test keys, ONLY in the Unity Editor (the whole code is inside #if UNITY_EDITOR: a build has an empty script).
///   F1 = sort ALL the trash (beach, shore, reef, sea) in the right bins (as good sorts: score, sounds, reef % go up)
///   F2 = fill the 3 boat bins (sockets) with trash of the right type
///   F3 = show the dive station (fills the boat if needed) and teleport the player in front of the Dive button
///   F4 = restart the scene
///   F5 = put the player in the rowing boat and start the boat ride
///   F6 = collect all the sea trash (sorted in the crate of the boat): the boat goes back to the wreck
/// On a Mac keyboard, press fn + F1 ... fn + F4. The keys are written at the bottom left of the Game view.
/// </summary>
public class TestKeys : MonoBehaviour
{
#if UNITY_EDITOR
    [Tooltip("Seconds between two automatic sorts (F1), so sounds and sparkles do not all play at once.")]
    public float sortInterval = 0.2f;
    [Tooltip("Distance between the player and the Dive button after F3 (metres).")]
    public float diveDistance = 1.0f;

    static readonly string[] Types = { "Plastic", "Glass", "Metal" };
    string message = "";
    float messageUntil;
    bool sorting;
    GUIStyle style;
    SwimMode swim;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f1Key.wasPressedThisFrame && !sorting) StartCoroutine(SortAllTrash());
        if (kb.f2Key.wasPressedThisFrame) FillBoatBins();
        if (kb.f3Key.wasPressedThisFrame) StartCoroutine(GoToDiveButton());
        if (kb.f4Key.wasPressedThisFrame) Restart();
        if (kb.f5Key.wasPressedThisFrame) StartBoatRide();
        if (kb.f6Key.wasPressedThisFrame && !sorting) StartCoroutine(SortList(SeaList(SeaTrash.Zone.Sea), "F6 : déchets de la mer ramassés"));
    }

    // ---------------- F1 ----------------
    IEnumerator SortAllTrash()
    {
        var list = new List<GameObject>();
        var spawner = FindAnyObjectByType<TrashSpawner>();
        if (spawner != null) foreach (GameObject t in spawner.Spawned) if (t != null) list.Add(t);
        list.AddRange(SeaList(SeaTrash.Zone.Shore, SeaTrash.Zone.Reef, SeaTrash.Zone.Sea));
        yield return SortList(list, "F1 : plage, rivage, récif et mer nettoyés");
    }

    static List<GameObject> SeaList(params SeaTrash.Zone[] zones) =>
        SeaTrash.Instance != null ? SeaTrash.Instance.Left(zones) : new List<GameObject>();

    /// <summary>Sorts each piece in the NEAREST bin of its color (beach bin or boat crate), one every Sort Interval.</summary>
    IEnumerator SortList(List<GameObject> list, string done)
    {
        var bins = FindObjectsByType<SortingBin>(FindObjectsInactive.Exclude);
        if (bins.Length == 0) { Say("Pas de poubelles dans la scène."); yield break; }
        sorting = true;
        int n = 0;
        foreach (GameObject trash in list)
        {
            if (trash == null) continue;                                    // sorted by hand meanwhile
            SortingBin best = null;
            float bestD = float.MaxValue;
            foreach (SortingBin bin in bins)
            {
                if (bin == null || bin.AcceptedTag != trash.tag) continue;
                float d = (bin.transform.position - trash.transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = bin; }
            }
            if (best != null) { best.SortNow(trash); n++; }
            yield return new WaitForSeconds(sortInterval);
        }
        sorting = false;
        Say($"{done} ({n}).");
    }

    // ---------------- F5 ----------------
    void StartBoatRide()
    {
        BoatRide boat = BoatRide.Instance;
        if (boat == null) { Say("F5 : pas de barque (Tools > Ocean Explorer > Sea 3)."); return; }
        if (!boat.PlayerAboard && boat.seat != null) PlayerRig.Teleport(boat.seat.position, boat.transform.forward);
        boat.StartRide();
        Say("F5 : balade en barque.");
    }

    // ---------------- F2 ----------------
    int FillBoatBins()
    {
        var spawner = FindAnyObjectByType<TrashSpawner>();
        var beach = new HashSet<GameObject>();
        if (spawner != null) foreach (GameObject t in spawner.Spawned) if (t != null) beach.Add(t);
        foreach (GameObject t in SeaList(SeaTrash.Zone.Shore, SeaTrash.Zone.Reef, SeaTrash.Zone.Sea)) beach.Add(t);   // keep them for their steps
        int filled = 0;
        foreach (XRSocketInteractor socket in FindObjectsByType<XRSocketInteractor>(FindObjectsInactive.Exclude))
        {
            string type = System.Array.Find(Types, t => socket.name == "Socket_" + t);
            if (type == null || socket.hasSelection) continue;
            XRGrabInteractable trash = FreeTrash(type, beach, false) ?? FreeTrash(type, beach, true) ?? NewTrash(type, spawner, socket);
            if (trash == null || socket.interactionManager == null) continue;
            trash.transform.position = socket.attachTransform != null ? socket.attachTransform.position : socket.transform.position;
            socket.interactionManager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)trash);
            filled++;
        }
        Say(filled > 0 ? $"F2 : {filled} poubelle(s) du bateau remplie(s)." : "F2 : les poubelles du bateau sont déjà pleines.");
        return filled;
    }

    /// <summary>A piece of trash of this type that nobody holds: boat trash first, beach trash only if allowed.</summary>
    static XRGrabInteractable FreeTrash(string type, HashSet<GameObject> beach, bool allowBeach)
    {
        foreach (GameObject g in GameObject.FindGameObjectsWithTag(type))
        {
            if (!allowBeach && beach.Contains(g)) continue;
            if (g.TryGetComponent(out XRGrabInteractable grab) && !grab.isSelected && !DesktopControls.IsCarried(g)) return grab;
        }
        return null;
    }

    static XRGrabInteractable NewTrash(string type, TrashSpawner spawner, XRSocketInteractor socket)
    {
        if (spawner == null) return null;
        foreach (GameObject prefab in spawner.Prefabs)
            if (prefab != null && prefab.CompareTag(type))
                return Instantiate(prefab, socket.transform.position, Quaternion.identity).GetComponent<XRGrabInteractable>();
        return null;
    }

    // ---------------- F3 ----------------
    IEnumerator GoToDiveButton()
    {
        var button = FindAnyObjectByType<DiveButton>(FindObjectsInactive.Include);
        if (button == null) { Say("F3 : pas de DiveButton dans la scène."); yield break; }
        if (!button.gameObject.activeInHierarchy)
        {
            FillBoatBins();                                                 // AssemblyStatus then shows the dive station
            for (int i = 0; i < 10 && !button.gameObject.activeInHierarchy; i++) yield return null;
        }
        if (!button.gameObject.activeInHierarchy) { Say("F3 : le bouton Plonger est encore caché (boat bins ?)."); yield break; }

        Transform cam = PlayerRig.Head;
        if (cam == null) yield break;
        Vector3 b = button.transform.position;

        // Stand on the deck side of the button (toward the boat teleport zone), else on the player's side.
        Transform zone = null;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude)) if (t.name == "ZoneTeleport_Boat") { zone = t; break; }
        Vector3 from = zone != null && zone.TryGetComponent(out Collider zc) ? zc.bounds.center : cam.position;
        Vector3 dir = from - b; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = -button.transform.forward;
        dir.Normalize();
        Vector3 stand = b + dir * diveDistance;
        float ground = PlayerRig.Origin.transform.position.y;
        if (Physics.Raycast(stand + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore)) ground = hit.point.y;
        PlayerRig.Teleport(new Vector3(stand.x, ground, stand.z), -dir);                // looking at the button
        Say("F3 : devant le bouton Plonger.");
    }

    // ---------------- F4 ----------------
    static void Restart()
    {
        // Works even if the scene is not in the Build Settings (Editor only).
        string path = SceneManager.GetActiveScene().path;
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
    }

    // ---------------- Display ----------------
    void Say(string text)
    {
        message = text;
        messageUntil = Time.time + 3f;
        Debug.Log("TestKeys: " + text);
    }

    void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.box) { fontSize = 12, alignment = TextAnchor.UpperLeft, richText = true };
            style.padding = new RectOffset(8, 8, 6, 6);
        }
        string keys = "<b><color=#FF9966>TEST (éditeur)</color></b>   fn + …\n" +
                      "F1 : tout nettoyer (plage + mer)\nF2 : remplir le bateau\nF3 : aller au bouton Plonger\nF4 : recommencer\n" +
                      "F5 : balade en barque\nF6 : ramasser les déchets de la mer";
        Transform head = PlayerRig.Head;
        if (head != null)
        {
            if (swim == null) swim = FindAnyObjectByType<SwimMode>();
            string mode = SwimMode.Swimming ? "<color=#66CCFF>NAGE</color>" : "MARCHE";
            keys += $"\nMode : {mode} · tête y = {head.position.y:F2}" +
                    (swim != null ? $" · eau {swim.Depth(head.position):F1} m" : "") +
                    (BoatRide.Instance != null ? $"\nBarque : {BoatRide.Instance.Current}{(BoatRide.Instance.PlayerAboard ? " (à bord)" : "")}" : "");
        }
        bool msg = Time.time < messageUntil;
        if (msg) keys += $"\n<color=#66FF88>{message}</color>";
        float h = style.CalcHeight(new GUIContent(keys), 300) + 4;
        GUI.Box(new Rect(10, Screen.height - h - 10, 300, h), keys, style);
    }
#endif
}
