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

    [Header("El ard (jazira, skhour, ponton)")]
    public float bowLength = 450f;    // 9addech 9odem el flouka nthabtou
    public float hullWidth = 180f;    // nos 3ordh el flouka
    public float shoreDepth = 90f;    // kabbrou bech tou9ef ab3ad 3al plage

    readonly System.Collections.Generic.HashSet<Collider> land = new System.Collections.Generic.HashSet<Collider>();
    float startHeight;
    SkinnedMeshRenderer[] waves;
    readonly WaterSurfaceSampler[] water = new WaterSurfaceSampler[5];
    Vector3 waterPoint;
    float waterYaw;
    bool sampled;
    float height;

    [Header("Collision")]
    public float boatRadius = 250f;

    public bool CanBoard => !Aboard && dive != null && dive.EnSurface && !dive.EnTransition &&
                            Vector3.Distance(player.position, transform.position) <= boardDistance;

    Transform obstacles;

    public float Speed { get; private set; }
    public bool Aboard { get; private set; }
    public bool Anchored { get; set; }   // wsel: el flouka wa9fa
    public event System.Action Disembarked;

    Vector3 dockPosition;
    float dockYaw;
    readonly RaycastHit[] hits = new RaycastHit[32];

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
        height = startHeight = position.y;
        var list = new System.Collections.Generic.List<SkinnedMeshRenderer>();
        foreach (var wave in FindObjectsByType<WaveMorphLoop>(FindObjectsInactive.Exclude))
            foreach (var surface in wave.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (!IsNamed(surface.transform, "Globe")) list.Add(surface);
        waves = list.ToArray();
        WaterSurfaceSampler.Preload(waves);   // marra wa7da, mouch wa9t el navigation
        dockPosition = position;
        dockYaw = yaw;

        dive = FindAnyObjectByType<PlongeeSurface>();
        if (dive == null) { Debug.LogError("BoatPilot: XR Origin ma l9itouch"); enabled = false; return; }
        player = dive.transform;
        swim = player.GetComponent<NageurLocomotion>();
        body = player.GetComponent<CharacterController>();
        Transform child = player.Find("Locomotion");
        if (child) locomotion = child.gameObject;
        BuildLand();
    }

    void LateUpdate()
    {
        if (board.WasPressedThisFrame() && (Aboard || CanBoard)) dive.FaireEnFondu(Toggle);

        bool driving = Aboard && !dive.EnTransition;
        float gas = driving ? throttle.ReadValue<float>() : 0f;
        float wheel = driving ? steer.ReadValue<float>() : 0f;
        if (Anchored) { gas = 0f; Speed = 0f; }
        bool pushing = Mathf.Abs(gas) > 0.1f;
        Speed = Mathf.MoveTowards(Speed, pushing ? gas * maxSpeed : 0f,
                                  (pushing ? acceleration : waterDrag) * Time.deltaTime);

        // ddour zeda wa9t elli wa9fa, bech ma tewa7alch
        float power = Mathf.Max(Mathf.Abs(Speed) / maxSpeed, 0.35f) * (Speed < -1f ? -1f : 1f);
        float turn = wheel * turnSpeed * power * Time.deltaTime;
        yaw += turn;
        Vector3 heading = Quaternion.Euler(0f, yaw + bowAngle, 0f) * Vector3.forward;
        Vector3 next = position + heading * Speed * Time.deltaTime;
        if (Mathf.Abs(Speed) > 1f && Blocked(next, heading * Mathf.Sign(Speed)))
            Speed = 0f;
        else
            position = next;

        Vector2 fromCentre = new Vector2(position.x, position.z) - seaCentre;
        if (fromCentre.magnitude > seaRadius)
        {
            Vector2 p = seaCentre + fromCentre.normalized * seaRadius;
            position.x = p.x;
            position.z = p.y;
            Speed = 0f;
        }

        StayInChannel();
        AvoidObstacles();

        float target = TargetHeight();
        // titla3 fisa3 (bech el mouj ma yoghle9hech), tehbet b chwaya
        height = Mathf.Lerp(height, target, (target > height ? 8f : 2f) * Time.deltaTime);
        transform.position = new Vector3(position.x, height + Mathf.Sin(Time.time * 1.2f) * waveHeight, position.z);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        if (!Aboard) return;
        player.Rotate(0f, turn, 0f, Space.World);
        player.position = transform.position + Vector3.up * seatHeight + heading * seatForward;
    }

    // netba3ou A3LA mouja ta7t el flouka: el wost, el 9oddem, el talli w el jnab
    float TargetHeight()
    {
        if (!sampled || Vector3.Distance(waterPoint, position) > 100f || Mathf.Abs(Mathf.DeltaAngle(waterYaw, yaw)) > 10f)
        {
            sampled = true;
            waterPoint = position;
            waterYaw = yaw;
            Vector3 front = Quaternion.Euler(0f, yaw + bowAngle, 0f) * Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, front);
            Vector3[] offsets = { Vector3.zero, front * 350f, front * -350f, side * 150f, side * -150f };
            for (int i = 0; i < water.Length; i++)
                water[i] = new WaterSurfaceSampler(waves, position + offsets[i]);
        }

        float top = float.NegativeInfinity;
        foreach (var point in water)
            if (point.IsValid) top = Mathf.Max(top, point.SampleHeight());
        if (float.IsNegativeInfinity(top)) return startHeight;
        // ma n5allihech titla3 fel hwa
        return Mathf.Clamp(top + floatHeight, startHeight - 100f, startHeight + 500f);
    }

    // collider 3al 7ajet elli fou9 el ma, mcha3el ken wa9t el joueur 3al flouka
    void BuildLand()
    {
        foreach (var mesh in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            var shown = mesh.GetComponent<MeshRenderer>();
            Transform t = mesh.transform;
            if (!shown || !shown.enabled || !mesh.sharedMesh) continue;
            if (t.IsChildOf(transform) || t.IsChildOf(player)) continue;
            if (IsNamed(t, "Bouee") || IsNamed(t, "Globe")) continue;
            Bounds b = shown.bounds;
            if (b.max.y < startHeight - shoreDepth || b.min.y > startHeight + 900f) continue;

            var shape = mesh.gameObject.AddComponent<MeshCollider>();
            shape.sharedMesh = mesh.sharedMesh;
            shape.enabled = false;
            land.Add(shape);
        }

        // jazayer "skinned" (b animation)
        foreach (var skin in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (!IsNamed(skin.transform, "island") || skin.GetComponentInParent<WaveMorphLoop>()) continue;
            var baked = new Mesh();
            skin.BakeMesh(baked, true);
            var holder = new GameObject("Ard " + skin.name);
            holder.transform.SetParent(skin.transform, false);
            var shape = holder.AddComponent<MeshCollider>();
            shape.sharedMesh = baked;
            shape.enabled = false;
            land.Add(shape);
        }
    }

    // nthabtou fel wost, 3al ymin w 3al ysar
    bool Blocked(Vector3 centre, Vector3 direction)
    {
        Vector3 front = centre + direction * bowLength;
        Vector3 side = Vector3.Cross(Vector3.up, direction) * hullWidth;
        return IsLand(front) || IsLand(front + side) || IsLand(front - side);
    }

    bool IsLand(Vector3 point)
    {
        var from = new Vector3(point.x, startHeight + 900f, point.z);
        int count = Physics.RaycastNonAlloc(from, Vector3.down, hits, 900f + shoreDepth);
        for (int i = 0; i < count; i++)
            if (land.Contains(hits[i].collider)) return true;
        return false;
    }

    static bool IsNamed(Transform t, string word)
    {
        for (; t != null; t = t.parent)
            if (t.name.Contains(word)) return true;
        return false;
    }

    // kol child fi "Obstacles" = dayra mamnou3a, el kobr mte3ha = Scale X
    public float channelWidth = 1200f;   // nos 3ordh el mamarr

    // el flouka tab9a fi mamarr bin blaset el toulou3 wel bouees
    void StayInChannel()
    {
        var mission = GetComponent<BoatMission>();
        if (!mission) return;
        Vector2 p = new Vector2(position.x, position.z);
        Vector2 a = new Vector2(dockPosition.x, dockPosition.z);
        Vector2 best = a;
        float bestDistance = Vector2.Distance(p, a);
        foreach (Vector3 point in mission.points)
        {
            Vector2 b = new Vector2(point.x, point.z);
            Vector2 ab = b - a;
            Vector2 near = a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1f));
            float d = Vector2.Distance(p, near);
            if (d < bestDistance) { best = near; bestDistance = d; }
            a = b;
        }
        if (bestDistance <= channelWidth) return;
        Vector2 edge = best + (p - best).normalized * channelWidth;
        position.x = edge.x;
        position.z = edge.y;
    }

    // khtout sofr fel Scene: 7doud el mamarr
    void OnDrawGizmosSelected()
    {
        var mission = GetComponent<BoatMission>();
        if (!mission) return;
        Gizmos.color = Color.yellow;
        Vector3 a = transform.position;
        foreach (Vector3 point in mission.points)
        {
            Vector3 b = new Vector3(point.x, a.y, point.z);
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * channelWidth;
            Gizmos.DrawLine(a + side, b + side);
            Gizmos.DrawLine(a - side, b - side);
            a = b;
        }
    }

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
            ReturnToDock();   // sinon el flouka tab9a b3ida w ma najjmouch netl3ou fiha
            Disembarked?.Invoke();
        }
    }

    /// <summary>Yrajja3 el flouka l blasetha el loula.</summary>
    public void ReturnToDock()
    {
        position = dockPosition;
        yaw = dockYaw;
        height = startHeight;
        Speed = 0f;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        if (Aboard)
        {
            Vector3 heading = Quaternion.Euler(0f, yaw + bowAngle, 0f) * Vector3.forward;
            player.SetPositionAndRotation(position + Vector3.up * seatHeight + heading * seatForward,
                                          Quaternion.Euler(0f, yaw + bowAngle, 0f));
        }
        Physics.SyncTransforms();
    }

    // wa9t el joueur 3al flouka: la 3oum, la machi, la ghots
    void SetControls(bool on)
    {
        foreach (var shape in land) if (shape) shape.enabled = !on;
        dive.enabled = on;
        if (swim) swim.enabled = on;
        if (body) body.enabled = on;
        if (locomotion) locomotion.SetActive(on);
    }
}