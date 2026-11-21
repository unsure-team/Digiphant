using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(100)]
public sealed class ForestElephantCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 targetOffset = new Vector3(0f, 2f, 0f);
    [Min(1f)] public float distance = 8f;
    public float yaw;
    [Range(-10f, 70f)] public float pitch = 18f;
    [Min(0f)] public float mouseSensitivity = 0.15f;
    [Min(0.01f)] public float followSmoothTime = 0.12f;
    [Min(0.01f)] public float collisionRadius = 0.25f;
    public LayerMask collisionMask = ~0;
    [Tooltip("Swing the camera behind the elephant as it turns. Right-drag still orbits freely.")]
    public bool followHeading = true;
    [Min(0.01f)] public float headingFollowTime = 0.6f;
    [Tooltip("Seconds after a manual orbit before the camera starts following the heading again.")]
    [Min(0f)] public float manualOrbitHold = 2f;

    private readonly RaycastHit[] hits = new RaycastHit[32];
    private Vector3 followVelocity;
    private Vector3 pivot;
    private bool initialized;
    private bool looking;
    private bool suppressUntilRelease;
    private CursorLockMode previousLock;
    private bool previousVisible;
    private float yawVelocity;
    private float lastManualOrbit = float.NegativeInfinity;

    private void OnEnable() => SnapToTarget();

    public void SnapToTarget()
    {
        if (!target) return;
        pivot = target.position + targetOffset;
        followVelocity = Vector3.zero;
        if (followHeading) yaw = target.eulerAngles.y;
        yawVelocity = 0f;
        initialized = true;
        PlaceCamera();
    }

    private void LateUpdate()
    {
        if (!target) return;
        if (!initialized) SnapToTarget();
        ReadOrbit();
        if (followHeading && !looking && Time.unscaledTime - lastManualOrbit > manualOrbitHold)
            yaw = Mathf.SmoothDampAngle(yaw, target.eulerAngles.y, ref yawVelocity, headingFollowTime, Mathf.Infinity, Time.deltaTime);
        pivot = Vector3.SmoothDamp(pivot, target.position + targetOffset, ref followVelocity,
            followSmoothTime, Mathf.Infinity, Time.deltaTime);
        PlaceCamera();
    }

    private void ReadOrbit()
    {
        bool held = false;
        bool escape = false;
        Vector2 delta = Vector2.zero;
        if (Application.isFocused)
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                held = Mouse.current.rightButton.isPressed;
                delta = Mouse.current.delta.ReadValue();
            }
            escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            held = Input.GetMouseButton(1);
            delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
            escape = Input.GetKeyDown(KeyCode.Escape);
#endif
        }
        if (!held) suppressUntilRelease = false;
        if (escape) suppressUntilRelease = true;
        bool shouldLook = held && !suppressUntilRelease;
        if (shouldLook && !looking)
        {
            previousLock = Cursor.lockState;
            previousVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            looking = true;
            delta = Vector2.zero;
        }
        else if (!shouldLook) ReleaseCursor();
        if (!looking) return;
        lastManualOrbit = Time.unscaledTime;
        yawVelocity = 0f;
        yaw += delta.x * mouseSensitivity;
        pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, -10f, 70f);
    }

    private void PlaceCamera()
    {
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 direction = rotation * Vector3.back;
        float allowedDistance = distance;
        int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, direction, hits, distance,
            collisionMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Collider collider = hits[i].collider;
            if (!collider || collider.transform == target || collider.transform.IsChildOf(target)) continue;
            allowedDistance = Mathf.Min(allowedDistance, Mathf.Max(0.3f, hits[i].distance - 0.08f));
        }
        transform.SetPositionAndRotation(pivot + direction * allowedDistance, rotation);
    }

    private void ReleaseCursor()
    {
        if (!looking) return;
        Cursor.lockState = previousLock;
        Cursor.visible = previousVisible;
        looking = false;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) return;
        ReleaseCursor();
        suppressUntilRelease = true;
    }

    private void OnDisable() => ReleaseCursor();
}
