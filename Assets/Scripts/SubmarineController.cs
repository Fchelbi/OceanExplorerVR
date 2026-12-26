using UnityEngine;
using UnityEngine.InputSystem;

public class SubmarineController : MonoBehaviour
{
    [Header("Joueur")]
    public Transform xrOrigin;      // XR Origin (XR Rig)
    public Transform seat;          // blasat el joueur (child mta3 el sous-marin)
    public GameObject locomotion;   // Locomotion fi XR Origin
    public bool startInside = true;

    [Header("Pilotage")]
    public float maxSpeed = 4f;
    public float verticalSpeed = 2f;
    public float acceleration = 1.5f;
    public float waterDrag = 1f;    // 9addech tbatta wa7dha
    public float turnSpeed = 35f;   // daraja fi thenya
    public float bowAngle = 0f;     // ittijeh el moqadma: 0, 90, -90 wala 180

    [Header("Hdoud")]
    public float maxDistance = 30f;
    public float maxUp = 4f;
    public float maxDown = 8f;

    public float Speed { get; private set; }

    InputAction throttle, steer, vertical, board;
    Vector3 startPosition, position, oldPlayerPosition;
    Quaternion oldPlayerRotation;
    float yaw, climb;
    bool inside;

    void Awake()
    {
        throttle = Axis("<XRController>{LeftHand}/thumbstick/y", "<Keyboard>/downArrow", "<Keyboard>/upArrow");
        steer = Axis("<XRController>{RightHand}/thumbstick/x", "<Keyboard>/leftArrow", "<Keyboard>/rightArrow");
        vertical = Axis("<XRController>{RightHand}/thumbstick/y", "<Keyboard>/l", "<Keyboard>/o");

        board = new InputAction(type: InputActionType.Button);
        board.AddBinding("<XRController>{RightHand}/secondaryButton");
        board.AddBinding("<Keyboard>/enter");
    }

    static InputAction Axis(string stick, string negative, string positive)
    {
        var action = new InputAction(type: InputActionType.Value);
        action.AddBinding(stick);
        action.AddCompositeBinding("1DAxis")
              .With("Negative", negative)
              .With("Positive", positive);
        return action;
    }

    void OnEnable() { throttle.Enable(); steer.Enable(); vertical.Enable(); board.Enable(); }
    void OnDisable() { throttle.Disable(); steer.Disable(); vertical.Disable(); board.Disable(); }

    void Start()
    {
        startPosition = position = transform.position;
        yaw = transform.eulerAngles.y;
        if (startInside) SetInside(true);
    }

    void Update()
    {
        if (board.WasPressedThisFrame()) SetInside(!inside);

        float gas = inside ? throttle.ReadValue<float>() : 0f;
        float wheel = inside ? steer.ReadValue<float>() : 0f;
        float lift = inside ? vertical.ReadValue<float>() : 0f;

        bool accelerating = Mathf.Abs(gas) > 0.1f;
        Speed = Mathf.MoveTowards(Speed, accelerating ? gas * maxSpeed : 0f,
                                  (accelerating ? acceleration : waterDrag) * Time.deltaTime);
        climb = Mathf.MoveTowards(climb, lift * verticalSpeed, acceleration * Time.deltaTime);

        float turn = wheel * turnSpeed * Time.deltaTime;
        yaw += turn;

        position += Quaternion.Euler(0f, yaw + bowAngle, 0f) * Vector3.forward * Speed * Time.deltaTime;
        position.y += climb * Time.deltaTime;

        // hdoud: masafa w 3om9
        Vector3 flat = new Vector3(position.x - startPosition.x, 0f, position.z - startPosition.z);
        flat = Vector3.ClampMagnitude(flat, maxDistance);
        position.x = startPosition.x + flat.x;
        position.z = startPosition.z + flat.z;
        position.y = Mathf.Clamp(position.y, startPosition.y - maxDown, startPosition.y + maxUp);

        transform.position = position;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        if (inside)
        {
            xrOrigin.Rotate(0f, turn, 0f, Space.World);
            xrOrigin.position = seat.position;
        }
    }

    void SetInside(bool value)
    {
        if (value)
        {
            oldPlayerPosition = xrOrigin.position;
            oldPlayerRotation = xrOrigin.rotation;
        }

        inside = value;
        if (locomotion) locomotion.SetActive(!value);
        CharacterController body = xrOrigin.GetComponent<CharacterController>();
        if (body) body.enabled = false;

        if (value)
        {
            xrOrigin.rotation = Quaternion.Euler(0f, yaw + bowAngle, 0f);
            xrOrigin.position = seat.position;
        }
        else
        {
            xrOrigin.SetPositionAndRotation(oldPlayerPosition, oldPlayerRotation);
            if (body) body.enabled = true;
        }
    }
}
