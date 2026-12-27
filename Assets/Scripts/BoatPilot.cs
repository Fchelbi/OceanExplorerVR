using UnityEngine;
using UnityEngine.InputSystem;

// A mettre sur Old_Boat_Mesh. Ma fih chay bech tjorrou fel Inspector.
public class BoatPilot : MonoBehaviour
{
    [Header("Blasat el joueur (yetbaddlou wa9t el Play)")]
    public float seatHeight = 100f;   // 3ola mel wejh el ma
    public float seatForward = 0f;    // l9oddem (+) wala lel talli (-)
    public float boardDistance = 2500f;

    [Header("Pilotage")]
    public float maxSpeed = 600f;
    public float acceleration = 200f;
    public float waterDrag = 120f;
    public float turnSpeed = 30f;
    public float bowAngle = -90f;     // -90, 90, 0 wala 180

    [Header("Hdoud el ba7r")]
    public Vector2 seaCentre = new Vector2(-56f, -72f);
    public float seaRadius = 8600f;
    public float waveHeight = 8f;
    public float floatHeight = 90f;   // 3olou el flouka fou9 el mouj

    SkinnedMeshRenderer[] waves;
    WaterSurfaceSampler water;
    Vector3 waterPoint;
    float height;

    [Header("Collision")]
    public float boatRadius = 250f;

    public bool CanBoard => !Aboard && dive != null && dive.EnSurface &&
                            Vector3.Distance(player.position, transform.position) <= boardDistance;

    Transform obstacles;

    public float Speed { get; private set; }
    public bool Aboard { get; private set; }

    Transform player;
    PlongeeSurface dive;
    NageurLocomotion swim;
    CharacterController body;
    GameObject locomotion;
    InputAction throttle, steer, board;
    Vector3 position, pontoonPosition;
    Quaternion pontoonRotation;
    float yaw;

    void Awake()
    {
        throttle = Axis("<XRController>{LeftHand}/thumbstick/y", "<Keyboard>/k", "<Keyboard>/i");
        steer = Axis("<XRController>{RightHand}/thumbstick/x", "<Keyboard>/j", "<Keyboard>/l");
        board = new InputAction(type: InputActionType.Button);
        board.AddBinding("<XRController>{RightHand}/secondaryButton");
        board.AddBinding("<Keyboard>/enter");
    }

    static InputAction Axis(string stick, string negative, string positive)
    {
        var action = new InputAction(type: InputActionType.Value);
        action.AddBinding(stick);
        action.AddCompositeBinding("1DAxis").With("Negative", negative).With("Positive", positive);
        return action;
    }

    void OnEnable() { throttle.Enable(); steer.Enable(); board.Enable(); }
    void OnDisable() { throttle.Disable(); steer.Disable(); board.Disable(); }

    void Start()
    {
        position = transform.position;
        GameObject group = GameObject.Find("Obstacles");
        if (group) obstacles = group.transform;
        yaw = transform.eulerAngles.y;
        height = position.y;
        var list = new System.Collections.Generic.List<SkinnedMeshRenderer>();
        foreach (var wave in FindObjectsByType<WaveMorphLoop>(FindObjectsInactive.Exclude))
            list.AddRange(wave.GetComponentsInChildren<SkinnedMeshRenderer>());
        waves = list.ToArray();

        dive = FindAnyObjectByType<PlongeeSurface>();
        if (dive == null) { Debug.LogError("BoatPilot: XR Origin ma l9itouch"); enabled = false; return; }
        player = dive.transform;
        swim = player.GetComponent<NageurLocomotion>();
        body = player.GetComponent<CharacterController>();
        Transform child = player.Find("Locomotion");
        if (child) locomotion = child.gameObject;
    }

    void LateUpdate()
    {
        if (board.WasPressedThisFrame()) Toggle();

        float gas = Aboard ? throttle.ReadValue<float>() : 0f;
        float wheel = Aboard ? steer.ReadValue<float>() : 0f;
        bool pushing = Mathf.Abs(gas) > 0.1f;
        Speed = Mathf.MoveTowards(Speed, pushing ? gas * maxSpeed : 0f,
                                  (pushing ? acceleration : waterDrag) * Time.deltaTime);

        // el flouka ma tdourch ken hiya temchi
        float turn = wheel * turnSpeed * (Speed / maxSpeed) * Time.deltaTime;
        yaw += turn;
        Vector3 heading = Quaternion.Euler(0f, yaw + bowAngle, 0f) * Vector3.forward;
        position += heading * Speed * Time.deltaTime;

        Vector2 fromCentre = new Vector2(position.x, position.z) - seaCentre;
        if (fromCentre.magnitude > seaRadius)
        {
            Vector2 p = seaCentre + fromCentre.normalized * seaRadius;
            position.x = p.x;
            position.z = p.y;
            Speed = 0f;
        }

        AvoidObstacles();

        height = Mathf.Lerp(height, TargetHeight(), 3f * Time.deltaTime);
        transform.position = new Vector3(position.x, height + Mathf.Sin(Time.time * 1.2f) * waveHeight, position.z);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        if (!Aboard) return;
        player.Rotate(0f, turn, 0f, Space.World);
        player.position = transform.position + Vector3.up * seatHeight + heading * seatForward;
    }

    // netba3ou 3olou el mouj elli ta7t el flouka
    float TargetHeight()
    {
        if (water == null || Vector3.Distance(waterPoint, position) > 200f)
        {
            waterPoint = position;
            water = new WaterSurfaceSampler(waves, position);
        }
        return water.IsValid ? water.SampleHeight() + floatHeight : position.y;
    }

    // kol child fi "Obstacles" = dayra mamnou3a, el kobr mte3ha = Scale X
    void AvoidObstacles()
    {
        if (!obstacles) return;
        foreach (Transform obstacle in obstacles)
        {
            Vector2 centre = new Vector2(obstacle.position.x, obstacle.position.z);
            Vector2 away = new Vector2(position.x, position.z) - centre;
            float limit = obstacle.lossyScale.x + boatRadius;
            if (away.magnitude >= limit) continue;

            Vector2 edge = centre + away.normalized * limit;
            position.x = edge.x;
            position.z = edge.y;
        }
    }

    // dwayer homr fel Scene bech tchouf el obstacles
    void OnDrawGizmos()
    {
        GameObject group = GameObject.Find("Obstacles");
        if (!group) return;
        Gizmos.color = Color.red;
        foreach (Transform obstacle in group.transform)
            Gizmos.DrawWireSphere(obstacle.position, obstacle.lossyScale.x);
    }

    void Toggle()
    {
        if (!Aboard)
        {
            if (!CanBoard) return;
            pontoonPosition = player.position;
            pontoonRotation = player.rotation;
            SetControls(false);
            player.rotation = Quaternion.Euler(0f, yaw + bowAngle, 0f);
            Aboard = true;
        }
        else
        {
            Aboard = false;
            Speed = 0f;
            player.SetPositionAndRotation(pontoonPosition, pontoonRotation);
            Physics.SyncTransforms();
            SetControls(true);
        }
    }

    // wa9t el joueur 3al flouka: la 3oum, la machi, la ghots
    void SetControls(bool on)
    {
        dive.enabled = on;
        if (swim) swim.enabled = on;
        if (body) body.enabled = on;
        if (locomotion) locomotion.SetActive(on);
    }
}
