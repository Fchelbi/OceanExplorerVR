using System;
using UnityEngine;

/// <summary>
/// Réglages du joueur, conservés d'un lancement à l'autre (PlayerPrefs). Modifiés par la page
/// Paramètres du menu ; lus par GuideParcours (voix), AmbianceSonore, SousTitres et MenuPrincipal (rotation).
/// Les volumes multiplient les volumes réglés dans la scène : 1 = mixage d'origine.
/// </summary>
public static class ReglagesJeu
{
    const string CleVoix = "BleuOceanVR.volumeVoix", CleEffets = "BleuOceanVR.volumeEffets",
        CleSousTitres = "BleuOceanVR.sousTitres", CleRotation = "BleuOceanVR.rotationContinue";

    static bool lu;
    static float voix = 1f, effets = 1f;
    static bool sousTitres = true, rotationContinue;

    public static event Action Change;

    public static float VolumeVoix { get { Lire(); return voix; } set { Lire(); voix = Mathf.Clamp01(value); Enregistrer(); } }
    /// <summary>Ambiances, bouées, phare et sons de l'interface.</summary>
    public static float VolumeEffets { get { Lire(); return effets; } set { Lire(); effets = Mathf.Clamp01(value); Enregistrer(); } }
    public static bool SousTitres { get { Lire(); return sousTitres; } set { Lire(); sousTitres = value; Enregistrer(); } }
    /// <summary>Vrai : rotation continue. Faux : par paliers (plus confortable).</summary>
    public static bool RotationContinue { get { Lire(); return rotationContinue; } set { Lire(); rotationContinue = value; Enregistrer(); } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Lancement() { lu = false; Change = null; }

    static void Lire()
    {
        if (lu) return;
        lu = true;
        voix = Mathf.Clamp01(PlayerPrefs.GetFloat(CleVoix, 1f));
        effets = Mathf.Clamp01(PlayerPrefs.GetFloat(CleEffets, 1f));
        sousTitres = PlayerPrefs.GetInt(CleSousTitres, 1) != 0;
        rotationContinue = PlayerPrefs.GetInt(CleRotation, 0) != 0;
    }

    static void Enregistrer()
    {
        PlayerPrefs.SetFloat(CleVoix, voix);
        PlayerPrefs.SetFloat(CleEffets, effets);
        PlayerPrefs.SetInt(CleSousTitres, sousTitres ? 1 : 0);
        PlayerPrefs.SetInt(CleRotation, rotationContinue ? 1 : 0);
        PlayerPrefs.Save();
        Change?.Invoke();
    }
}
