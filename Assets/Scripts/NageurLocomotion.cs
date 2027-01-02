using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Sous l'eau, nage libre (sans gravité) :
/// - joystick droit haut/bas : monter / descendre (gauche/droite reste la rotation XRI) ;
/// - clavier : flèches ou pavé numérique 8/4/5/6 pour bouger, Page haut / Début / 9 pour monter,
///   Page bas / Fin / 3 pour descendre ;
/// - accélération progressive : Maj droite, 0 du pavé numérique ou clic du joystick gauche.
/// En surface, on marche à la hauteur du ponton : impossible de monter, sauf par l'échelle du phare (EchellePhare).
/// Devant elle, les mêmes commandes haut/bas font monter et descendre, à vitesse fixe, d'une seule main.
/// Quitter l'échelle en hauteur fait redescendre doucement. A côté du ponton, on peut descendre dans l'eau.
/// Tous les déplacements passent par le CharacterController : on ne traverse pas les colliders.
/// Les flèches et Page haut/bas du XR Device Simulator sont coupées pendant que ce script est actif
/// (comme le faisait KeyboardCameraMove), puis rendues à la désactivation.
/// A placer sur le XR Origin.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class NageurLocomotion : MonoBehaviour
{
    [Header("Références")]
    public Transform head;
    [Tooltip("Déplacement XRI du joystick gauche, dont la vitesse suit l'accélération.")]
    public ContinuousMoveProvider leftStickMove;
    [Tooltip("Repère pour la vitesse limitée près du phare.")]
    public Transform lighthouse;

    [Tooltip("Dit si le joueur est en surface ou sous l'eau.")]
    public PlongeeSurface plongee;
    public EchellePhare echellePhare;

    [Header("Vitesses (m/s ressentis, multipliées par l'échelle du XR Origin)")]
    public float baseSpeed = 2.5f;
    [Tooltip("Vitesse max en accélérant près du phare.")]
    public float boostSpeedNear = 5f;
    [Tooltip("Vitesse max en accélérant loin du phare.")]
    public float boostSpeedFar = 25f;
    [Tooltip("Distance (m ressentis) au phare en dessous de laquelle la vitesse reste limitée.")]
    public float nearRadius = 25f;
    [Tooltip("Temps (s) pour atteindre la vitesse max en accélérant.")]
    public float boostRampTime = 2f;

    [Header("Joystick droit")]
    [Range(0f, 0.9f)] public float deadZone = 0.25f;

    [Header("Surface (m/s ressentis)")]
    [Tooltip("Descente quand on quitte l'échelle en hauteur.")]
    public float vitesseDescenteDouce = 1.5f;
    [Tooltip("Marche sur le balcon.")]
    public float vitesseBalcon = 1.2f;
    [Tooltip("Recentrage sur l'échelle pendant la montée.")]
    public float vitesseRecentrage = 2f;
    [Tooltip("Hauteur maximale de la tête au-dessus des pieds (m) : empêche le casque simulé de s'envoler.")]
    public float teteMax = 2.3f;

    public enum Etat { Libre, Echelle, Balcon }
    public Etat EtatActuel { get; private set; } = Etat.Libre;
    /// <summary>Menu ouvert : le joueur reste où il est, même au milieu de l'échelle.</summary>
    public bool Bloque { get; set; }
    /// <summary>Vrai au-dessus de l'eau (règles de l'échelle actives).</summary>
    public bool EnSurface => plongee != null && echellePhare != null && plongee.EnSurface;
    /// <summary>Hauteur (monde) des pieds quand on marche sur le ponton.</summary>
    public float HauteurSol => plongee.positionSurface.y;
    /// <summary>Vrai si l'on peut prendre l'échelle ici.</summary>
    public bool DevantEchelle => EnSurface && EtatActuel == Etat.Libre && Tete != null && echellePhare.APortee(Tete.position);

    Transform Tete => head != null ? head : (Camera.main != null ? Camera.main.transform : null);
    float chemin;                 // mètres parcourus sur l'échelle
    float plafond;                // hauteur que le joueur ne peut plus dépasser
    Vector3 dernierePosition;
    bool surfaceAvant;
    float pasOrigine, penteOrigine;
    Transform decalageCamera;
    float correctionTete;

    InputAction moveKeys, upKeys, downKeys, boostAction, rightStick;
    CharacterController controller;
    float boost; // 0..1, progressif
    readonly List<(InputAction action, int index)> simulatorOverrides = new List<(InputAction, int)>();

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        pasOrigine = controller.stepOffset; penteOrigine = controller.slopeLimit;

        moveKeys = new InputAction("Nage Clavier", InputActionType.Value, expectedControlType: "Vector2");
        moveKeys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        moveKeys.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/numpad8").With("Down", "<Keyboard>/numpad5")
            .With("Left", "<Keyboard>/numpad4").With("Right", "<Keyboard>/numpad6");

        upKeys = new InputAction("Monter", InputActionType.Button);
        upKeys.AddBinding("<Keyboard>/pageUp"); upKeys.AddBinding("<Keyboard>/home"); upKeys.AddBinding("<Keyboard>/numpad9");

        downKeys = new InputAction("Descendre", InputActionType.Button);
        downKeys.AddBinding("<Keyboard>/pageDown"); downKeys.AddBinding("<Keyboard>/end"); downKeys.AddBinding("<Keyboard>/numpad3");

        boostAction = new InputAction("Accelerer", InputActionType.Button);
        boostAction.AddBinding("<Keyboard>/rightShift");
        boostAction.AddBinding("<Keyboard>/numpad0");
        boostAction.AddBinding("<XRController>{LeftHand}/{Primary2DAxisClick}");

        rightStick = new InputAction("Joystick Droit", InputActionType.Value, "<XRController>{RightHand}/{Primary2DAxis}", expectedControlType: "Vector2");
    }

    void OnEnable()
    {
        moveKeys.Enable(); upKeys.Enable(); downKeys.Enable(); boostAction.Enable(); rightStick.Enable();
        // Attendre une image : le panneau du simulateur lit ces touches à son démarrage (Start)
        // et plante si elles sont déjà vides.
        StartCoroutine(DisableSimulatorKeysNextFrame());
    }

    System.Collections.IEnumerator DisableSimulatorKeysNextFrame()
    {
        yield return null;
        yield return null;
        if (isActiveAndEnabled) DisableSimulatorKeys();
    }

    void OnDisable()
    {
        moveKeys.Disable(); upKeys.Disable(); downKeys.Disable(); boostAction.Disable(); rightStick.Disable();
        RestoreSimulatorKeys();
    }

    void Update()
    {
        var cam = Tete;
        if (cam == null) return;
        if (Bloque) { boost = 0f; return; }

        // Accélération progressive
        float target = boostAction.IsPressed() ? 1f : 0f;
        boost = Mathf.MoveTowards(boost, target, Time.deltaTime / Mathf.Max(0.05f, boostRampTime));
        // Echelle du joueur : XRI multiplie déjà la vitesse du joystick gauche par localScale.x
        float scale = Mathf.Max(0.0001f, transform.localScale.x);
        bool near = lighthouse != null && Vector3.Distance(cam.position, lighthouse.position) < nearRadius * scale;
        float maxSpeed = near ? boostSpeedNear : boostSpeedFar;
        float speed = Mathf.Lerp(baseSpeed, maxSpeed, boost * boost); // démarre doucement
        if (leftStickMove != null) leftStickMove.moveSpeed = speed;

        // Clavier : horizontal selon l'orientation de la tête
        Vector2 k = moveKeys.ReadValue<Vector2>();
        Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
        Vector3 move = Vector3.ClampMagnitude(fwd * k.y + right * k.x, 1f);

        // Vertical : touches + joystick droit (haut/bas seulement, la rotation garde gauche/droite)
        float v = (upKeys.IsPressed() ? 1f : 0f) - (downKeys.IsPressed() ? 1f : 0f);
        Vector2 rs = rightStick.ReadValue<Vector2>();
        if (Mathf.Abs(rs.y) > deadZone && Mathf.Abs(rs.y) > Mathf.Abs(rs.x))
            v += Mathf.Sign(rs.y) * Mathf.InverseLerp(deadZone, 1f, Mathf.Abs(rs.y));
        v = Mathf.Clamp(v, -1f, 1f);

        if (EnSurface) { DeplacerEnSurface(cam.position, move, v, speed, scale); return; }

        Vector3 velocity = (move + Vector3.up * v) * speed * scale;
        if (velocity.sqrMagnitude > 1e-6f)
            controller.Move(velocity * Time.deltaTime);
    }

    // ---------------------------------------------------------------- surface
    void DeplacerEnSurface(Vector3 tete, Vector3 move, float v, float speed, float u)
    {
        float dt = Time.deltaTime, y = transform.position.y;
        if (EtatActuel == Etat.Libre && v > 0.1f && echellePhare.APortee(tete) && y > HauteurSol - 0.5f * u)
        {
            EtatActuel = Etat.Echelle;
            chemin = Mathf.Clamp((y - HauteurSol) / u, 0f, echellePhare.Montee);
        }
        else if (EtatActuel == Etat.Balcon && v < -0.3f && echellePhare.EnHaut(tete, out float place))
        {
            EtatActuel = Etat.Echelle;
            chemin = place;
        }

        switch (EtatActuel)
        {
            case Etat.Libre:
            {
                float dy = 0f, reste = HauteurSol - y;
                if (reste < -0.001f * u) dy = Mathf.Max(reste, -vitesseDescenteDouce * u * dt);       // en l'air : descente douce
                else if (v < 0f) dy = v * speed * u * dt;                                              // dans l'eau, à côté du ponton
                else if (v > 0f && reste > 0f) dy = Mathf.Min(reste, v * speed * u * dt);              // remonter jusqu'au ponton, pas plus
                Vector3 d = move * speed * u * dt + Vector3.up * dy;
                if (d.sqrMagnitude > 1e-8f) controller.Move(d);
                break;
            }
            case Etat.Echelle:
            {
                bool bouge = Mathf.Abs(v) > 0.05f;
                if (leftStickMove != null) leftStickMove.moveSpeed = bouge ? 0f : 1f;
                chemin = Mathf.Clamp(chemin + v * echellePhare.Vitesse * dt, 0f, echellePhare.Longueur);
                Vector3 ecart = echellePhare.Point(chemin) - tete; ecart.y = 0f;
                Vector3 d = bouge ? Vector3.ClampMagnitude(ecart, vitesseRecentrage * u * dt) : move * u * dt;
                float maxY = 1.15f * echellePhare.Vitesse * u * dt;
                d.y = Mathf.Clamp(HauteurSol + Mathf.Min(chemin, echellePhare.Montee) * u - y, -maxY, maxY);
                controller.Move(d);
                if (chemin <= 0f && v < 0f) EtatActuel = Etat.Libre;
                else if (chemin >= echellePhare.Longueur || (!bouge && chemin > echellePhare.Montee + 0.35f)) EtatActuel = Etat.Balcon;
                else if (ecart.magnitude > echellePhare.ecartMax * u) EtatActuel = Etat.Libre;         // on a quitté l'échelle
                break;
            }
            case Etat.Balcon:
                if (leftStickMove != null) leftStickMove.moveSpeed = vitesseBalcon;
                controller.Move(move * vitesseBalcon * u * dt);
                break;
        }
    }

    /// <summary>Retour à l'état de départ (Recommencer, transition surface / fond).</summary>
    public void Reinitialiser()
    {
        EtatActuel = Etat.Libre;
        chemin = 0f;
        dernierePosition = transform.position;
        if (plongee != null) plafond = Mathf.Max(HauteurSol, transform.position.y);
    }

    // Après tous les déplacements de l'image (clavier, joystick gauche XRI) : personne ne monte hors de l'échelle.
    void LateUpdate()
    {
        bool surface = EnSurface;
        if (surface != surfaceAvant)
        {
            surfaceAvant = surface;
            controller.stepOffset = surface ? 0f : pasOrigine;
            controller.slopeLimit = surface ? 0f : penteOrigine;
            Reinitialiser();
        }
        LimiterTete(surface);
        if (!surface) return;

        Vector3 p = transform.position;
        float u = echellePhare.Unite;
        if (EtatActuel == Etat.Balcon)
        {
            var tete = Tete;
            if (tete != null) { Vector3 c = echellePhare.LimiterBalcon(tete.position) - tete.position; p.x += c.x; p.z += c.z; }
            p.y = HauteurSol + echellePhare.Montee * u;
        }
        if (EtatActuel != Etat.Libre) plafond = p.y;
        else
        {
            plafond = Mathf.Max(HauteurSol, Mathf.Min(plafond, dernierePosition.y));
            if (p.y > plafond + 0.005f * u)
            {
                // Poussé vers le haut par une pente : on garde la hauteur, ou on n'avance pas si la place est prise.
                p.y = plafond;
                if (Occupe(p)) p = dernierePosition;
            }
        }
        if (p != transform.position) { transform.position = p; Physics.SyncTransforms(); }
        dernierePosition = p;
    }

    bool Occupe(Vector3 position)
    {
        float u = transform.lossyScale.y, r = controller.radius * u;
        Vector3 centre = position + transform.rotation * (controller.center * u);
        Vector3 demi = Vector3.up * Mathf.Max(0f, controller.height * 0.5f * u - r);
        foreach (var c in Physics.OverlapCapsule(centre - demi, centre + demi, r, ~0, QueryTriggerInteraction.Ignore))
            if (c != controller && !Physics.GetIgnoreCollision(c, controller)) return true;
        return false;
    }

    // Le casque simulé (touches Q / E) pourrait s'élever jusqu'à la lanterne : la tête reste à hauteur d'homme.
    void LimiterTete(bool surface)
    {
        var tete = Tete;
        if (tete == null) return;
        if (decalageCamera == null) decalageCamera = tete.parent;
        if (decalageCamera == null || decalageCamera == transform) return;
        float hauteur = transform.InverseTransformPoint(tete.position).y + correctionTete;
        float voulue = surface ? Mathf.Max(0f, hauteur - teteMax) : 0f;
        if (Mathf.Approximately(voulue, correctionTete)) return;
        decalageCamera.localPosition += Vector3.up * (correctionTete - voulue);
        correctionTete = voulue;
    }

#pragma warning disable CS0618 // XRDeviceSimulator est le simulateur utilisé dans cette scène
    void DisableSimulatorKeys()
    {
        var simulator = FindAnyObjectByType<XRDeviceSimulator>();
        if (simulator == null) return;
        foreach (var reference in new[] { simulator.keyboardXTranslateAction, simulator.keyboardYTranslateAction, simulator.keyboardZTranslateAction })
        {
            var action = reference != null ? reference.action : null;
            if (action == null) continue;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var path = action.bindings[i].path;
                if (path != null && (path.Contains("Arrow") || path.Contains("page")))
                {
                    action.ApplyBindingOverride(i, string.Empty);
                    simulatorOverrides.Add((action, i));
                }
            }
        }
    }
#pragma warning restore CS0618

    void RestoreSimulatorKeys()
    {
        foreach (var (action, index) in simulatorOverrides)
            if (action != null) action.RemoveBindingOverride(index);
        simulatorOverrides.Clear();
    }
}
