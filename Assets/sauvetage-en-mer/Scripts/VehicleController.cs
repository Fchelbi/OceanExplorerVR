using UnityEngine;
using UnityEngine.InputSystem;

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
        // Clavier : I = avancer, K = reculer, J = gauche, L = droite (flèches en secours)
        Keyboard kb = Keyboard.current;
        moveInput = 0f;
        turnInput = 0f;
        if (kb != null)
        {
            if (kb.iKey.isPressed || kb.upArrowKey.isPressed)    moveInput += 1f;
            if (kb.kKey.isPressed || kb.downArrowKey.isPressed)  moveInput -= 1f;
            if (kb.lKey.isPressed || kb.rightArrowKey.isPressed) turnInput += 1f;
            if (kb.jKey.isPressed || kb.leftArrowKey.isPressed)  turnInput -= 1f;
        }

        // Joystick gauche du contrôleur VR
        if (VRControls.Instance != null)
        {
            Vector2 stick = VRControls.Instance.Move;
            moveInput = Mathf.Clamp(moveInput + stick.y, -1f, 1f);
            turnInput = Mathf.Clamp(turnInput + stick.x, -1f, 1f);
        }
    }

    void FixedUpdate()
    {
        rb.AddForce(transform.forward * moveInput * acceleration, ForceMode.Acceleration);

        if (rb.linearVelocity.magnitude > maxSpeed)
            rb.linearVelocity = rb.linearVelocity.normalized * maxSpeed;

        rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, turnInput * turnSpeed * Time.fixedDeltaTime, 0f));
    }
}