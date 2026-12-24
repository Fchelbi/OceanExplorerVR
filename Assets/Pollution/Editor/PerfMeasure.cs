using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Editor tool: records the numbers of the Stats window during Play, for 10 seconds, and saves them.
/// Menu Tools > Ocean Explorer > Measure performance BEFORE / AFTER (only in Play mode).
/// Keep the Game view visible and stand still at the start position (same view for BEFORE and AFTER).
/// Values come from UnityStats, the same source as the Game view "Stats" window
/// (draw calls = the "Batches" line of the Stats window).
/// Result: appended to Assets/Pollution/Docs/Performance.md.
/// </summary>
public static class PerfMeasure
{
    const float Duration = 10f;
    const string FilePath = "Assets/Pollution/Docs/Performance.md";

    static string label;
    static double endTime;
    static int frames, renderedFrames;
    static double sumFrameMs, sumDraw, sumSetPass, sumTris, sumVerts, sumShadow;
    static float maxFrameMs;
    static int maxDraw, maxSetPass, maxTris;

    [MenuItem("Tools/Ocean Explorer/Measure performance BEFORE")]
    static void Before() => Begin("BEFORE");

    [MenuItem("Tools/Ocean Explorer/Measure performance AFTER")]
    static void After() => Begin("AFTER");

    [MenuItem("Tools/Ocean Explorer/Measure performance BEFORE", true)]
    [MenuItem("Tools/Ocean Explorer/Measure performance AFTER", true)]
    static bool CanMeasure() => EditorApplication.isPlaying && label == null;

    static void Begin(string which)
    {
        label = which;
        endTime = EditorApplication.timeSinceStartup + Duration;
        frames = renderedFrames = 0;
        sumFrameMs = sumDraw = sumSetPass = sumTris = sumVerts = sumShadow = 0;
        maxFrameMs = 0; maxDraw = maxSetPass = maxTris = 0;
        EditorApplication.update += Sample;
        Debug.Log($"PerfMeasure: measuring {label} for {Duration} s. Do not move, keep the Game view visible.");
    }

    static void Sample()
    {
        if (!EditorApplication.isPlaying) { Debug.LogWarning("PerfMeasure: Play stopped before the end, nothing saved."); Finish(false); return; }

        // Frame time of the game (FPS), measured every editor update.
        float frameMs = Time.unscaledDeltaTime * 1000f;
        frames++;
        sumFrameMs += frameMs;
        maxFrameMs = Mathf.Max(maxFrameMs, frameMs);

        // Stats window values (last frame drawn by the Game view). 0 = the Game view did not draw.
        int draw = UnityStats.drawCalls;
        if (draw > 0)
        {
            renderedFrames++;
            int sp = UnityStats.setPassCalls, tr = UnityStats.triangles;
            sumDraw += draw;   maxDraw = Mathf.Max(maxDraw, draw);
            sumSetPass += sp;  maxSetPass = Mathf.Max(maxSetPass, sp);
            sumTris += tr;     maxTris = Mathf.Max(maxTris, tr);
            sumVerts += UnityStats.vertices;
            sumShadow += UnityStats.shadowCasters;
        }

        if (EditorApplication.timeSinceStartup >= endTime) Finish(true);   // always stops after 10 s
    }

    static void Finish(bool save)
    {
        EditorApplication.update -= Sample;
        if (save && frames > 0)
        {
            double avgMs = sumFrameMs / frames;
            int n = Mathf.Max(renderedFrames, 1);
            var rp = GraphicsSettings.currentRenderPipeline;
            string text =
                $"\n## {label} — {System.DateTime.Now:yyyy-MM-dd HH:mm}\n" +
                $"Scene: {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name} | " +
                $"Quality level: {QualitySettings.names[QualitySettings.GetQualityLevel()]} | " +
                $"URP asset: {(rp != null ? rp.name : "none")} | " +
                $"Build target: {EditorUserBuildSettings.activeBuildTarget} | " +
                $"Frames: {frames} (with Stats: {renderedFrames})\n\n" +
                "| Measure | Average | Worst |\n|---|---|---|\n" +
                $"| FPS (Unity Editor on Mac) | {1000.0 / avgMs:F1} | {1000.0 / Mathf.Max(maxFrameMs, 0.01f):F1} |\n" +
                $"| Frame time (ms) | {avgMs:F2} | {maxFrameMs:F2} |\n" +
                $"| Batches (draw calls) | {sumDraw / n:F0} | {maxDraw} |\n" +
                $"| SetPass calls | {sumSetPass / n:F0} | {maxSetPass} |\n" +
                $"| Triangles | {sumTris / n:F0} | {maxTris} |\n" +
                $"| Vertices | {sumVerts / n:F0} | |\n" +
                $"| Shadow casters | {sumShadow / n:F0} | |\n";

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            if (!File.Exists(FilePath))
                File.WriteAllText(FilePath, "# Pollution_Demo — performance (Unity Editor, Stats values)\n");
            File.AppendAllText(FilePath, text);
            AssetDatabase.ImportAsset(FilePath);
            if (renderedFrames == 0)
                Debug.LogWarning("PerfMeasure: the Game view drew no frame (batches = 0). Keep the Game view visible and measure again.");
            Debug.Log($"PerfMeasure: {label} saved in {FilePath}. {1000.0 / avgMs:F1} FPS, {sumDraw / n:F0} batches, " +
                      $"{sumSetPass / n:F0} SetPass, {sumTris / n:F0} tris.");
        }
        label = null;
    }
}
