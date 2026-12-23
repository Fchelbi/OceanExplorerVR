using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(1000)]
public class CameraLook : MonoBehaviour
{
    public float mouseSensitivity = 100f;

    [Header("Curseur")]
    [SerializeField] private bool forceHideCursor = true;
    [SerializeField] private bool useInvisibleCursorFallback = true;

    private float xRotation = 0f;
    private float yRotation = 0f;
    private bool editorCursorReleased;

    private Texture2D invisibleCursor;
    private bool invisibleCursorApplied;

    private void Awake()
    {
        editorCursorReleased = false;
        if (forceHideCursor)
            ApplyHiddenCursor();
    }

    private void OnEnable()
    {
        if (forceHideCursor && !editorCursorReleased)
            ApplyHiddenCursor();
    }

    private void Start()
    {
        if (forceHideCursor && !editorCursorReleased)
            ApplyHiddenCursor();

        // Sauvegarde la rotation actuelle de la caméra au lieu de la forcer à 0
        yRotation = transform.localEulerAngles.y;
    }

    private void Update()
    {
#if UNITY_EDITOR
        if (WasEscapePressed())
        {
            editorCursorReleased = true;
            RestoreCursor();
            return;
        }
#endif

        if (WasLeftMousePressed())
        {
            editorCursorReleased = false;
            if (forceHideCursor)
                ApplyHiddenCursor();
        }

        if (editorCursorReleased)
            return;

        Vector2 delta = ReadMouseDelta();
        xRotation = Mathf.Clamp(xRotation - delta.y, -60f, 60f);
        yRotation += delta.x;

        transform.localRotation = Quaternion.Euler(xRotation, yRotation, 0f);
    }

    private void LateUpdate()
    {
        // S'exécute après les autres scripts (ex: XR Device Simulator)
        if (forceHideCursor && !editorCursorReleased && Application.isFocused &&
            (Cursor.lockState != CursorLockMode.Locked || Cursor.visible))
        {
            ApplyHiddenCursor();
        }
    }

    private void OnGUI()
    {
        // Empêche tout réaffichage tardif pendant le rendu UI de l'éditeur
        if (forceHideCursor && !editorCursorReleased && Application.isFocused &&
            Event.current != null && Event.current.type == EventType.Repaint)
        {
            if (Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
                ApplyHiddenCursor();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            return;

        editorCursorReleased = false;
        if (forceHideCursor)
            ApplyHiddenCursor();
    }

    private void OnDisable()
    {
        RestoreCursor();
    }

    private void OnDestroy()
    {
        RestoreCursor();

        if (invisibleCursor != null)
        {
            Destroy(invisibleCursor);
            invisibleCursor = null;
        }
    }

    private Vector2 ReadMouseDelta()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity * Time.deltaTime;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity * Time.deltaTime;
        return new Vector2(mouseX, mouseY);
#elif ENABLE_INPUT_SYSTEM
        if (Mouse.current == null)
            return Vector2.zero;

        Vector2 delta = Mouse.current.delta.ReadValue();
        return delta * (mouseSensitivity * 0.002f);
#else
        return Vector2.zero;
#endif
    }

    private static bool WasLeftMousePressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetMouseButtonDown(0))
            return true;
#endif
        return false;
    }

    private static bool WasEscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape))
            return true;
#endif
        return false;
    }

    private void ApplyHiddenCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (useInvisibleCursorFallback)
        {
            EnsureInvisibleCursor();
            if (!invisibleCursorApplied)
            {
                Cursor.SetCursor(invisibleCursor, Vector2.zero, CursorMode.Auto);
                invisibleCursorApplied = true;
            }
        }
    }

    private void RestoreCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (invisibleCursorApplied)
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            invisibleCursorApplied = false;
        }
    }

    private void EnsureInvisibleCursor()
    {
        if (invisibleCursor != null)
            return;

        const int size = 16;
        invisibleCursor = new Texture2D(size, size, TextureFormat.RGBA32, false);
        invisibleCursor.hideFlags = HideFlags.HideAndDontSave;

        Color32[] pixels = new Color32[size * size];
        invisibleCursor.SetPixels32(pixels);
        invisibleCursor.Apply(false, false);
    }
}