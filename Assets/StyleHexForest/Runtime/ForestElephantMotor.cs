using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Tank-style elephant controls: W walks forward (Shift runs), S walks backward without turning,
/// A/D turn, including a full turn on the spot. Gait clips are blended by speed and turn rate, and
/// the spine, neck and head are bent procedurally so turns read clearly on the body.
/// </summary>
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
    public AnimationClip backwardClip;
    public AnimationClip turnLeftClip;
    public AnimationClip turnRightClip;

    [Header("Speed (W walks, Shift+W runs, S backs up)")]
    [Tooltip("Root-motion walk clip covers 2.5 m in 2.133 s.")]
    [Min(0.1f)] public float walkSpeed = 1.17f;
    [Tooltip("Root-motion run clip covers 3.0 m in 0.8 s.")]
    [Min(0.1f)] public float runSpeed = 3.75f;
    [Tooltip("Root-motion backward clip covers 2.5 m in 2.133 s.")]
    [Min(0.1f)] public float backwardSpeed = 1.17f;
    [Min(0.1f)] public float acceleration = 2.5f;
    [Min(0.1f)] public float deceleration = 4f;
    [Tooltip("Distance covered by one walk or backward cycle. Drives playback rate so the feet match the ground.")]
    [Min(0.1f)] public float walkStrideLength = 2.5f;
    [Min(0.1f)] public float runStrideLength = 3f;
    [Tooltip("Run clips start at a different point in the step cycle than walk clips. This shift lines the legs up so walk-run blends do not scissor.")]
    [Range(0f, 1f)] public float runPhaseOffset = 0.78f;

    [Header("Turning (A/D)")]
    [Tooltip("Degrees per second when turning on the spot.")]
    [Min(1f)] public float inPlaceTurnSpeed = 50f;
    [Min(1f)] public float walkTurnSpeed = 80f;
    [Min(1f)] public float runTurnSpeed = 60f;
    [Tooltip("How quickly the turn rate builds up and dies away, in degrees per second squared.")]
    [Min(1f)] public float turnAcceleration = 240f;
    [Tooltip("Degrees the turn-on-the-spot clips rotate per cycle.")]
    [Min(1f)] public float turnClipDegreesPerCycle = 40f;

    [Header("Body bend")]
    [Tooltip("Total sideways bend from hips to head at full turn, in degrees.")]
    [Range(0f, 60f)] public float maxBodyBend = 20f;
    [Tooltip("Lean into the turn at full run, in degrees.")]
    [Range(0f, 20f)] public float maxBodyLean = 6f;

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
    /// <summary>Signed forward speed; negative while backing up.</summary>
    public float Speed => speed;
    public float YawRate => yawRate;
    public float TurnAmount => turnAmount;
    public float GaitPhase => gaitPhase;
    public int JumpCount { get; private set; }
    public int RespawnCount { get; private set; }
    public float PeakJumpHeight { get; private set; }
    public bool AnimationActive => animationGraph.IsValid();

    // Mixer input order.
    public const int IdleSlot = 0, WalkSlot = 1, WalkLeftSlot = 2, WalkRightSlot = 3,
        RunSlot = 4, RunLeftSlot = 5, RunRightSlot = 6, BackwardSlot = 7,
        TurnLeftSlot = 8, TurnRightSlot = 9, SlotCount = 10;

    // Hips to head. Each share of the bend is added on top of its parent's, so the body curves.
    static readonly string[] BendBoneNames =
        { "elephant_Spine1_bone", "elephant_Spine2_bone", "elephant_Spine3_bone", "elephant_Neck_bone", "elephant_Head_bone" };
    static readonly float[] BendShares = { 0.25f, 0.25f, 0.25f, 0.15f, 0.1f };
    static readonly float[] LeanShares = { 0.4f, 0.3f, 0.3f, 0f, 0f };

    private CharacterController character;
    private float speed;
    private float yawRate;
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
    private readonly Transform[] bendBones = new Transform[BendBoneNames.Length];
    private float idleTime;
    private float gaitPhase;
    private float turnPhase;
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

    /// <summary>
    /// One movement step. input.x turns (D is positive), input.y drives forward/backward.
    /// Public so editor validation can drive it without keyboard input.
    /// </summary>
    public void Simulate(Vector2 input, bool run, bool jump, bool reset, float dt)
    {
        if (!character || !character.enabled || dt <= 0f) return;
        if (reset || transform.position.y < (spawnPoint ? spawnPoint.position.y : initialPosition.y) - fallResetDistance)
        {
            Respawn();
            return;
        }

        float steer = Mathf.Clamp(input.x, -1f, 1f);
        float throttle = Mathf.Clamp(input.y, -1f, 1f);
        bool grounded = IsGrounded || character.isGrounded;

        if (grounded)
        {
            float targetSpeed = throttle > 0f ? throttle * (run ? runSpeed : walkSpeed) : throttle * backwardSpeed;
            bool speedingUp = Mathf.Abs(targetSpeed) > Mathf.Abs(speed) && targetSpeed * speed >= 0f;
            speed = Mathf.MoveTowards(speed, targetSpeed, (speedingUp ? acceleration : deceleration) * dt);
        }

        // Turn rate eases in and out so the body never snaps to a new heading.
        float maxTurn = CurrentMaxTurn();
        if (!grounded) maxTurn *= airTurnFactor;
        yawRate = Mathf.MoveTowards(yawRate, steer * maxTurn, turnAcceleration * dt);
        transform.Rotate(0f, yawRate * dt, 0f, Space.World);
        float targetTurn = Mathf.Clamp(yawRate / Mathf.Max(1f, CurrentMaxTurn()), -1f, 1f);
        turnAmount = Mathf.Lerp(turnAmount, targetTurn, Smoothing(turnLeanSeconds, dt));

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
        {
            float moved = Vector3.Dot(Velocity, transform.forward) * Mathf.Sign(speed);
            speed = Mathf.Sign(speed) * Mathf.Min(Mathf.Abs(speed), Mathf.Max(0f, moved));
        }

        if (trackingJump)
        {
            PeakJumpHeight = Mathf.Max(PeakJumpHeight, transform.position.y - jumpStartY);
            if (IsGrounded) trackingJump = false;
        }
    }

    private float CurrentMaxTurn()
    {
        float forward = Mathf.Max(0f, speed);
        float moving = Mathf.Clamp01(Mathf.Abs(speed) / walkSpeed);
        float travelling = Mathf.Lerp(walkTurnSpeed, runTurnSpeed, RunBlend(forward));
        return Mathf.Lerp(inPlaceTurnSpeed, travelling, moving);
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
    }

    public void Respawn()
    {
        if (!character) character = GetComponent<CharacterController>();
        bool wasEnabled = character && character.enabled;
        if (wasEnabled) character.enabled = false;
        transform.SetPositionAndRotation(spawnPoint ? spawnPoint.position : initialPosition,
            spawnPoint ? spawnPoint.rotation : initialRotation);
        speed = 0f;
        yawRate = 0f;
        turnAmount = 0f;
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
        // Missing variants fall back to the nearest clip so older scene setups still animate.
        clips[IdleSlot] = idleClip;
        clips[WalkSlot] = walkClip;
        clips[WalkLeftSlot] = walkLeftClip ? walkLeftClip : walkClip;
        clips[WalkRightSlot] = walkRightClip ? walkRightClip : walkClip;
        clips[RunSlot] = runClip ? runClip : walkClip;
        clips[RunLeftSlot] = runLeftClip ? runLeftClip : clips[RunSlot];
        clips[RunRightSlot] = runRightClip ? runRightClip : clips[RunSlot];
        clips[BackwardSlot] = backwardClip ? backwardClip : walkClip;
        clips[TurnLeftSlot] = turnLeftClip ? turnLeftClip : clips[WalkLeftSlot];
        clips[TurnRightSlot] = turnRightClip ? turnRightClip : clips[WalkRightSlot];

        Transform[] bones = elephantAnimator.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < BendBoneNames.Length; i++)
            bendBones[i] = System.Array.Find(bones, b => b.name == BendBoneNames[i]);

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
        idleTime = gaitPhase = turnPhase = 0f;
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(animationGraph, "Elephant gait", elephantAnimator);
        output.SetSourcePlayable(animationMixer);
        animationGraph.Play();
    }

    /// <summary>Blend weights the mixer moves toward for a signed speed and a turn amount in [-1, 1].</summary>
    public void TargetWeights(float atSpeed, float turn, float[] result)
    {
        float forward = Mathf.Clamp01(Mathf.Max(0f, atSpeed) / Mathf.Max(0.01f, walkSpeed));
        float backward = Mathf.Clamp01(Mathf.Max(0f, -atSpeed) / Mathf.Max(0.01f, backwardSpeed));
        float still = Mathf.Max(0f, 1f - forward - backward);
        float runBlend = RunBlend(atSpeed);
        float left = Mathf.Clamp01(-turn), right = Mathf.Clamp01(turn), straight = 1f - left - right;
        float walkGroup = forward * (1f - runBlend), runGroup = forward * runBlend;
        result[IdleSlot] = still * straight;
        result[TurnLeftSlot] = still * left;
        result[TurnRightSlot] = still * right;
        result[WalkSlot] = walkGroup * straight;
        result[WalkLeftSlot] = walkGroup * left;
        result[WalkRightSlot] = walkGroup * right;
        result[RunSlot] = runGroup * straight;
        result[RunLeftSlot] = runGroup * left;
        result[RunRightSlot] = runGroup * right;
        result[BackwardSlot] = backward;
    }

    public float GetAnimationWeight(int slot) => weights[slot];

    /// <summary>Advances and evaluates the blend, then bends the body. Public so editor validation can drive it.</summary>
    public void UpdateAnimation(float dt)
    {
        if (!animationGraph.IsValid()) return;
        // The source has no jump clip. Hold the current pose while airborne.
        if (IsGrounded)
        {
            float travel = Mathf.Abs(speed);
            float stride = speed > 0f ? Mathf.Lerp(walkStrideLength, runStrideLength, RunBlend(speed)) : walkStrideLength;
            gaitPhase = Mathf.Repeat(gaitPhase + travel * dt / Mathf.Max(0.01f, stride), 1f);
            turnPhase = Mathf.Repeat(turnPhase + Mathf.Abs(yawRate) * dt / turnClipDegreesPerCycle, 1f);
            idleTime = Mathf.Repeat(idleTime + dt, idleClip.length);
            TargetWeights(speed, turnAmount, targetWeights);
            float blend = Smoothing(animationBlendSeconds, dt);
            for (int i = 0; i < SlotCount; i++) weights[i] = Mathf.Lerp(weights[i], targetWeights[i], blend);
        }

        float total = 0f;
        for (int i = 0; i < SlotCount; i++) total += weights[i];
        for (int i = 0; i < SlotCount; i++)
        {
            float phase = i == TurnLeftSlot || i == TurnRightSlot ? turnPhase
                : i >= RunSlot && i <= RunRightSlot ? Mathf.Repeat(gaitPhase + runPhaseOffset, 1f)
                : gaitPhase;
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
        ApplyBodyBend();
    }

    // The clips only curve the body slightly, so add a sideways bend from hips to head and a lean into the turn.
    private void ApplyBodyBend()
    {
        float bend = turnAmount * maxBodyBend;
        float lean = -turnAmount * maxBodyLean * Mathf.Clamp01(Mathf.Max(0f, speed) / runSpeed);
        if (Mathf.Abs(bend) < 0.01f && Mathf.Abs(lean) < 0.01f) return;
        Vector3 up = transform.up, forward = transform.forward;
        for (int i = 0; i < bendBones.Length; i++)
        {
            Transform bone = bendBones[i];
            if (!bone) continue;
            bone.rotation = Quaternion.AngleAxis(bend * BendShares[i], up)
                * Quaternion.AngleAxis(lean * LeanShares[i], forward) * bone.rotation;
        }
    }

    private void OnDisable()
    {
        speed = 0f;
        yawRate = 0f;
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
