using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Uses MY URP asset (optimized for Quest) only while this scene is loaded, without changing the shared
/// project settings (the URP asset of a quality level is shared by every scene of the team).
/// Awake: remembers the current URP asset of the quality level, then puts mine.
/// OnDestroy (scene closed, Play stopped): puts the original one back, so QualitySettings stays unchanged.
/// Put it on one object of the scene (created by Tools > Ocean Explorer > Optimize for Quest > 1).
/// </summary>
[DefaultExecutionOrder(-20000)]   // before everything else renders
public class ScenePipelineOverride : MonoBehaviour
{
    [Tooltip("The URP asset used by this scene (Assets/Pollution/Settings/Pollution_Quest_RPAsset).")]
    public RenderPipelineAsset pipeline;

    private RenderPipelineAsset previous;
    private bool applied;

    void Awake()
    {
        if (pipeline == null) return;
        previous = QualitySettings.renderPipeline;
        QualitySettings.renderPipeline = pipeline;
        applied = true;
        Debug.Log($"ScenePipelineOverride: this scene uses {pipeline.name} (was {(previous != null ? previous.name : "none")}).");
    }

    void OnDestroy()
    {
        if (!applied) return;
        QualitySettings.renderPipeline = previous;   // give the shared setting back
        applied = false;
    }
}
