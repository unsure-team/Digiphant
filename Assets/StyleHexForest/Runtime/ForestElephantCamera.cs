using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(100)]
public sealed class ForestElephantCamera : MonoBehaviour
{
    [System.Serializable]
    public struct ActionFraming
    {
        [Tooltip("Degrees around the elephant from straight behind (180 = straight in front).")]
        [Range(0f, 180f)] public float angle;
        [Min(1f)] public float distance;
        [Range(-10f, 70f)] public float pitch;
        [Tooltip("Height of the point the camera looks at, above the elephant's feet.")]
        public float height;

        public ActionFraming(float angle, float distance, float pitch, float height)
        {
            this.angle = angle;
            this.distance = distance;
            this.pitch = pitch;
            this.height = height;
        }
    }

    public Transform target;
    public Vector3 targetOffset = new Vector3(0f, 2f, 0f);
    [Min(1f)] public float distance = 8f;
    public float yaw;
    [Range(-10f, 70f)] public float pitch = 18f;
    [Min(0f)] public float mouseSensitivity = 0.15f;
    [Min(0.01f)] public float followSmoothTime = 0.12f;
    [Min(0.01f)] public float collisionRadius = 0.25f;
    public LayerMask collisionMask = ~0;

    [Header("Follow")]
    [Tooltip("Swing the camera behind the elephant while it walks forward. Standing, turning on the spot " +
             "and walking backward leave the camera where it is.")]
    public bool followHeading = true;
    [Tooltip("Follow time while walking. Slower feels calmer.")]
    [Min(0.01f)] public float headingFollowTime = 0.9f;
    [Tooltip("Follow time at full run, so the camera keeps up and shows what is ahead.")]
    [Min(0.01f)] public float runFollowTime = 0.4f;
    [Tooltip("Follow time used when the camera has to swing a long way (e.g. from the front back to behind).")]
    [Min(0.01f)] public float headingReturnTime = 1.2f;
    [Tooltip("Forward speed (m/s) above which the camera follows the heading.")]
    [Min(0f)] public float followMinSpeed = 0.15f;
    [Tooltip("Seconds after a manual orbit before the camera starts following the heading again.")]
    [Min(0f)] public float manualOrbitHold = 2f;
    [Tooltip("Small heading changes inside this many degrees do not move the camera, so small steering corrections stay steady.")]
    [Range(0f, 45f)] public float followDeadZone = 15f;
    [Tooltip("After walking this long without turning, the camera recentres even inside the dead zone.")]
    [Min(0f)] public float recenterDelay = 1f;
    [Tooltip("Seconds for the camera to ease into and out of following, so leaving the dead zone is not a jolt.")]
    [Min(0.01f)] public float followEaseTime = 0.35f;
    [Tooltip("Smooths the camera's turning speed. Higher is softer but trails more.")]
    [Min(0.01f)] public float turnRateSmoothTime = 0.15f;
    [Tooltip("Fastest the camera swings while following, in degrees per second.")]
    [Min(1f)] public float maxFollowRate = 120f;

    [Header("Turning look-ahead")]
    [Tooltip("At a full walking or running turn, the camera trails the heading by this many degrees, showing the inside of the bend.")]
    [Range(0f, 40f)] public float turnLagAngle = 12f;
    [Tooltip("At a full turn, the look-at point shifts this far toward the turn, leaving room on screen for where the elephant is going.")]
    [Min(0f)] public float turnLookAhead = 1.5f;
    [Min(0.01f)] public float lookAheadSmoothTime = 0.5f;

    [Header("See-through")]
    [Tooltip("Dither-fade trees, rocks and bushes (Forest Toon materials) that block the view of the elephant.")]
    public bool fadeOccluders = true;
    [Tooltip("Radius around the elephant, in metres, inside which blockers fade.")]
    [Min(0.1f)] public float fadeRadius = 2.6f;
    [Tooltip("How visible a blocker stays at the centre of the faded area (0 = fully hidden).")]
    [Range(0f, 1f)] public float fadeMinOpacity = 0.2f;
    [Tooltip("Only things at least this much closer to the camera than the elephant fade, so the ground at its feet stays solid.")]
    [Min(0f)] public float fadeDepthMargin = 1.5f;
    [Tooltip("Height of the faded area's centre above the elephant's feet.")]
    public float fadeCenterHeight = 1.6f;

