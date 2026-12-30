using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// The BEACH also looks polluted at the start, not only the reef, and gets its colors back as the player cleans.
/// It follows ReefHealth (0 = all trash there, 1 = all sorted; ShownHealth = the smooth value):
///   1. Global Volume → Color Adjustments (post-processing): Saturation low, Color Filter slightly grey,
///      Post Exposure a bit darker → back to the profile's own values at 100 %.
///      It changes a RUNTIME COPY of the profile (Volume.profile), never the asset file.
///      The camera needs "Post Processing" on: this script turns it on in Play mode.
///      On Quest (Android) post-processing costs a full-screen pass, so it is OFF there unless
///      "Post Processing On Quest" is ticked: then only step 2 is used.
///   2. Props (palms, plants, umbrellas, deck chairs, towels...): their materials go from dull grey to their real
///      color. One copy per material (not per object) is made at Start, so the draw calls do not change.
///      Updated only when the health changes.
/// Made by Tools > Ocean Explorer > Fixes (it fills Volume and Props).
/// </summary>
public class BeachColors : MonoBehaviour
{
    public Volume volume;
    [Tooltip("Saturation at the start (-100 = black and white, 0 = normal).")]
    [Range(-100f, 0f)] public float pollutedSaturation = -60f;
    [Tooltip("Color filter at the start: slightly grey-brown (dusty).")]
    public Color pollutedFilter = new Color(0.85f, 0.85f, 0.8f);
    [Tooltip("Exposure at the start (a bit darker).")]
    public float pollutedExposure = -0.2f;
    [Tooltip("Off = on Quest the Color Adjustments are not used (saves a full-screen pass); the props still change.")]
    public bool postProcessingOnQuest = false;

    [Header("Props (palms, plants, beach objects)")]
    public Renderer[] props;
    [Tooltip("How grey the props are at the start (0 = real color, 1 = fully grey).")]
    [Range(0f, 1f)] public float propsGrey = 0.75f;
    [Tooltip("How dark the props are at the start (1 = same brightness).")]
    [Range(0.3f, 1f)] public float propsDark = 0.75f;

    ColorAdjustments adjust;
    float healthySaturation, healthyExposure;
    Color healthyFilter;
    readonly List<Material> mats = new List<Material>();
    readonly List<Color> healthy = new List<Color>();
    readonly List<int> colorIds = new List<int>();
    float shown = -1f;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int MainColor = Shader.PropertyToID("_Color");

    void Start()
    {
        bool quest = Application.platform == RuntimePlatform.Android;
        if (volume != null && (!quest || postProcessingOnQuest))
        {
            VolumeProfile profile = volume.profile;                 // runtime copy (the asset is not changed)
            if (!profile.TryGet(out adjust)) adjust = profile.Add<ColorAdjustments>();
            adjust.active = true;
            healthySaturation = adjust.saturation.overrideState ? adjust.saturation.value : 0f;
            healthyFilter = adjust.colorFilter.overrideState ? adjust.colorFilter.value : Color.white;
            healthyExposure = adjust.postExposure.overrideState ? adjust.postExposure.value : 0f;
            adjust.saturation.overrideState = adjust.colorFilter.overrideState = adjust.postExposure.overrideState = true;
            Camera cam = Camera.main;
            if (cam != null) cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }

        // One copy per material of the props.
        var copies = new Dictionary<Material, Material>();
        foreach (Renderer r in props)
        {
            if (r == null) continue;
            Material[] list = r.sharedMaterials;
            for (int i = 0; i < list.Length; i++)
            {
                Material m = list[i];
                if (m == null) continue;
                int id = m.HasProperty(BaseColor) ? BaseColor : m.HasProperty(MainColor) ? MainColor : -1;
                if (id == -1) continue;
                if (!copies.TryGetValue(m, out Material copy))
                {
                    copy = new Material(m) { name = m.name + " (beach colors)" };
                    copies[m] = copy;
                    mats.Add(copy);
                    healthy.Add(m.GetColor(id));
                    colorIds.Add(id);
                }
                list[i] = copy;
            }
            r.sharedMaterials = list;
        }
        Apply(0f);                                                  // polluted from the first frame
    }

    void Update()
    {
        float h = ReefHealth.Current != null ? ReefHealth.Current.ShownHealth : 1f;
        if (Mathf.Abs(h - shown) > 0.002f) Apply(h);
    }

    void Apply(float h)
    {
        shown = h;
        if (adjust != null)
        {
            adjust.saturation.value = Mathf.Lerp(pollutedSaturation, healthySaturation, h);
            adjust.colorFilter.value = Color.Lerp(pollutedFilter, healthyFilter, h);
            adjust.postExposure.value = Mathf.Lerp(pollutedExposure, healthyExposure, h);
        }
        for (int i = 0; i < mats.Count; i++)
        {
            Color c = healthy[i];
            float grey = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            Color dull = Color.Lerp(c, new Color(grey, grey, grey, c.a), propsGrey) * propsDark;
            dull.a = c.a;
            mats[i].SetColor(colorIds[i], Color.Lerp(dull, c, h));
        }
    }

    void OnDestroy()
    {
        foreach (Material m in mats) if (m != null) Destroy(m);
    }
}
