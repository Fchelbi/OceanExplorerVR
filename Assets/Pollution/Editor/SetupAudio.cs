using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor tool (menu Tools > Ocean Explorer > Set up audio). For the Pollution_Demo scene.
/// Creates a "PollutionAudio" group with:
///   - Ambient_Waves    : 3D looping sea waves, on the shore between the bins and the ship-wreck;
///   - Ambient_Seagulls : 3D looping seagulls, 8 m above the bins;
///   - GameAudio        : the PollutionAudio script + 2 sources (effects, voice), all clips connected.
/// Run it again to rebuild the group. Undo with Cmd + Z.
/// </summary>
public static class SetupAudio
{
    const string Root = "PollutionAudio";
    const string Folder = "Assets/Pollution/Audio/";

    [MenuItem("Tools/Ocean Explorer/Set up audio")]
    static void Run()
    {
        GameObject gameplay = GameObject.Find("Gameplay");
        GameObject wreck = GameObject.Find("ship-wreck");
        if (gameplay == null || wreck == null) { Debug.LogError("SetupAudio: Gameplay or ship-wreck not found. Open Pollution_Demo."); return; }

        Undo.SetCurrentGroupName("Set up audio");
        GameObject old = GameObject.Find(Root);
        if (old != null) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(Root);
        Undo.RegisterCreatedObjectUndo(root, "Set up audio");

        // ---------- Ambient (3D, loops) ----------
        Vector3 shore = (gameplay.transform.position + wreck.transform.position) / 2f;
        shore.y = 0f;
        AudioSource waves = Ambient(root, "Ambient_Waves", Clip("Ambient/Ambient_Waves"), shore, 0.8f, 8f, 70f);
        AudioSource gulls = Ambient(root, "Ambient_Seagulls", null, gameplay.transform.position, 1f, 5f, 60f);
        MakeGulls(gulls, gameplay.transform.position);

        // ---------- Game sounds + voice (2D) ----------
        var game = new GameObject("GameAudio");
        game.transform.SetParent(root.transform, false);
        AudioSource effects = game.AddComponent<AudioSource>();
        AudioSource voice = game.AddComponent<AudioSource>();
        foreach (AudioSource s in new[] { effects, voice })
        {
            s.playOnAwake = false;
            s.spatialBlend = 0f;   // 2D
        }
        effects.volume = 0.8f;
        voice.volume = 1f;

        PollutionAudio audio = game.AddComponent<PollutionAudio>();
        audio.effectsSource = effects;
        audio.voiceSource = voice;
        audio.ambientSources = new[] { waves, gulls };
        audio.beachSpawner = Object.FindAnyObjectByType<TrashSpawner>();
        audio.grab = Clip("SFX/SFX_Grab");
        audio.goodSort = Clip("SFX/SFX_GoodSort");
        audio.wrongSort = Clip("SFX/SFX_WrongSort");
        audio.socketFill = Clip("SFX/SFX_SocketFill");
        audio.success = Clip("SFX/SFX_Success");
        audio.voiceWelcome = Clip("Voice/Voice_Welcome");
        audio.voiceGoodSort = Clip("Voice/Voice_GoodSort");
        audio.voiceWrongSort = Clip("Voice/Voice_WrongSort");
        audio.voiceBeachClean = Clip("Voice/Voice_BeachClean");
        audio.voiceSuccess = Clip("Voice/Voice_Success");

        Selection.activeGameObject = root;
        Debug.Log($"SetupAudio: done. Waves at {shore}, seagulls above the bins, GameAudio with all clips. Undo with Cmd + Z.");
    }

    static AudioSource Ambient(GameObject root, string name, AudioClip clip, Vector3 position,
                               float volume, float minDistance, float maxDistance)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        go.transform.position = position;
        AudioSource s = go.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.playOnAwake = true;
        s.volume = volume;
        s.spatialBlend = 1f;                        // 3D: louder when you are close
        s.rolloffMode = AudioRolloffMode.Linear;    // fades out smoothly up to maxDistance
        s.minDistance = minDistance;
        s.maxDistance = maxDistance;
        return s;
    }

    static AudioClip Clip(string path)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Folder + path + ".wav");
        if (clip == null) Debug.LogWarning("SetupAudio: missing " + Folder + path + ".wav");
        return clip;
    }

    /// <summary>Seagulls: one random call every 6-12 s (RandomAmbientCalls) instead of a repeating loop.</summary>
    public static void MakeGulls(AudioSource source, Vector3 center)
    {
        Undo.RecordObject(source, "Seagulls");
        source.Stop();
        source.clip = null;
        source.loop = false;
        source.playOnAwake = false;
        source.volume = 1f;
        Undo.RecordObject(source.transform, "Seagulls");
        source.transform.position = center;   // the birds fly around this point
        var calls = source.GetComponent<RandomAmbientCalls>();
        if (calls == null) calls = Undo.AddComponent<RandomAmbientCalls>(source.gameObject);
        Undo.RecordObject(calls, "Seagulls");
        var list = new System.Collections.Generic.List<AudioClip>();
        // Every clip in Audio/Ambient/Gulls (add real CC0 recordings there and run the tool again).
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Folder + "Ambient/Gulls" }))
            list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)));
        calls.calls = list.ToArray();
    }
}