    [Header("Running")]
    [Tooltip("Extra distance at full run.")]
    [Min(0f)] public float runExtraDistance = 1.3f;
    [Tooltip("Extra field of view (degrees) at full run.")]
    [Range(0f, 20f)] public float runExtraFov = 6f;
    [Min(0.01f)] public float runBlendTime = 0.6f;

    [Header("Zoom")]
    [Min(1f)] public float minDistance = 4f;
    [Min(1f)] public float maxDistance = 14f;
    [Tooltip("Zoom change per scroll unit (one mouse wheel notch is about 120 units).")]
    [Min(0f)] public float zoomSensitivity = 0.0012f;
    [Min(0.01f)] public float zoomSmoothTime = 0.15f;

    [Header("Action camera")]
    [Tooltip("When the elephant eats, drinks, trumpets, attacks or lies down, swing to a front three-quarter view.")]
    public bool actionCamera = true;
#if ENABLE_INPUT_SYSTEM
    public Key actionCameraKey = Key.V;
#endif
    [Min(0.01f)] public float actionBlendTime = 0.9f;
    public ActionFraming eatFraming = new ActionFraming(130f, 6f, 8f, 1.4f);
    public ActionFraming drinkFraming = new ActionFraming(130f, 6f, 8f, 1.4f);
    public ActionFraming trumpetFraming = new ActionFraming(135f, 7f, 4f, 2.4f);
    public ActionFraming attackFraming = new ActionFraming(120f, 7.5f, 12f, 2f);
    public ActionFraming lieDownFraming = new ActionFraming(110f, 9f, 25f, 1.2f);

    public ForestElephantMotor Motor => motor;
    public float CurrentDistance => currentDistance;
    public float TargetDistance => targetDistance;
    public float ActionBlend => actionBlend;
    public float EffectivePitch => Mathf.Lerp(pitch, framing.pitch, actionBlend);
    /// <summary>Camera distance this frame before collision, including zoom, run pull-back and action framing.</summary>
    public float EffectiveDistance => Mathf.Lerp(currentDistance > 0f ? currentDistance : distance, framing.distance, actionBlend)
                                      + runExtraDistance * runAmount * (1f - actionBlend);
    /// <summary>How far, in metres, the look-at point is shifted toward the elephant's right (negative: left).</summary>
    public float LookAheadOffset => lookAhead;
    /// <summary>0 at walking speed or slower, 1 at full run, smoothed.</summary>
    public float RunAmount => runAmount;
    /// <summary>True while the camera is swinging back behind the elephant.</summary>
    public bool Following => following;
    /// <summary>Camera turning speed from following, in degrees per second.</summary>
    public float FollowRate => followRate;
    /// <summary>0..1, how strongly the camera is following the heading this frame.</summary>
    public float FollowEngage => followEngage;

    public static readonly int FadeCenterId = Shader.PropertyToID("_ElephantFadeCenter");
    public static readonly int FadeParamsId = Shader.PropertyToID("_ElephantFadeParams");
    public string HintText =>
#if ENABLE_INPUT_SYSTEM
        $"Mouse wheel   zoom camera\n{actionCameraKey}   action camera {(actionCamera ? "on" : "off")}";
#else
        "Mouse wheel   zoom camera";
#endif

    private readonly RaycastHit[] hits = new RaycastHit[32];
    private ForestElephantMotor motor;
    private Vector3 followVelocity;
    private Vector3 pivot;
    private bool initialized;
    private bool looking;
    private bool suppressUntilRelease;
    private CursorLockMode previousLock;
    private bool previousVisible;
    private float yawVelocity;
    private float clock;
    private float lastManualOrbit = float.NegativeInfinity;
    private float targetDistance;
    private float currentDistance;
    private float distanceVelocity;
    private float actionBlend;
    private float actionBlendVelocity;
    private ActionFraming framing;
    private float framingSide = 1f;
    private bool actionActive;
    private bool actionOverridden;
    private bool returnBehind;
    private bool following;
    private float lastFollowGoal;
    private float followRate;
    private float followEngage;
    private float followEngageVelocity;
    private bool hasFollowGoal;
    private float straightTime;
    private float lookAhead;
    private float lookAheadVelocity;
    private float runAmount;
    private float runVelocity;
    private Camera cam;
    private float baseFov = -1f;

