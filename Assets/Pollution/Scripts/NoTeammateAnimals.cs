using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the teammate's animals out of my scenes (Pollution_Demo), without changing her scripts.
///
/// Why: her swarm scripts (BarracudaSwarm, DolphinPod, ...) use [RuntimeInitializeOnLoadMethod(AfterSceneLoad)]:
/// when Play starts, each one does "if there is no DolphinPod in the scene, create one", and that manager
/// creates the animals in its Start().
///
/// How: this script runs at the same moment (AfterSceneLoad), before any Start(). Unity does not say in which
/// order these methods run, so it covers both cases:
/// 1. Her managers were already created  -> switch them off now (SetActive(false)): their Start never runs.
/// 2. Her managers are not created yet    -> add a DISABLED placeholder of each of her scripts. Her code finds
///    it ("there is already a DolphinPod") and creates nothing. A disabled script never runs Start or Update.
/// Nothing to place in the scene: it works by itself.
/// </summary>
public static class NoTeammateAnimals
{
    // Scenes where her animals must NOT appear.
    static readonly string[] BlockedScenes = { "Pollution_Demo" };

    // Her scripts that create animals (by class name, so my code still compiles if one is missing).
    static readonly string[] AnimalScripts =
    {
        "BarracudaSwarm", "BioluminescentFishSwarm", "DolphinPod", "LeviathanSwarm", "OctopusSwarm",
        "SeahorseSwarm", "JellyfishSwarm", "SharkSpread", "SeaTurtleManager", "AlligatorWalk"
    };

    const string HolderName = "NoTeammateAnimals (disabled placeholders)";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void OnPlayStart()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;   // also for later scene changes (LoadScene)
        SceneManager.sceneLoaded += OnSceneLoaded;
        Block(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Block(scene);

    static void Block(Scene scene)
    {
        if (Array.IndexOf(BlockedScenes, scene.name) < 0) return;   // not one of my scenes

        var switchedOff = new List<string>();
        var placeholders = new List<string>();
        GameObject holder = null;

        foreach (string name in AnimalScripts)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            if (type == null) continue;                               // script not in this project

            // Case 1: her managers already exist -> off before their Start().
            bool found = false;
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include))
            {
                var script = (MonoBehaviour)o;
                found = true;
                if (script.gameObject.name == HolderName) continue;   // my own placeholder (from an earlier call)
                if (!script.gameObject.activeSelf) continue;
                script.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(script.gameObject);
                switchedOff.Add(name);
            }

            // Case 2: no manager yet -> a disabled placeholder, so her code thinks one exists.
            if (!found)
            {
                if (holder == null)
                {
                    holder = new GameObject(HolderName);
                    SceneManager.MoveGameObjectToScene(holder, scene);
                }
                var placeholder = (MonoBehaviour)holder.AddComponent(type);
                placeholder.enabled = false;                          // never runs Start / Update
                placeholders.Add(name);
            }
        }

        Debug.Log($"NoTeammateAnimals ({scene.name}): switched off [{string.Join(", ", switchedOff)}], " +
                  $"placeholders [{string.Join(", ", placeholders)}]. No animals of the teammate in this scene.");
    }
}
