using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Awareness: after each GOOD sort, a small card "Le savais-tu ?" appears above the bin for 4 seconds,
/// facing the player, with a true fact about the material (plastique, verre, métal) and a soft chime.
/// The facts of one material come one after the other (no repeat before all were shown).
/// One card for the whole scene (World Space canvas): it moves to the bin that was used. Light for the Quest.
/// </summary>
public class FactCards : MonoBehaviour
{
    public Canvas card;
    public CanvasGroup group;
    public TMP_Text title;
    public TMP_Text body;
    public AudioClip sound;
    [Range(0f, 1f)] public float volume = 0.8f;
    public float showTime = 4f;
    public float fadeTime = 0.3f;
    [Tooltip("Height of the card above the top of the bin (metres).")]
    public float height = 0.45f;

    [Header("Facts (French)")]
    [TextArea] public string[] plastic =
    {
        "Une bouteille en plastique met environ 450 ans à se dégrader dans la nature.",
        "Chaque année, environ 8 millions de tonnes de plastique finissent dans les océans.",
        "Les tortues marines confondent les sacs plastiques avec des méduses et les avalent.",
        "Un sac plastique sert en moyenne 20 minutes, mais reste des centaines d'années dans la nature.",
        "Avec 27 bouteilles en plastique recyclées, on peut fabriquer un pull en laine polaire.",
    };
    [TextArea] public string[] glass =
    {
        "Le verre se recycle à 100 % et à l'infini, sans perdre sa qualité.",
        "Une bouteille en verre jetée dans la nature met environ 4 000 ans à disparaître.",
        "Le verre recyclé fond à plus basse température : on économise de l'énergie et du sable.",
    };
    [TextArea] public string[] metal =
    {
        "Une canette recyclée peut redevenir une nouvelle canette en environ 60 jours.",
        "Recycler l'aluminium utilise 95 % d'énergie en moins que d'en fabriquer du neuf.",
        "Une canette jetée dans la nature met de 100 à 500 ans à disparaître.",
        "L'aluminium et l'acier se recyclent à l'infini.",
    };

    readonly Dictionary<string, int> next = new Dictionary<string, int>();
    readonly List<(SortingBin bin, System.Action<bool, string> handler)> listening = new List<(SortingBin, System.Action<bool, string>)>();
    float shownAt = -999f;

    void OnEnable()
    {
        foreach (SortingBin bin in FindObjectsByType<SortingBin>(FindObjectsInactive.Exclude))
        {
            SortingBin b = bin;
            System.Action<bool, string> h = (good, tag) => { if (good) Show(b, tag); };
            b.SortedHere += h;
            listening.Add((b, h));
        }
    }

    void OnDisable()
    {
        foreach (var l in listening) if (l.bin != null) l.bin.SortedHere -= l.handler;
        listening.Clear();
    }

    void Start()
    {
        if (group != null) group.alpha = 0f;
        if (card != null) card.enabled = false;
    }

    void Show(SortingBin bin, string tag)
    {
        string[] list = tag == "Plastic" ? plastic : tag == "Glass" ? glass : metal;
        if (list == null || list.Length == 0 || card == null) return;
        next.TryGetValue(tag, out int i);
        next[tag] = (i + 1) % list.Length;

        title.text = $"Le savais-tu ?  <color={ColorOf(tag)}>{NameOf(tag)}</color>";
        body.text = list[i];

        // Above the bin, a bit toward the player, facing the player.
        Transform head = Camera.main != null ? Camera.main.transform : null;
        Vector3 top = TopOf(bin.gameObject);
        Vector3 toPlayer = head != null ? head.position - top : -bin.transform.forward;
        toPlayer.y = 0f;
        toPlayer = toPlayer.sqrMagnitude > 1e-4f ? toPlayer.normalized : Vector3.forward;
        Vector3 pos = top + Vector3.up * height + toPlayer * 0.3f;
        card.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-toPlayer));   // UI is read from behind its forward
        card.enabled = true;
        shownAt = Time.time;
        if (sound != null) AudioSource.PlayClipAtPoint(sound, pos, volume);
    }

    void Update()
    {
        if (card == null || !card.enabled) return;
        float t = Time.time - shownAt;
        float a = t < fadeTime ? t / fadeTime : t < showTime - fadeTime ? 1f : (showTime - t) / fadeTime;
        group.alpha = Mathf.Clamp01(a);
        if (t >= showTime) card.enabled = false;
    }

    static Vector3 TopOf(GameObject go)
    {
        var b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return new Vector3(b.center.x, b.max.y, b.center.z);
    }

    static string NameOf(string tag) => tag == "Plastic" ? "PLASTIQUE" : tag == "Glass" ? "VERRE" : "MÉTAL";
    static string ColorOf(string tag) => tag == "Plastic" ? "#FFD633" : tag == "Glass" ? "#5BE37A" : "#5AA9FF";
}