    private void OnEnable() => SnapToTarget();

    public void SnapToTarget()
    {
        if (!target) return;
        motor = target.GetComponentInParent<ForestElephantMotor>();
        if (!motor) motor = target.GetComponentInChildren<ForestElephantMotor>();
        pivot = target.position + targetOffset;
        followVelocity = Vector3.zero;
        if (followHeading) yaw = target.eulerAngles.y;
        yawVelocity = 0f;
        targetDistance = currentDistance = Mathf.Clamp(distance, minDistance, Mathf.Max(minDistance, maxDistance));
        distanceVelocity = 0f;
        actionBlend = actionBlendVelocity = 0f;
        actionActive = actionOverridden = returnBehind = following = hasFollowGoal = false;
        followRate = followEngage = followEngageVelocity = 0f;
        straightTime = lookAhead = lookAheadVelocity = runAmount = runVelocity = 0f;
        if (!cam) cam = GetComponent<Camera>();
        if (cam && baseFov < 0f) baseFov = cam.fieldOfView;
        if (cam) cam.fieldOfView = baseFov;
        lastManualOrbit = float.NegativeInfinity;
        initialized = true;
        PlaceCamera();
    }

    private void LateUpdate()
    {
        if (!target) return;
        if (!initialized) SnapToTarget();
        ReadInput(out bool held, out Vector2 delta, out float scroll, out bool toggleAction);
        if (toggleAction) actionCamera = !actionCamera;
        Step(Time.deltaTime, held, delta, scroll);
    }

    /// <summary>Advances the camera by one frame with the given input. Used by LateUpdate and by validation.</summary>
    public void Step(float dt, bool orbitHeld, Vector2 orbitDelta, float scroll)
    {
        if (!target) return;
        if (!initialized) SnapToTarget();
        clock += dt;
        UpdateOrbit(orbitHeld, orbitDelta);
        UpdateZoom(dt, scroll);
        UpdateAction(dt);
        UpdateMotionFraming(dt);
        UpdateYaw(dt);
        float height = Mathf.Lerp(targetOffset.y, framing.height, actionBlend);
        Vector3 offset = new Vector3(targetOffset.x, height, targetOffset.z) + target.right * (lookAhead * (1f - actionBlend));
        pivot = Vector3.SmoothDamp(pivot, target.position + offset, ref followVelocity,
            followSmoothTime, Mathf.Infinity, dt);
        PlaceCamera();
        UpdateOccluderFade();
    }

    private void UpdateOrbit(bool held, Vector2 delta)
    {
        if (!held) suppressUntilRelease = false;
        bool shouldLook = held && !suppressUntilRelease;
        if (shouldLook && !looking)
        {
            if (Application.isPlaying)
            {
                previousLock = Cursor.lockState;
                previousVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            looking = true;
            delta = Vector2.zero;
        }
        else if (!shouldLook) ReleaseCursor();
        if (!looking) return;
        lastManualOrbit = clock;
        yawVelocity = 0f;
        returnBehind = false;
        if (actionActive) actionOverridden = true;
        yaw += delta.x * mouseSensitivity;
        pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, -10f, 70f);
    }

    private void UpdateZoom(float dt, float scroll)
    {
        float max = Mathf.Max(minDistance, maxDistance);
        if (targetDistance <= 0f) targetDistance = Mathf.Clamp(distance, minDistance, max);
        if (scroll != 0f)
        {
            targetDistance = Mathf.Clamp(targetDistance * Mathf.Exp(-scroll * zoomSensitivity), minDistance, max);
            distance = targetDistance;
        }
        currentDistance = Mathf.SmoothDamp(currentDistance <= 0f ? targetDistance : currentDistance, targetDistance,
            ref distanceVelocity, zoomSmoothTime, Mathf.Infinity, dt);
    }

