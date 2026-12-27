using TMPro;
using UnityEngine;

// A mettre sur Old_Boat_Mesh, m3a BoatPilot.
[RequireComponent(typeof(BoatPilot))]
public class BoatMission : MonoBehaviour
{
    [Header("Bouées (b tartib, el lekhra hiya el destination)")]
    public Vector3[] points =
    {
        new Vector3(7000f, 6000f, -4000f),
        new Vector3(4500f, 6000f, -6000f),
        new Vector3(1500f, 6000f, -7000f),
    };
    public float reachDistance = 600f;

    [Header("Sons (ikhtiyari)")]
    public AudioClip boardSound;   // "Appuyez sur B pour monter à bord"
    public AudioClip startSound;
    public AudioClip buoySound;
    public AudioClip endSound;
    [Range(0f, 1f)] public float duckVolume = 0.15f;

    BoatPilot pilot;
    Transform[] buoys;
    TextMeshPro text;
    AudioSource audioSource;
    int current;
    bool started, invited;

    void Start()
    {
        pilot = GetComponent<BoatPilot>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerVolume = true;   // el sout mte3ek ma yitwattach
        boardSound = Boost(boardSound);
        startSound = Boost(startSound);
        buoySound = Boost(buoySound);
        endSound = Boost(endSound);
        CreateBuoys();
        CreateText();
    }

    // nesta3mlou copie mel bouée mta3 el projet, bla el interaction wel ktiba
    void CreateBuoys()
    {
        GameObject model = GameObject.Find("Bouee Plonger");
        if (model == null) { Debug.LogError("BoatMission: 'Bouee Plonger' ma l9itouch"); enabled = false; return; }

        bool wasActive = model.activeSelf;
        model.SetActive(false);
        buoys = new Transform[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            GameObject copy = Instantiate(model);
            copy.name = "Bouee parcours " + (i + 1);
            foreach (var script in copy.GetComponentsInChildren<BoueeTransition>(true)) DestroyImmediate(script);
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var label in copy.GetComponentsInChildren<TMP_Text>(true)) label.gameObject.SetActive(false);
            copy.transform.localScale = model.transform.lossyScale;
            copy.transform.position = points[i];
            copy.SetActive(true);
            buoys[i] = copy.transform;
        }
        model.SetActive(wasActive);
    }

    void CreateText()
    {
        var holder = new GameObject("Tableau de bord");
        holder.transform.SetParent(Camera.main.transform, false);
        holder.transform.localPosition = new Vector3(0f, -0.3f, 1.2f);
        text = holder.AddComponent<TextMeshPro>();
        text.rectTransform.sizeDelta = new Vector2(1.4f, 0.4f);
        text.fontSize = 0.6f;
        text.alignment = TextAlignmentOptions.Center;
        text.outlineWidth = 0.2f;
        text.outlineColor = Color.black;
    }

    void Update()
    {
        // wa9t el voix, el ba7r wel moteur yitwattaw
        AudioListener.volume = audioSource.isPlaying ? duckVolume : 1f;

        // ktiba w voix ki el joueur 9rib w ychouf fel flouka
        Transform head = Camera.main.transform;
        bool invite = pilot.CanBoard && Vector3.Angle(head.forward, transform.position - head.position) < 40f;

        text.enabled = pilot.Aboard || invite;
        if (invite)
        {
            text.text = "Appuyez sur B (ou Entrée)\npour monter à bord";
            if (!invited) { invited = true; Play(boardSound); }
        }
        if (!pilot.Aboard) return;

        if (!started) { started = true; Play(startSound); }

        float knots = Mathf.Abs(pilot.Speed) / 160f * 1.94f;
        if (current >= points.Length)
        {
            text.text = "Bravo ! Vous êtes arrivé.\nVitesse : " + knots.ToString("0") + " nœuds";
            return;
        }

        Vector3 toTarget = points[current] - transform.position;
        toTarget.y = 0f;
        if (toTarget.magnitude < reachDistance)
        {
            buoys[current].gameObject.SetActive(false);
            current++;
            Play(current >= points.Length ? endSound : buoySound);
            return;
        }

        Vector3 heading = Quaternion.Euler(0f, transform.eulerAngles.y + pilot.bowAngle, 0f) * Vector3.forward;
        float angle = Vector3.SignedAngle(heading, toTarget, Vector3.up);
        string direction = Mathf.Abs(angle) < 15f ? "Tout droit"
                         : Mathf.Abs(angle) > 135f ? "Derrière vous"
                         : angle > 0f ? "Tournez à droite" : "Tournez à gauche";

        text.text = "Bouée " + (current + 1) + " / " + points.Length + " : " + direction +
                    "\n" + (toTarget.magnitude / 160f).ToString("0") + " m   |   " + knots.ToString("0") + " nœuds";
    }

    void OnDisable() { AudioListener.volume = 1f; }

    // ykabbar sout mkhaffet (tsajjel b telephone)
    static AudioClip Boost(AudioClip clip)
    {
        if (!clip) return clip;
        var data = new float[clip.samples * clip.channels];
        if (!clip.GetData(data, 0)) return clip;
        float peak = 0f;
        foreach (float v in data) peak = Mathf.Max(peak, Mathf.Abs(v));
        if (peak < 0.001f) { Debug.LogWarning("BoatMission: " + clip.name + " fergh"); return clip; }
        for (int i = 0; i < data.Length; i++) data[i] *= 0.95f / peak;
        var louder = AudioClip.Create(clip.name, clip.samples, clip.channels, clip.frequency, false);
        louder.SetData(data, 0);
        return louder;
    }

    void Play(AudioClip clip)
    {
        if (!clip) return;
        audioSource.Stop();          // voix wa7da fel marra
        audioSource.clip = clip;
        audioSource.Play();
    }
}
