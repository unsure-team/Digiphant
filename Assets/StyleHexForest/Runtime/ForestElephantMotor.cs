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
    public AnimationClip idleClip;
    public AnimationClip walkClip;

    [Min(0.1f)] public float moveSpeed = 4f;
    [Min(0.1f)] public float acceleration = 16f;
    [Min(0.1f)] public float turnSpeed = 540f;
    [Min(0.1f)] public float jumpHeight = 1.2f;
    public float gravity = -20f;
    [Min(1f)] public float fallResetDistance = 30f;
    [Min(0.01f)] public float animationBlendSeconds = 0.18f;

    public bool IsGrounded { get; private set; }
    public Vector3 Velocity { get; private set; }
    public int JumpCount { get; private set; }
    public int RespawnCount { get; private set; }
    public float PeakJumpHeight { get; private set; }
    public bool AnimationActive => animationGraph.IsValid();

    private CharacterController character;
    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private float jumpStartY;
    private bool trackingJump;
    private PlayableGraph animationGraph;
    private AnimationMixerPlayable animationMixer;
    private AnimationClipPlayable idlePlayable;
    private AnimationClipPlayable walkPlayable;
    private float cycle;
    private float walkWeight;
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
        if (!character || !character.enabled) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        if (dt <= 0f) return;

        ReadInput(out Vector2 input, out bool jump, out bool reset);
        if (reset || transform.position.y < (spawnPoint ? spawnPoint.position.y : initialPosition.y) - fallResetDistance)
        {
            Respawn();
            return;
        }

        Vector3 forward = cameraTransform ? cameraTransform.forward : Vector3.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 desiredDirection = right * input.x + forward * input.y;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desiredDirection * moveSpeed, acceleration * dt);
        if (desiredDirection.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(desiredDirection, Vector3.up), turnSpeed * dt);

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
        CollisionFlags flags = character.Move(horizontalVelocity * dt + Vector3.up * verticalDistance);
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f;
        IsGrounded = (character.isGrounded || (flags & CollisionFlags.Below) != 0) && verticalVelocity <= 0f;
        if (IsGrounded) verticalVelocity = -2f;
        Velocity = (transform.position - before) / dt;

        if (trackingJump)
        {
            PeakJumpHeight = Mathf.Max(PeakJumpHeight, transform.position.y - jumpStartY);
            if (IsGrounded) trackingJump = false;
        }
    }

    private static void ReadInput(out Vector2 movement, out bool jump, out bool reset)
    {
        movement = Vector2.zero;
        jump = reset = false;
        if (!Application.isFocused) return;
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        movement.x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        movement.y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        jump = keyboard.spaceKey.wasPressedThisFrame;
        reset = keyboard.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        movement.x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
        movement.y = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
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
        horizontalVelocity = Vector3.zero;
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
        animationMixer = AnimationMixerPlayable.Create(animationGraph, 2);
        idlePlayable = AnimationClipPlayable.Create(animationGraph, idleClip);
        walkPlayable = AnimationClipPlayable.Create(animationGraph, walkClip);
        idlePlayable.SetApplyFootIK(false);
        walkPlayable.SetApplyFootIK(false);
        animationGraph.Connect(idlePlayable, 0, animationMixer, 0);
        animationGraph.Connect(walkPlayable, 0, animationMixer, 1);
        animationMixer.SetInputWeight(0, 1f);
        animationMixer.SetInputWeight(1, 0f);
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(animationGraph, "Elephant gait", elephantAnimator);
        output.SetSourcePlayable(animationMixer);
        animationGraph.Play();
    }

    private void LateUpdate()
    {
        if (!animationGraph.IsValid()) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        float speed = new Vector2(Velocity.x, Velocity.z).magnitude;
        // The source has no jumping clip. Hold the current gait while airborne.
        if (IsGrounded)
        {
            float targetWeight = Mathf.Clamp01(speed / Mathf.Max(0.1f, moveSpeed));
            walkWeight = Mathf.Lerp(walkWeight, targetWeight,
                1f - Mathf.Exp(-dt / Mathf.Max(0.01f, animationBlendSeconds)));
            float duration = Mathf.Lerp(idleClip.length, walkClip.length, walkWeight);
            cycle = Mathf.Repeat(cycle + dt / Mathf.Max(0.01f, duration), 1f);
        }
        idlePlayable.SetTime(cycle * idleClip.length);
        walkPlayable.SetTime(cycle * walkClip.length);
        animationMixer.SetInputWeight(0, 1f - walkWeight);
        animationMixer.SetInputWeight(1, walkWeight);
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
        horizontalVelocity = Vector3.zero;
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
