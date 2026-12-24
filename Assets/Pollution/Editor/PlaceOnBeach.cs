using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Place my work on the beach).
/// 1. Makes the beach sand (PlaneShape_2) solid with a Mesh Collider (and gives that collider the sand mesh).
/// 2. Finds a flat, dry spot on the sand, close to the sea, INSIDE the dome (DomeBoundary),
///    otherwise DomeBoundary pulls the player back into the water at the first frame.
/// 3. Puts the "Gameplay" group (bins, trash spawner...) on that spot, bins touching the sand.
/// 4. Puts the "ship-wreck" next to the bins, on the sand.
/// 5. Puts the player (XR Origin) 3 m in front of the bins, looking at them.
/// Everything can be undone with Cmd + Z.
/// </summary>
public static class PlaceOnBeach
{
    const string SandName = "PlaneShape_2";
    const float PlayerDistance = 3f;   // metres between the bins and the player
    const float WreckDistance = 10f;   // metres between the bins and the ship-wreck

    // Dome of the teammate's DomeBoundary (read only, her script is not changed).
    static bool hasDome;
    static Vector3 domeCenter, domeLimit;

    [MenuItem("Tools/Ocean Explorer/Place my work on the beach")]
    static void Run()
    {
        // ---------- 1. Sand ----------
        GameObject sand = GameObject.Find(SandName);
        if (sand == null) { Debug.LogError("PlaceOnBeach: no object named " + SandName + " in the open scene."); return; }

        MeshCollider sandCollider = sand.GetComponent<MeshCollider>();
        if (sandCollider == null)
        {
            sandCollider = Undo.AddComponent<MeshCollider>(sand);
            Debug.Log("PlaceOnBeach: Mesh Collider added on " + SandName + " (the sand is solid now).");
        }
        // The sand has a Skinned Mesh Renderer (no Mesh Filter), so Unity cannot fill the collider's mesh alone.
        if (sandCollider.sharedMesh == null && sand.TryGetComponent(out SkinnedMeshRenderer skinned))
        {
            Undo.RecordObject(sandCollider, "Give the sand collider its mesh");
            sandCollider.sharedMesh = skinned.sharedMesh;
            Debug.Log("PlaceOnBeach: the sand Mesh Collider now uses the mesh " + skinned.sharedMesh.name + ".");
        }
        if (sandCollider.sharedMesh == null) { Debug.LogError("PlaceOnBeach: the Mesh Collider of " + SandName + " has no mesh."); return; }
        Physics.SyncTransforms();

        // Dome limits: the spot must stay inside, or DomeBoundary moves the player at the first frame.
        DomeBoundary dome = Object.FindAnyObjectByType<DomeBoundary>();
        hasDome = dome != null;
        if (hasDome)
        {
            domeCenter = dome.center;
            domeLimit = dome.semiAxes * (1f - dome.margin) * 0.95f;   // 5 % extra safety
        }

        // Water level: the sea surfaces of the scene.
        float waterY = float.NegativeInfinity;
        foreach (string n in new[] { "PlaneShape_0", "PlaneShape_1" })
        {
            GameObject w = GameObject.Find(n);
            if (w != null && w.TryGetComponent(out Renderer r)) waterY = Mathf.Max(waterY, r.bounds.center.y);
        }

        // ---------- 2. Find a flat dry spot near the sea ----------
        Bounds b = sandCollider.bounds;
        Vector3[] dirs =
        {
            Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
            new Vector3(1, 0, 1).normalized, new Vector3(-1, 0, 1).normalized,
            new Vector3(1, 0, -1).normalized, new Vector3(-1, 0, -1).normalized
        };

        bool found = false;
        Vector3 binsSpot = Vector3.zero, playerSpot = Vector3.zero;
        float bestY = float.MaxValue;
        const int N = 80;
        for (int i = 0; i < N; i++)
        for (int j = 0; j < N; j++)
        {
            float x = Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / N);
            float z = Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / N);
            if (!Ground(sandCollider, b, x, z, waterY, out Vector3 p)) continue;
            if (p.y >= bestY) continue;                       // keep the lowest dry spot = closest to the sea
            if (!Flat(sandCollider, b, p, waterY, 1.5f)) continue;   // room for the 3 bins