    private void UpdateAction(float dt)
    {
        ElephantAction current = motor ? motor.CurrentAction : ElephantAction.None;
        // Eating on the move: keep following from behind while walking forward, frame the face when stopped.
        bool active = current != ElephantAction.None &&
                      !(motor.ActionAllowsMovement && motor.Speed > followMinSpeed);
        if (active && !actionActive)
        {
            // Pick the side the camera is already closer to, so the swing is as short as possible.
            float relative = Mathf.DeltaAngle(target.eulerAngles.y, yaw);
            framingSide = relative >= 0f ? 1f : -1f;
            actionOverridden = false;
        }
        else if (!active && actionActive)
        {
            // Swing back behind once the action ends, unless the player moved the camera themselves.
            if (!actionOverridden && actionCamera && actionBlend > 0.01f) returnBehind = true;
            actionOverridden = false;
        }
        actionActive = active;
        if (active) framing = FramingFor(current);
        float goal = active && actionCamera && !actionOverridden ? 1f : 0f;
        actionBlend = Mathf.Clamp01(Mathf.SmoothDamp(actionBlend, goal, ref actionBlendVelocity, actionBlendTime,
            Mathf.Infinity, dt));
        if (goal == 0f && actionBlend < 0.001f) actionBlend = 0f;
    }

    private void UpdateYaw(float dt)
    {
        float heading = target.eulerAngles.y;
        if (actionActive && actionCamera && !actionOverridden)
        {
            float goal = heading + framing.angle * framingSide;
            yaw = Mathf.SmoothDampAngle(yaw, goal, ref yawVelocity, actionBlendTime, Mathf.Infinity, dt);
            following = hasFollowGoal = false;
            followRate = followEngage = followEngageVelocity = 0f;
            return;
        }
        if (!followHeading || looking || clock - lastManualOrbit <= manualOrbitHold)
        {
            following = hasFollowGoal = false;
            followRate = followEngage = followEngageVelocity = 0f;
            return;
        }
        bool movingForward = !motor || motor.Speed > followMinSpeed;

        // Trail the heading a little in a turn so the inside of the bend is visible.
        float turn = motor ? motor.TurnAmount * Mathf.Clamp01(Mathf.Max(0f, motor.Speed) / Mathf.Max(0.01f, motor.walkSpeed)) : 0f;
        float followGoal = heading - turn * turnLagAngle;
        float gap = Mathf.DeltaAngle(yaw, followGoal);
        float goalRate = hasFollowGoal && dt > 0f ? Mathf.DeltaAngle(lastFollowGoal, followGoal) / dt : 0f;
        lastFollowGoal = followGoal;
        hasFollowGoal = true;
        bool turning = motor && Mathf.Abs(motor.YawRate) > 5f;
        straightTime = turning ? 0f : straightTime + dt;

        if (!movingForward && !returnBehind) following = false;
        // Dead zone with hysteresis: start following beyond the dead zone (or after walking straight for a while),
        // then keep going until the camera is centred.
        else if (!following && (Mathf.Abs(gap) > followDeadZone || (straightTime > recenterDelay && Mathf.Abs(gap) > 1f) || returnBehind))
            following = true;
        else if (following && Mathf.Abs(gap) < 0.5f && !turning)
        {
            following = false;
            returnBehind = false;
        }

        // Ease in and out of following, and smooth the turning speed itself, so the camera accelerates and
        // brakes instead of snapping between still and moving. The goal's own turn rate is fed forward so a
        // steady turn does not leave the camera far behind.
        followEngage = Mathf.Clamp01(Mathf.SmoothDamp(followEngage, following ? 1f : 0f, ref followEngageVelocity,
            followEaseTime, Mathf.Infinity, dt));
        float follow = Mathf.Lerp(headingFollowTime, runFollowTime, runAmount);
        float smooth = Mathf.Lerp(follow, headingReturnTime, Mathf.InverseLerp(30f, 150f, Mathf.Abs(gap)));
        float desired = followEngage * (goalRate * (movingForward ? 1f : 0f) + gap / smooth);
        desired = Mathf.Clamp(desired, -maxFollowRate, maxFollowRate);
        followRate = Mathf.Lerp(followRate, desired, 1f - Mathf.Exp(-dt / turnRateSmoothTime));
        yaw += followRate * dt;
    }

