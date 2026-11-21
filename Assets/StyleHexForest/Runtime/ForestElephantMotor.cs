using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class ForestElephantMotor : MonoBehaviour
{
    public Transform spawnPoint;
    public Transform cameraTransform;
    public Animator elephantAnimator;
    public Transform animationMotionRoot;

    [Header("Clips (use the In-place versions for gaits)")]
    public AnimationClip idleClip;
    public AnimationClip walkClip;
    public AnimationClip walkLeftClip;
    public AnimationClip walkRightClip;
    public AnimationClip runClip;
    public AnimationClip runLeftClip;
    public AnimationClip runRightClip;

    [Header("Speed (WASD walks, hold Shift to run)")]
    [Tooltip("Root-motion walk clip covers 2.5 m in 2.133 s.")]
    [Min(0.1f)] public float walkSpeed = 1.17f;
    [Tooltip("Root-motion run clip covers 3.0 m in 0.8 s.")]
    [Min(0.1f)] public float runSpeed = 3.75f;
    [Min(0.1f)] public float acceleration = 2.5f;
    [Min(0.1f)] public float deceleration = 4f;
    [Tooltip("Distance covered by one walk cycle. Drives playback rate so the feet match the ground.")]
    [Min(0.1f)] public float walkStrideLength = 2.5f;
    [Min(0.1f)] public float runStrideLength = 3f;
    [Tooltip("Run clips start at a different point in the step cycle than walk clips. This shift lines the legs up so walk-run blends do not scissor.")]
    [Range(0f, 1f)] public float runPhaseOffset = 0.78f;

    [Header("Turning")]
    [Tooltip("Degrees per second while walking or standing.")]
    [Min(1f)] public float walkTurnSpeed = 110f;
    [Tooltip("Degrees per second at full run.")]
    [Min(1f)] public float runTurnSpeed = 75f;
    [Tooltip("Speed multiplier when the input points directly behind the elephant.")]
    [Range(0f, 1f)] public float reverseSpeedFactor = 0.3f;
    [Tooltip("Turning in place steps the feet as if walking on a circle of this radius.")]
    [Min(0f)] public float pivotRadius = 1f;

    [Header("Jump")]
    [Min(0.1f)] public float jumpHeight = 1.2f;
    public float gravity = -20f;
    [Range(0f, 1f)] public float airTurnFactor = 0.3f;
    [Min(1f)] public float fallResetDistance = 30f;

    [Header("Animation")]
    [Min(0.01f)] public float animationBlendSeconds = 0.2f;
    [Min(0.01f)] public float turnLeanSeconds = 0.25f;

    public bool IsGrounded { get; private set; }
    public Vector3 Velocity { get; private set; }
    public float Speed => speed;
    public float TurnAmount => turnAmount;
    public float GaitPhase => gaitPhase;
    public int JumpCount { get; private set; }
    public int RespawnCount { get; private set; }
    public float PeakJumpHeight { get; private set; }
    public bool AnimationActive => animationGraph.IsValid();

    // Mixer input order.
    public const int IdleSlot = 0, WalkSlot = 1, WalkLeftSlot = 2, WalkRightSlot = 3,
        RunSlot = 4, RunLeftSlot = 5, RunRightSlot = 6, SlotCount = 7;

    private CharacterController character;
    private float speed;
    private float verticalVelocity;
    private float turnAmount;
    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private float jumpStartY;
    private bool trackingJump;
    private PlayableGraph animationGraph;
    private AnimationMixerPlayable animationMixer;
    private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[SlotCount];
    private readonly AnimationClip[] clips = new AnimationClip[SlotCount];
    private readonly float[] weights = new float[SlotCount];
    private readonly float[] targetWeights = new float[SlotCount];
    private float idleTime;
    private float gaitPhase;
    private float yawRate;
    private Vector3 motionLocalPosition;
    private Quaternion motionLocalRotation;
    private RuntimeAnimatorController originalAnimatorController;
    private bool originalRootMotion;
    private bool originalAnimatorEnabled;
    private AnimatorCullingMode originalCulling;

    private void Awake()
    {
        character = GetComponent<CharacterController>();
        initialPosition = transform.position;
        initialRotation = transform.rotation;
        if (!cameraTransform && Camera.main) cameraTransform = Camera.main.transform;
    }

    private void OnEnable()
    {
        if (!character) character = GetComponent<CharacterController>();
        StartAnimation();
    }

    private void Start()
    {
        if (spawnPoint) Respawn();
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        ReadInput(out Vector2 input, out bool run, out bool jump, out bool reset);
        Simulate(input, run, jump, reset, dt);
    }

    private void LateUpdate() => UpdateAnimation(Mathf.Min(Time.deltaTime, 0.1f));

    /// <summary>One movement step. Public so editor validation can drive it without keyboard input.</summary>
    public void Simulate(Vector2 input, bool run, bool jump, bool reset, float dt)
    {
        if (!character || !character.enabled || dt <= 0f) return;
        if (reset || transform.position.y < (spawnPoint ? spawnPoint.position.y : initialPosition.y) - fallResetDistance)
        {
            Respawn();
            return;
        }

        Vector3 desiredDirection = CameraRelative(Vector2.ClampMagnitude(input, 1f));
        float inputAmount = desiredDirection.magnitude;
        bool grounded = IsGrounded || character.isGrounded;

        // Turn toward the input at a limited rate. The elephant always travels along its facing.
        float maxTurn = Mathf.Lerp(walkTurnSpeed, runTurnSpeed, RunBlend(speed));
        if (!grounded) maxTurn *= airTurnFactor;
        float yawBefore = transform.eulerAngles.y;
        float alignment = 1f;
        if (inputAmount > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(desiredDirection / inputAmount, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, maxTurn * dt);
            alignment = Vector3.Dot(transform.forward, desiredDirection / inputAmount);
        }
        yawRate = Mathf.DeltaAngle(yawBefore, transform.eulerAngles.y) / dt;
        float targetTurn = Mathf.Clamp(yawRate / Mathf.Max(1f, walkTurnSpeed), -1f, 1f);
        turnAmount = Mathf.Lerp(turnAmount, targetTurn, Smoothing(turnLeanSeconds, dt));

        // Slow down while swinging around so a reversal becomes a tight arc rather than a snap.
        if (grounded)
        {
            float targetSpeed = inputAmount * (run ? runSpeed : walkSpeed);
            targetSpeed *= Mathf.Lerp(reverseSpeedFactor, 1f, Mathf.InverseLerp(-1f, 0.9f, alignment));
            if (alignment < 0.5f) targetSpeed = Mathf.Min(targetSpeed, walkSpeed);
            float rate = targetSpeed > speed ? acceleration : deceleration;
            speed = Mathf.MoveTowards(speed, targetSpeed, rate * dt);
        }

        bool wasGrounded = character.isGrounded && verticalVelocity <= 0f;
        if (wasGrounded) verticalVelocity = -2f;
        float downwardAcceleration = -Mathf.Max(0.1f, Mathf.Abs(gravity));
        if (jump && wasGrounded)
        {
            verticalVelocity = Mathf.Sqrt(-2f * downwardAcceleration * jumpHeight);
            jumpStartY = transform.position.y;
            PeakJumpHeight = 0f;
            trackingJump = true;
            JumpCount++;
        }

        Vector3 before = transform.position;
        float verticalDistance = verticalVelocity * dt + 0.5f * downwardAcceleration * dt * dt;
        verticalVelocity += downwardAcceleration * dt;
        CollisionFlags flags = character.Move(transform.forward * (speed * dt) + Vector3.up * verticalDistance);
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;
        IsGrounded = (character.isGrounded || (flags & CollisionFlags.Below) != 0) && verticalVelocity <= 0f;
        if (IsGrounded) verticalVelocity = -2f;
        Velocity = (transform.position - before) / dt;

        // Pushing into a rock should not build up hidden speed that bursts out later.
        if ((flags & CollisionFlags.Sides) != 0)
            speed = Mathf.Min(speed, Mathf.Max(0f, Vector3.Dot(Velocity, transform.forward)));

        if (trackingJump)
        {
            PeakJumpHeight = Mathf.Max(PeakJumpHeight, transform.position.y - jumpStartY);
            if (IsGrounded) trackingJump = false;
        }
    }

    private Vector3 CameraRelative(Vector2 input)
    {
        Vector3 forward = cameraTransform ? cameraTransform.forward : Vector3.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        return right * input.x + forward * input.y;
    }

    private float RunBlend(float atSpeed) => Mathf.InverseLerp(walkSpeed, runSpeed, atSpeed);

    private static float Smoothing(float seconds, float dt) => 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, seconds));

    private static void ReadInput(out Vector2 movement, out bool run, out bool jump, out bool reset)
    {
        movement = Vector2.zero;
        run = jump = reset = false;
        if (!Application.isFocused) return;
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        movement.x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        movement.y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        run = keyboard.shiftKey.isPressed;
        jump = keyboard.spaceKey.wasPressedThisFrame;
        reset = keyboard.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        movement.x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
        movement.y = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
        run = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        jump = Input.GetKeyDown(KeyCode.Space);
        reset = Input.GetKeyDown(KeyCode.R);
#endif
        movement = Vector2.ClampMagnitude(movement, 1f);
    }

    public void Respawn()
    {
        if (!character) character = GetComponent<CharacterController>();
        bool wasEnabled = character && character.enabled;
        if (wasEnabled) character.enabled = false;
        transform.SetPositionAndRotation(spawnPoint ? spawnPoint.position : initialPosition,
            spawnPoint ? spawnPoint.rotation : initialRotation);
        speed = 0f;
        turnAmount = 0f;
        yawRate = 0f;
        verticalVelocity = 0f;
        Velocity = Vector3.zero;
        IsGrounded = false;
        trackingJump = false;
        if (wasEnabled) character.enabled = true;
        RespawnCount++;
        if (cameraTransform && cameraTransform.TryGetComponent(out ForestElephantCamera follow)) follow.SnapToTarget();
    }

    private void StartAnimation()
    {
        if (animationGraph.IsValid() || !elephantAnimator || !idleClip || !walkClip) return;
        // Missing variants fall back to the straight gait so older scene setups still animate.
        clips[IdleSlot] = idleClip;
        clips[WalkSlot] = walkClip;
        clips[WalkLeftSlot] = walkLeftClip ? walkLeftClip : walkClip;
        clips[WalkRightSlot] = walkRightClip ? walkRightClip : walkClip;
        clips[RunSlot] = runClip ? runClip : walkClip;
        clips[RunLeftSlot] = runLeftClip ? runLeftClip : clips[RunSlot];
        clips[RunRightSlot] = runRightClip ? runRightClip : clips[RunSlot];

        originalAnimatorController = elephantAnimator.runtimeAnimatorController;
        originalRootMotion = elephantAnimator.applyRootMotion;
        originalAnimatorEnabled = elephantAnimator.enabled;
        originalCulling = elephantAnimator.cullingMode;
        if (animationMotionRoot)
        {
            motionLocalPosition = animationMotionRoot.localPosition;
            motionLocalRotation = animationMotionRoot.localRotation;
        }
        elephantAnimator.runtimeAnimatorController = null;
        elephantAnimator.applyRootMotion = false;
        elephantAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        elephantAnimator.enabled = true;
        animationGraph = PlayableGraph.Create("Forest elephant locomotion");
        animationGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        animationMixer = AnimationMixerPlayable.Create(animationGraph, SlotCount);
        for (int i = 0; i < SlotCount; i++)
        {
            playables[i] = AnimationClipPlayable.Create(animationGraph, clips[i]);
            playables[i].SetApplyFootIK(false);
            animationGraph.Connect(playables[i], 0, animationMixer, i);
            weights[i] = i == IdleSlot ? 1f : 0f;
            animationMixer.SetInputWeight(i, weights[i]);
        }
        idleTime = gaitPhase = 0f;
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(animationGraph, "Elephant gait", elephantAnimator);
        output.SetSourcePlayable(animationMixer);
        animationGraph.Play();
    }

    /// <summary>Blend weights the mixer is moving toward, for the given speed and turn amount.</summary>
    public void TargetWeights(float atSpeed, float turn, float[] result)
    {
        float move = Mathf.Clamp01(atSpeed / Mathf.Max(0.01f, walkSpeed));
        float runBlend = RunBlend(atSpeed);
        float left = Mathf.Clamp01(-turn), right = Mathf.Clamp01(turn), straight = 1f - left - right;
        float walkGroup = move * (1f - runBlend), runGroup = move * runBlend;
        result[IdleSlot] = 1f - move;
        result[WalkSlot] = walkGroup * straight;
        result[WalkLeftSlot] = walkGroup * left;
        result[WalkRightSlot] = walkGroup * right;
        result[RunSlot] = runGroup * straight;
        result[RunLeftSlot] = runGroup * left;
        result[RunRightSlot] = runGroup * right;
    }

    public float GetAnimationWeight(int slot) => weights[slot];

    /// <summary>Advances and evaluates the blend. Public so editor validation can drive it.</summary>
    public void UpdateAnimation(float dt)
    {
        if (!animationGraph.IsValid()) return;
        // Turning on the spot still steps the feet, as if walking a small circle.
        float pivotSpeed = Mathf.Abs(yawRate) * Mathf.Deg2Rad * pivotRadius;
        float gaitSpeed = Mathf.Max(speed, IsGrounded ? Mathf.Min(pivotSpeed, walkSpeed) : 0f);
        // The source has no jump clip. Hold the current pose while airborne.
        if (IsGrounded)
        {
            float stride = Mathf.Lerp(walkStrideLength, runStrideLength, RunBlend(gaitSpeed));
            gaitPhase = Mathf.Repeat(gaitPhase + gaitSpeed * dt / Mathf.Max(0.01f, stride), 1f);
            idleTime = Mathf.Repeat(idleTime + dt, idleClip.length);
            TargetWeights(gaitSpeed, turnAmount, targetWeights);
            float blend = Smoothing(animationBlendSeconds, dt);
            for (int i = 0; i < SlotCount; i++) weights[i] = Mathf.Lerp(weights[i], targetWeights[i], blend);
        }

        float total = 0f;
        for (int i = 0; i < SlotCount; i++) total += weights[i];
        for (int i = 0; i < SlotCount; i++)
        {
            float phase = i >= RunSlot ? Mathf.Repeat(gaitPhase + runPhaseOffset, 1f) : gaitPhase;
            playables[i].SetTime(i == IdleSlot ? idleTime : phase * clips[i].length);
            animationMixer.SetInputWeight(i, total > 0.0001f ? weights[i] / total : (i == IdleSlot ? 1f : 0f));
        }
        animationGraph.Evaluate(0f);
        // Imported clips can still move this node even with root motion disabled.
        if (animationMotionRoot)
        {
            animationMotionRoot.localPosition = motionLocalPosition;
            animationMotionRoot.localRotation = motionLocalRotation;
        }
    }

    private void OnDisable()
    {
        speed = 0f;
        Velocity = Vector3.zero;
        if (!animationGraph.IsValid()) return;
        animationGraph.Destroy();
        if (elephantAnimator)
        {
            elephantAnimator.runtimeAnimatorController = originalAnimatorController;
            elephantAnimator.applyRootMotion = originalRootMotion;
            elephantAnimator.enabled = originalAnimatorEnabled;
            elephantAnimator.cullingMode = originalCulling;
        }
        if (animationMotionRoot)
        {
            animationMotionRoot.localPosition = motionLocalPosition;
            animationMotionRoot.localRotation = motionLocalRotation;
        }
    }
}
