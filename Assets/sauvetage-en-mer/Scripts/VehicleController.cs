using UnityEngine;

public class VehicleController : MonoBehaviour
{
    public float acceleration = 12f;
    public float turnSpeed = 60f;
    public float maxSpeed = 8f;

    Rigidbody rb;
    float moveInput;
    float turnInput;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void Update()
    {
        // Clavier de secours : flèches seulement (W/A/S/D sont utilisés par le simulateur XR)
        moveInput = Axis(KeyCode.UpArrow, KeyCode.DownArrow);
        turnInput = Axis(KeyCode.RightArrow, KeyCode.LeftArrow);

        // Joystick gauche du contrôleur VR
        if (VRControls.Instance != null)
        {
            Vector2 stick = VRControls.Instance.Move;
            moveInput = Mathf.Clamp(moveInput + stick.y, -1f, 1f);
            turnInput = Mathf.Clamp(turnInput + stick.x, -1f, 1f);
        }
    }

    static float Axis(KeyCode positive, KeyCode negative)
    {
        float value = 0f;
        if (Input.GetKey(positive)) value += 1f;
        if (Input.GetKey(negative)) value -= 1f;
        return value;
    }

    void FixedUpdate()
    {
        rb.AddForce(transform.forward * moveInput * acceleration, ForceMode.Acceleration);

        if (rb.linearVelocity.magnitude > maxSpeed)
            rb.linearVelocity = rb.linearVelocity.normalized * maxSpeed;

        rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, turnInput * turnSpeed * Time.fixedDeltaTime, 0f));
    }
}