            foreach (Vector3 d in dirs)
            {
                Vector3 q = p + d * PlayerDistance;
                if (Ground(sandCollider, b, q.x, q.z, waterY, out Vector3 pq) && Mathf.Abs(pq.y - p.y) < 0.6f)
                {
                    found = true; bestY = p.y; binsSpot = p; playerSpot = pq;
                    break;
                }
            }
        }
        if (!found) { Debug.LogError("PlaceOnBeach: no flat dry spot found on " + SandName + " inside the dome."); return; }

        // ---------- 3. Gameplay on the spot ----------
        GameObject gameplay = GameObject.Find("Gameplay");
        if (gameplay == null) { Debug.LogError("PlaceOnBeach: no object named Gameplay in the scene."); return; }

        Bounds bins = default; bool anyBin = false;
        foreach (Renderer r in gameplay.GetComponentsInChildren<Renderer>())
        {
            if (!r.transform.name.StartsWith("Bin")) continue;
            if (!anyBin) { bins = r.bounds; anyBin = true; } else bins.Encapsulate(r.bounds);
        }
        if (!anyBin) { Debug.LogError("PlaceOnBeach: no bins found inside Gameplay."); return; }

        Undo.RecordObject(gameplay.transform, "Place Gameplay on beach");
        Vector3 move = new Vector3(binsSpot.x - bins.center.x, binsSpot.y - bins.min.y, binsSpot.z - bins.center.z);
        gameplay.transform.position += move;

        // Invisible safety floor (if there is one) right under the bins.
        GameObject floor = GameObject.Find("SafetyFloor");
        if (floor != null)
        {
            Undo.RecordObject(floor.transform, "Place SafetyFloor");
            floor.transform.position = binsSpot + Vector3.down * 0.02f;
        }

        // ---------- 4. Ship-wreck next to the bins ----------
        GameObject wreck = GameObject.Find("ship-wreck");
        if (wreck != null)
        {
            Vector3 side = Vector3.Cross(Vector3.up, playerSpot - binsSpot).normalized;   // to the side of the bins
            bool placed = false;
            foreach (Vector3 dir in new[] { side, -side })
            {
                Vector3 w = binsSpot + dir * WreckDistance;
                if (!Ground(sandCollider, b, w.x, w.z, waterY, out Vector3 wg)) continue;
                Bounds wb = default; bool any = false;
                foreach (Renderer r in wreck.GetComponentsInChildren<Renderer>(true))
                {
                    if (!any) { wb = r.bounds; any = true; } else wb.Encapsulate(r.bounds);
                }
                Undo.RecordObject(wreck.transform, "Place ship-wreck on beach");
                Vector3 offset = any ? new Vector3(wb.center.x, wb.min.y, wb.center.z) - wreck.transform.position : Vector3.zero;
                wreck.transform.position = wg - offset;
                placed = true;
                break;
            }
            if (!placed) Debug.LogWarning("PlaceOnBeach: no dry sand next to the bins for the ship-wreck, it was not moved.");
        }
        else Debug.LogWarning("PlaceOnBeach: no object named ship-wreck in the scene.");

        // ---------- 5. Player in front of the bins ----------
        Transform player = FindPlayer(gameplay.transform);
        if (player != null)
        {
            Undo.RecordObject(player, "Place player on beach");
            player.position = playerSpot + Vector3.up * 0.05f;
            Vector3 look = binsSpot - playerSpot; look.y = 0;
            if (look.sqrMagnitude > 0.001f) player.rotation = Quaternion.LookRotation(look);
        }
        else Debug.LogWarning("PlaceOnBeach: no XR Origin found, the player was not moved.");

        Selection.activeGameObject = gameplay;
        if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.FrameSelected();

        Debug.Log($"PlaceOnBeach: done. Bins at {binsSpot}, player at {playerSpot}. Water level {waterY}. Undo with Cmd + Z.");
    }

    /// <summary>Point of the sand under (x, z), only if it is dry and not steep.</summary>
    static bool Ground(MeshCollider sand, Bounds b, float x, float z, float waterY, out Vector3 point)
    {
        point = default;
        Ray ray = new Ray(new Vector3(x, b.max.y + 10f, z), Vector3.down);
        if (!sand.Raycast(ray, out RaycastHit hit, b.size.y + 20f)) return false;
        if (hit.normal.y < 0.9f) return false;              // too steep
        if (hit.point.y < waterY + 0.5f) return false;      // under or too close to the water
        if (!InsideDome(hit.point)) return false;            // DomeBoundary would pull the player away
        point = hit.point;
        return true;
    }

    /// <summary>True if p is inside the dome ellipsoid of DomeBoundary (always true without a dome).</summary>
    static bool InsideDome(Vector3 p)
    {
        if (!hasDome) return true;
        Vector3 d = p - domeCenter;
        float k = (d.x / domeLimit.x) * (d.x / domeLimit.x) + (d.y / domeLimit.y) * (d.y / domeLimit.y)
                + (d.z / domeLimit.z) * (d.z / domeLimit.z);
        return k <= 1f;
    }

    /// <summary>True if the sand is dry and flat all around p within the radius.</summary>
    static bool Flat(MeshCollider sand, Bounds b, Vector3 p, float waterY, float radius)
    {
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.PI / 4f;
            Vector3 q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
            if (!Ground(sand, b, q.x, q.z, waterY, out Vector3 g)) return false;
            if (Mathf.Abs(g.y - p.y) > 0.3f) return false;
        }
        return true;
    }

    /// <summary>The XR Origin to use: the one outside Gameplay if there is one (the teammate's rig).</summary>
    static Transform FindPlayer(Transform gameplay)
    {
        Transform inside = null, outside = null; int count = 0;
        foreach (Transform t in Object.FindObjectsByType<Transform>())
        {
            if (!t.name.StartsWith("XR Origin")) continue;
            count++;
            if (t.IsChildOf(gameplay)) inside = t; else outside = t;
        }
        if (count > 1) Debug.LogWarning("PlaceOnBeach: " + count + " XR Origins in the scene. Keep only one (delete the one inside Gameplay).");
        return outside != null ? outside : inside;
    }
}
