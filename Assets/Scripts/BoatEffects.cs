using UnityEngine;

// A mettre sur Old_Boat_Mesh. Ma fih chay bech tjorrou.
[RequireComponent(typeof(BoatPilot))]
public class BoatEffects : MonoBehaviour
{
    public AudioClip engineClip;          // ikhtiyari: ken fergha, el script yasna3 sout
    [Range(0f, 1f)] public float volume = 0.25f;
    public float sternDistance = 250f;    // 9addech wra el wost
    public float foamSize = 90f;

    BoatPilot pilot;
    AudioSource engine;
    ParticleSystem wake;

    void Start()
    {
        pilot = GetComponent<BoatPilot>();
        CreateEngine();
        CreateWake();
    }

    void CreateEngine()
    {
        engine = gameObject.AddComponent<AudioSource>();
        engine.clip = engineClip ? engineClip : MakeEngineSound();
        engine.loop = true;
        engine.volume = 0f;
        engine.Play();
    }

    static AudioClip MakeEngineSound()
    {
        const int rate = 22050;
        var data = new float[rate];
        for (int i = 0; i < rate; i++)
        {
            float t = (float)i / rate;
            float pulse = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 14f * t);
            data[i] = pulse * (0.6f * Mathf.Sin(2f * Mathf.PI * 55f * t)
                             + 0.3f * Mathf.Sin(2f * Mathf.PI * 110f * t)
                             + 0.1f * Mathf.Sin(2f * Mathf.PI * 165f * t));
        }
        var clip = AudioClip.Create("Moteur", rate, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void CreateWake()
    {
        var texture = new Texture2D(32, 32);
        for (int x = 0; x < 32; x++)
            for (int y = 0; y < 32; y++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) / 16f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d)));
            }
        texture.Apply();

        var holder = new GameObject("Trainee");
        wake = holder.AddComponent<ParticleSystem>();

        var main = wake.main;
        main.startLifetime = 3f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(foamSize * 0.6f, foamSize);
        main.startColor = new Color(1f, 1f, 1f, 0.6f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;

        var shape = wake.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(foamSize, 1f, foamSize);

        var fade = wake.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;

        var grow = wake.sizeOverLifetime;
        grow.enabled = true;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2f));

        var rendering = holder.GetComponent<ParticleSystemRenderer>();
        rendering.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        rendering.material = new Material(Shader.Find("Sprites/Default")) { mainTexture = texture };
    }

    void LateUpdate()
    {
        float ratio = Mathf.Clamp01(Mathf.Abs(pilot.Speed) / pilot.maxSpeed);

        engine.volume = pilot.Aboard ? volume * (0.4f + 0.6f * ratio) : 0f;
        engine.pitch = 0.8f + ratio * 0.8f;

        Vector3 heading = Quaternion.Euler(0f, transform.eulerAngles.y + pilot.bowAngle, 0f) * Vector3.forward;
        wake.transform.position = transform.position - heading * sternDistance + Vector3.up * 30f;

        var emission = wake.emission;
        emission.rateOverTime = ratio > 0.05f ? 40f * ratio : 0f;
    }
}