    // Tells Forest Toon materials where the elephant is, so blockers in front of it dither-fade.
    private void UpdateOccluderFade()
    {
        bool on = fadeOccluders && target && isActiveAndEnabled;
        Vector3 center = target ? target.position + Vector3.up * fadeCenterHeight : Vector3.zero;
        Shader.SetGlobalVector(FadeCenterId, new Vector4(center.x, center.y, center.z, on ? 1f : 0f));
        Shader.SetGlobalVector(FadeParamsId, new Vector4(fadeRadius, fadeMinOpacity, fadeDepthMargin, 0f));
    }

    // Look-ahead toward the turn and the running pull-back, both smoothed.
    private void UpdateMotionFraming(float dt)
    {
        float forward = motor ? Mathf.Max(0f, motor.Speed) : 0f;
        float moving = motor ? Mathf.Clamp01(forward / Mathf.Max(0.01f, motor.walkSpeed)) : 0f;
        float aheadGoal = motor ? motor.TurnAmount * moving * turnLookAhead : 0f;
        lookAhead = Mathf.SmoothDamp(lookAhead, aheadGoal, ref lookAheadVelocity, lookAheadSmoothTime, Mathf.Infinity, dt);
        float runGoal = motor ? Mathf.InverseLerp(motor.walkSpeed, motor.runSpeed, forward) : 0f;
        runAmount = Mathf.Clamp01(Mathf.SmoothDamp(runAmount, runGoal, ref runVelocity, runBlendTime, Mathf.Infinity, dt));
        if (!cam) cam = GetComponent<Camera>();
        if (cam)
        {
            if (baseFov < 0f) baseFov = cam.fieldOfView;
            cam.fieldOfView = baseFov + runExtraFov * runAmount * (1f - actionBlend);
        }
    }

    private ActionFraming FramingFor(ElephantAction action)
    {
        switch (action)
        {
            case ElephantAction.Eat: return eatFraming;
            case ElephantAction.Drink: return drinkFraming;
            case ElephantAction.Trumpet: return trumpetFraming;
            case ElephantAction.Attack: return attackFraming;
            default: return lieDownFraming;
        }
    }

    private void ReadInput(out bool held, out Vector2 delta, out float scroll, out bool toggleAction)
    {
        held = false;
        delta = Vector2.zero;
        scroll = 0f;
        toggleAction = false;
        bool escape = false;
        if (!Application.isFocused) return;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null)
        {
            held = Mouse.current.rightButton.isPressed;
            delta = Mouse.current.delta.ReadValue();
            scroll = Mouse.current.scroll.ReadValue().y;
        }
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            escape = keyboard.escapeKey.wasPressedThisFrame;
            if (actionCameraKey != Key.None) toggleAction = keyboard[actionCameraKey].wasPressedThisFrame;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        held = Input.GetMouseButton(1);
        delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        scroll = Input.mouseScrollDelta.y * 120f;
        escape = Input.GetKeyDown(KeyCode.Escape);
#endif
        if (escape) suppressUntilRelease = true;
    }

    private void PlaceCamera()
    {
        float effectivePitch = EffectivePitch;
        float effectiveDistance = EffectiveDistance;
        Quaternion rotation = Quaternion.Euler(effectivePitch, yaw, 0f);
        Vector3 direction = rotation * Vector3.back;
        float allowedDistance = effectiveDistance;
        int count = Physics.SphereCastNonAlloc(pivot, collisionRadius, direction, hits, effectiveDistance,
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
        if (Application.isPlaying)
        {
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
        }
        looking = false;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused) return;
        ReleaseCursor();
        suppressUntilRelease = true;
    }

    private void OnDisable()
    {
        ReleaseCursor();
        Shader.SetGlobalVector(FadeCenterId, Vector4.zero);
        if (cam && baseFov > 0f) cam.fieldOfView = baseFov;
    }
}
