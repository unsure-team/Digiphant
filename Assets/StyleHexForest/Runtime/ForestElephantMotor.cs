using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.InputSystem;
using UnityEngine.Playables;

public enum ElephantAction { None, Eat, Drink, Trumpet, Attack, LieDown, Sleeping, GettingUp }

/// <summary>
/// Tank-style elephant controls: W walks forward (Shift runs), S walks backward without turning,
/// A/D turn, including a full turn on the spot. Gait clips are blended by speed and turn rate, and
/// the spine, neck and head are bent procedurally so turns read clearly on the body.
/// Action keys play eat, drink, trumpet, attack, and lie down / get up. All keys can be remapped in the Inspector.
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

    [Header("Action clips")]
    public AnimationClip eatClip;
    public AnimationClip drinkClip;
    public AnimationClip trumpetClip;
    public AnimationClip attackClip;
    public AnimationClip layClip;
    public AnimationClip sleepClip;
    public AnimationClip getUpClip;

    [Header("Keys")]
    public Key forwardKey = Key.W;
    public Key backwardKey = Key.S;
    public Key turnLeftKey = Key.A;
    public Key turnRightKey = Key.D;
    public Key runKey = Key.LeftShift;
    public Key jumpKey = Key.Space;
    public Key respawnKey = Key.R;
    public Key eatKey = Key.E;
    public Key drinkKey = Key.Q;
    public Key trumpetKey = Key.T;
    public Key attackKey = Key.F;
    public Key lieDownKey = Key.C;
    [Tooltip("Shows or hides the on-screen key list.")]
    public Key keyHintsKey = Key.H;
    public bool showKeyHints = true;

    [Header("Speed (W walks, Shift+W runs, S backs up)")]
    [Tooltip("As authored, the walk clip covers 2.5 m in 2.133 s (1.17 m/s). Faster speeds play the steps faster; the feet stay planted.")]
    [Min(0.1f)] public float walkSpeed = 1.4f;
    [Tooltip("As authored, the run clip covers 3.0 m in 0.8 s (3.75 m/s).")]
    [Min(0.1f)] public float runSpeed = 4.5f;
    [Tooltip("As authored, the backward clip covers 2.5 m in 2.133 s (1.17 m/s).")]
    [Min(0.1f)] public float backwardSpeed = 1.3f;
    [Min(0.1f)] public float acceleration = 3f;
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

    [Header("Obstacles")]
    [Tooltip("Keep going when brushing rocks and trees: slide along them and steer gently around what is straight ahead.")]
    public bool slideAroundObstacles = true;
    [Tooltip("How far ahead of the body (metres) obstacles start to steer the elephant. Grows a little with speed.")]
    [Min(0f)] public float obstacleLookAhead = 1.2f;
    [Tooltip("Fastest the elephant turns by itself to get around an obstacle, in degrees per second.")]
    [Min(0f)] public float obstacleTurnSpeed = 70f;
    [Tooltip("Below this fraction of its speed actually covered, the elephant counts as stuck and its speed drops to match.")]
    [Range(0f, 1f)] public float stuckSpeedRatio = 0.3f;

    [Header("Jump")]
    [Min(0.1f)] public float jumpHeight = 1.2f;
    public float gravity = -20f;
    [Range(0f, 1f)] public float airTurnFactor = 0.3f;
    [Min(1f)] public float fallResetDistance = 30f;

    [Header("Animation")]
    [Min(0.01f)] public float animationBlendSeconds = 0.2f;
    [Min(0.01f)] public float turnLeanSeconds = 0.25f;
    [Tooltip("Cross-fade time into and out of action clips.")]
    [Min(0.01f)] public float actionFadeSeconds = 0.35f;
    [Tooltip("Actions requested while moving wait until the elephant is slower than this.")]
    [Min(0f)] public float actionStartSpeed = 0.05f;
    [Tooltip("Eat without stopping: while walking or turning, the legs keep walking and only the neck, head and trunk eat.")]
    public bool eatWhileMoving = true;
    [Tooltip("Trumpet without stopping: while walking or turning, the legs keep walking and only the neck, head and trunk " +
             "trumpet. Standing still, the whole body trumpets as before.")]
    public bool trumpetWhileMoving = false;
    [Tooltip("Seconds to blend eating between the whole body (standing) and the neck, head and trunk (moving).")]
    [Min(0.01f)] public float eatBodyBlendSeconds = 0.3f;

    public bool IsGrounded { get; private set; }
    public Vector3 Velocity { get; private set; }
    /// <summary>Signed forward speed; negative while backing up.</summary>
    public float Speed => speed;
    public float YawRate => yawRate;
    public float TurnAmount => turnAmount;
    public float GaitPhase => gaitPhase;
    public ElephantAction CurrentAction => action;
    public ElephantAction PendingAction => pendingAction;
    /// <summary>Overall weight of the playing action, 0 to 1, whether whole-body or upper-body.</summary>
    public float ActionWeight => actionWeight;
    /// <summary>Weight of action clips on the whole body (legs included) against locomotion.</summary>
    public float FullBodyActionWeight => fullBodyWeight;
    /// <summary>Weight of the eat clip on the neck, head and trunk only, used while eating on the move.</summary>
    public float UpperBodyActionWeight => upperBodyWeight;
    /// <summary>True while the current action lets the elephant keep walking and turning.</summary>
    public bool ActionAllowsMovement => AllowsMovement(action);
    /// <summary>Number of bones driven by the eat clip while moving (neck and everything below it).</summary>
    public int UpperBodyBoneCount { get; private set; }
    public int JumpCount { get; private set; }
    /// <summary>Turn rate (degrees per second) the elephant adds by itself to get around an obstacle.</summary>
    public float ObstacleTurnRate => obstacleTurnRate;
    /// <summary>True while an obstacle ahead is steering the elephant.</summary>
    public bool AvoidingObstacle { get; private set; }
    public int RespawnCount { get; private set; }
    public float PeakJumpHeight { get; private set; }
    public bool AnimationActive => animationGraph.IsValid();

    // Locomotion mixer input order.
    public const int IdleSlot = 0, WalkSlot = 1, WalkLeftSlot = 2, WalkRightSlot = 3,
        RunSlot = 4, RunLeftSlot = 5, RunRightSlot = 6, BackwardSlot = 7,
        TurnLeftSlot = 8, TurnRightSlot = 9, SlotCount = 10;
    // Action mixer input order.
    const int EatSlot = 0, DrinkSlot = 1, TrumpetSlot = 2, AttackSlot = 3, LaySlot = 4, SleepSlot = 5, GetUpSlot = 6, ActionSlotCount = 7;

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
    private AnimationMixerPlayable rootMixer;
    private AnimationMixerPlayable animationMixer;
    private AnimationMixerPlayable actionMixer;
    private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[SlotCount];
    private readonly AnimationClip[] clips = new AnimationClip[SlotCount];
    private readonly float[] weights = new float[SlotCount];
    private readonly float[] targetWeights = new float[SlotCount];
    private readonly AnimationClipPlayable[] actionPlayables = new AnimationClipPlayable[ActionSlotCount];
    private readonly AnimationClip[] actionClips = new AnimationClip[ActionSlotCount];
    private readonly float[] actionWeights = new float[ActionSlotCount];
    private readonly float[] actionTimes = new float[ActionSlotCount];
    private readonly Transform[] bendBones = new Transform[BendBoneNames.Length];
    private float idleTime;
    private float gaitPhase;
    private float turnPhase;
    private ElephantAction action;
    private ElephantAction pendingAction;
    private float actionWeight;
    private float fullBodyWeight;
    private float upperBodyWeight;
    private float eatMoving;
    private AnimationLayerMixerPlayable layerMixer;
    private AnimationClipPlayable upperEatPlayable;
    private AnimationClipPlayable upperTrumpetPlayable;
    private AnimationMixerPlayable upperMixer; // eat and trumpet clips for the neck/head/trunk layer
    private bool wasHoldingMove;
    private float obstacleTurnRate;
    private float obstacleSide;
    private float obstacleSideUntil;
    private float obstacleClock;
    private bool hasIntendedHeading;
    private float intendedHeading;
    private readonly RaycastHit[] obstacleHits = new RaycastHit[16];
    private Vector3 motionLocalPosition;
    private Quaternion motionLocalRotation;
    private RuntimeAnimatorController originalAnimatorController;
    private bool originalRootMotion;
    private bool originalAnimatorEnabled;
    private AnimatorCullingMode originalCulling;
    private GUIStyle hintStyle;
    private ForestElephantCamera hintCamera;
    private bool hintCameraSearched;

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
        Keyboard keyboard = Application.isFocused && !InputLocked ? Keyboard.current : null;
        Vector2 input = Vector2.zero;
        bool run = false, jump = false, reset = false;
        if (keyboard != null)
        {
            input.x = (Held(keyboard, turnRightKey) ? 1f : 0f) - (Held(keyboard, turnLeftKey) ? 1f : 0f);
            input.y = (Held(keyboard, forwardKey) ? 1f : 0f) - (Held(keyboard, backwardKey) ? 1f : 0f);
            run = Held(keyboard, runKey);
            jump = Pressed(keyboard, jumpKey);
            reset = Pressed(keyboard, respawnKey);
            if (Pressed(keyboard, eatKey)) RequestAction(ElephantAction.Eat);
            if (Pressed(keyboard, drinkKey)) RequestAction(ElephantAction.Drink);
            if (Pressed(keyboard, trumpetKey)) RequestAction(ElephantAction.Trumpet);
            if (Pressed(keyboard, attackKey)) RequestAction(ElephantAction.Attack);
            if (Pressed(keyboard, lieDownKey)) RequestAction(ElephantAction.LieDown);
            if (Pressed(keyboard, keyHintsKey)) showKeyHints = !showKeyHints;
        }
        // Other input sources (camera body control) add to the keyboard, like a second gamepad.
        if (!InputLocked)
        {
            input += ExternalMove;
            run |= ExternalRun;
        }
        Simulate(input, run, jump, reset, dt);
    }

    /// <summary>
    /// While true the elephant ignores the keyboard, <see cref="ExternalMove"/> and <see cref="RequestAction"/>,
    /// and hides its key hints, for example while a title menu is up. Gravity and animation keep running.
    /// </summary>
    public bool InputLocked { get; set; }

    /// <summary>True while the elephant lies down, sleeps or gets up.</summary>
    public bool IsLyingDown => action == ElephantAction.LieDown || action == ElephantAction.Sleeping || action == ElephantAction.GettingUp;

    /// <summary>
    /// Puts the elephant straight into its sleeping loop with no lie-down clip and no fade, for a game that opens on a
    /// sleeping elephant. Call it after Start, because Start respawns the elephant and clears its action.
    /// </summary>
    public void StartAsleep()
    {
        pendingAction = ElephantAction.None;
        StartAction(ElephantAction.Sleeping);
        if (action != ElephantAction.Sleeping) return;
        for (int i = 0; i < ActionSlotCount; i++) actionWeights[i] = i == SleepSlot ? 1f : 0f;
        actionWeight = fullBodyWeight = 1f;
        upperBodyWeight = 0f;
    }

    /// <summary>Gets a lying or sleeping elephant up with the get-up clip. Returns false if it is not lying down.</summary>
    public bool WakeUp()
    {
        if (action != ElephantAction.LieDown && action != ElephantAction.Sleeping) return false;
        pendingAction = ElephantAction.None;
        StartAction(ElephantAction.GettingUp);
        return action == ElephantAction.GettingUp;
    }

    /// <summary>
    /// Movement from another input source, added to the keyboard every frame until changed:
    /// x turns (right positive), y drives forward/backward, both -1..1. Set it before this Update runs.
    /// </summary>
    public Vector2 ExternalMove { get; set; }
    /// <summary>Run while <see cref="ExternalMove"/> drives forward.</summary>
    public bool ExternalRun { get; set; }

    private static bool Held(Keyboard keyboard, Key key) => key != Key.None && keyboard[key].isPressed;
    private static bool Pressed(Keyboard keyboard, Key key) => key != Key.None && keyboard[key].wasPressedThisFrame;

    private void LateUpdate() => UpdateAnimation(Mathf.Min(Time.deltaTime, 0.1f));

    /// <summary>
    /// Asks for an action. LieDown toggles: it lies the elephant down, or gets it up if it is already down.
    /// A moving elephant first slows to a stop. Pressing the key of the playing action again stops it early.
    /// </summary>
    public void RequestAction(ElephantAction requested)
    {
        if (InputLocked) return;
        if (requested == ElephantAction.None || requested == ElephantAction.Sleeping || requested == ElephantAction.GettingUp) return;
        if (action == ElephantAction.LieDown || action == ElephantAction.Sleeping)
        {
            if (requested == ElephantAction.LieDown) StartAction(ElephantAction.GettingUp);
            return;
        }
        if (action == ElephantAction.GettingUp) return;
        if (action == requested) { action = ElephantAction.None; return; }
        if (ActionSlot(requested) >= 0 && !actionClips[ActionSlot(requested)]) return;
        pendingAction = requested;
    }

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
        bool holdingMove = Mathf.Abs(steer) > 0.01f || Mathf.Abs(throttle) > 0.01f;
        // Only a fresh key press interrupts an action, so a key still held from before does not cancel it at once.
        bool startedMoving = (holdingMove && !wasHoldingMove) || jump;
        wasHoldingMove = holdingMove;
        bool grounded = IsGrounded || character.isGrounded;

        // Lying down: a movement key gets the elephant up first. Standing actions stop when the player moves.
        if (action == ElephantAction.LieDown || action == ElephantAction.Sleeping || action == ElephantAction.GettingUp)
        {
            if (startedMoving && action != ElephantAction.GettingUp) StartAction(ElephantAction.GettingUp);
            steer = throttle = 0f;
            jump = run = false;
        }
        else if (AllowsMovement(action))
        {
            // Eating on the move: keep walking and turning. Only a jump stops it.
            if (jump) action = ElephantAction.None;
        }
        else if (action != ElephantAction.None)
        {
            if (startedMoving) action = ElephantAction.None;
            else { steer = throttle = 0f; jump = false; }
        }
        else if (startedMoving) pendingAction = ElephantAction.None;

        // Eating on the move starts straight away; other actions wait for the elephant to come to rest.
        if (pendingAction != ElephantAction.None && AllowsMovement(pendingAction) && grounded)
        {
            StartAction(pendingAction);
            pendingAction = ElephantAction.None;
        }
        else if (pendingAction != ElephantAction.None)
        {
            steer = throttle = 0f;
            jump = false;
            if (grounded && Mathf.Abs(speed) <= actionStartSpeed && Mathf.Abs(yawRate) < 1f)
            {
                StartAction(pendingAction);
                pendingAction = ElephantAction.None;
            }
        }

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
        // Obstacle ahead: add a gentle turn toward the side with more room. The player's own steering wins.
        float obstacleTarget = grounded ? ObstacleSteering(throttle, steer, dt) : 0f;
        obstacleTurnRate = Mathf.MoveTowards(obstacleTurnRate, obstacleTarget, turnAcceleration * dt);
        transform.Rotate(0f, (yawRate + obstacleTurnRate) * dt, 0f, Space.World);
        float targetTurn = Mathf.Clamp((yawRate + obstacleTurnRate) / Mathf.Max(1f, CurrentMaxTurn()), -1f, 1f);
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

        // Pushing into a rock should not build up hidden speed that bursts out later. When sliding along an obstacle
        // the elephant keeps its speed; it only drops to what is actually covered once it is properly stuck.
        if ((flags & CollisionFlags.Sides) != 0)
        {
            if (slideAroundObstacles)
            {
                float covered = new Vector3(Velocity.x, 0f, Velocity.z).magnitude;
                if (covered < Mathf.Abs(speed) * stuckSpeedRatio) speed = Mathf.Sign(speed) * covered;
            }
            else
            {
                float moved = Vector3.Dot(Velocity, transform.forward) * Mathf.Sign(speed);
                speed = Mathf.Sign(speed) * Mathf.Min(Mathf.Abs(speed), Mathf.Max(0f, moved));
            }
        }

        if (trackingJump)
        {
            PeakJumpHeight = Mathf.Max(PeakJumpHeight, transform.position.y - jumpStartY);
            if (IsGrounded) trackingJump = false;
        }
    }

    // Sweeps the body forward. If a wall-like collider is near, returns a turn rate that rotates the heading toward
    // the obstacle's surface on the side that is already closer (or has more room, when hitting it straight on), so
    // the character controller can slide along it. Things low enough to step over are ignored.
    private float ObstacleSteering(float throttle, float steer, float dt)
    {
        obstacleClock += dt;
        AvoidingObstacle = false;
        // Steering or stopping hands control back to the player: forget the course to return to.
        if (Mathf.Abs(steer) > 0.01f || throttle <= 0.01f) hasIntendedHeading = false;
        if (!slideAroundObstacles || throttle <= 0.01f || !character) return 0f;
        Vector3 up = transform.up;
        Vector3 forward = transform.forward;
        float radius = character.radius * 0.95f;
        Vector3 center = transform.TransformPoint(character.center);
        float half = Mathf.Max(0f, character.height * 0.5f - character.radius);
        Vector3 top = center + up * half;
        Vector3 bottom = center - up * half + up * character.stepOffset;
        if (Vector3.Dot(bottom - top, up) > 0f) bottom = top;
        float lookAhead = obstacleLookAhead + Mathf.Max(0f, speed) * 0.4f;
        int count = Physics.CapsuleCastNonAlloc(bottom, top, radius, forward, obstacleHits, lookAhead, ~0, QueryTriggerInteraction.Ignore);
        float bestDistance = float.MaxValue;
        Vector3 normal = Vector3.zero;
        Collider blocker = null;
        Vector3 blockerPoint = center + forward * radius;
        float walkableY = Mathf.Cos(character.slopeLimit * Mathf.Deg2Rad);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = obstacleHits[i];
            if (!hit.collider || hit.collider == character || hit.collider.transform.IsChildOf(transform)) continue;
            Vector3 n = hit.distance > 0f ? hit.normal : -forward; // a cast that starts touching reports no normal
            if (Vector3.Dot(n, up) >= walkableY) continue; // ground or a ramp it can walk up
            if (hit.distance < bestDistance)
            {
                bestDistance = hit.distance; normal = n; blocker = hit.collider;
                blockerPoint = hit.distance > 0f ? hit.point : center + forward * radius;
            }
        }
        Vector3 flatNormal = blocker ? Vector3.ProjectOnPlane(normal, up) : Vector3.zero;
        float headOn = flatNormal.sqrMagnitude > 1e-4f ? Mathf.Clamp01(-Vector3.Dot(forward, flatNormal.normalized)) : 0f;
        if (headOn < 0.05f) return ReturnToCourse(); // clear ahead or only grazing (the controller slides along it)
        flatNormal.Normalize();
        if (!hasIntendedHeading && Mathf.Abs(steer) <= 0.01f)
        {
            intendedHeading = transform.eulerAngles.y;
            hasIntendedHeading = true;
        }

        // Turn toward the surface tangent closest to the current heading. Straight on, go round the side the
        // contact is not on, and keep that choice for a moment so it does not flip back and forth.
        Vector3 tangent = Vector3.Cross(up, flatNormal);
        float along = Vector3.Dot(forward, tangent);
        float side;
        if (Mathf.Abs(along) > 0.15f) side = Mathf.Sign(Vector3.Dot(Vector3.Cross(forward, tangent * Mathf.Sign(along)), up));
        else if (obstacleClock < obstacleSideUntil && obstacleSide != 0f) side = obstacleSide;
        else
        {
            // ClosestPoint only works on primitive and convex mesh colliders; rocks and cliffs are often concave meshes,
            // so for those use the point the cast touched.
            Vector3 contact = SupportsClosestPoint(blocker) ? blocker.ClosestPoint(center) : blockerPoint;
            float contactX = transform.InverseTransformPoint(contact).x;
            side = Mathf.Abs(contactX) > 0.05f ? -Mathf.Sign(contactX) : (obstacleSide != 0f ? obstacleSide : 1f);
        }
        if (side != obstacleSide) obstacleSideUntil = obstacleClock + 0.6f;
        obstacleSide = side;

        float proximity = 1f - Mathf.Clamp01(bestDistance / Mathf.Max(0.01f, lookAhead));
        float rate = side * obstacleTurnSpeed * Mathf.Sqrt(headOn) * (0.4f + 0.6f * proximity);
        // The player's own steering wins: steering away cancels the help, steering the same way is not doubled.
        if (Mathf.Abs(steer) > 0.01f)
            rate = Mathf.Sign(steer) == Mathf.Sign(rate) ? Mathf.Max(0f, Mathf.Abs(rate) - Mathf.Abs(yawRate)) * Mathf.Sign(rate) : rate * (1f - Mathf.Abs(steer));
        AvoidingObstacle = Mathf.Abs(rate) > 0.01f;
        return rate;
    }

    // Once past the obstacle, ease back to the heading the elephant had before it started steering round.
    private static bool SupportsClosestPoint(Collider c) =>
        c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mesh && mesh.convex);

    private float ReturnToCourse()
    {
        if (!hasIntendedHeading) return 0f;
        float gap = Mathf.DeltaAngle(transform.eulerAngles.y, intendedHeading);
        if (Mathf.Abs(gap) < 1f) { hasIntendedHeading = false; return 0f; }
        return Mathf.Sign(gap) * Mathf.Min(obstacleTurnSpeed * 0.6f, Mathf.Abs(gap) * 2f);
    }

    private void StartAction(ElephantAction next)
    {
        int slot = ActionSlot(next);
        if (slot < 0 || !actionClips[slot]) { action = ElephantAction.None; return; }
        action = next;
        actionTimes[slot] = 0f;
    }

    private static int ActionSlot(ElephantAction a)
    {
        switch (a)
        {
            case ElephantAction.Eat: return EatSlot;
            case ElephantAction.Drink: return DrinkSlot;
            case ElephantAction.Trumpet: return TrumpetSlot;
            case ElephantAction.Attack: return AttackSlot;
            case ElephantAction.LieDown: return LaySlot;
            case ElephantAction.Sleeping: return SleepSlot;
            case ElephantAction.GettingUp: return GetUpSlot;
            default: return -1;
        }
    }

    private bool AllowsMovement(ElephantAction a) =>
        (a == ElephantAction.Eat && eatWhileMoving) || (a == ElephantAction.Trumpet && trumpetWhileMoving);

    private float CurrentMaxTurn()
    {
        float forward = Mathf.Max(0f, speed);
        float moving = Mathf.Clamp01(Mathf.Abs(speed) / walkSpeed);
        float travelling = Mathf.Lerp(walkTurnSpeed, runTurnSpeed, RunBlend(forward));
        return Mathf.Lerp(inPlaceTurnSpeed, travelling, moving);
    }

    private float RunBlend(float atSpeed) => Mathf.InverseLerp(walkSpeed, runSpeed, atSpeed);

    private static float Smoothing(float seconds, float dt) => 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, seconds));

    public void Respawn()
    {
        if (!character) character = GetComponent<CharacterController>();
        bool wasEnabled = character && character.enabled;
        if (wasEnabled) character.enabled = false;
        transform.SetPositionAndRotation(spawnPoint ? spawnPoint.position : initialPosition,
            spawnPoint ? spawnPoint.rotation : initialRotation);
        speed = 0f;
        yawRate = 0f;
        obstacleTurnRate = 0f;
        AvoidingObstacle = false;
        hasIntendedHeading = false;
        turnAmount = 0f;
        verticalVelocity = 0f;
        Velocity = Vector3.zero;
        IsGrounded = false;
        trackingJump = false;
        action = pendingAction = ElephantAction.None;
        actionWeight = fullBodyWeight = upperBodyWeight = eatMoving = 0f;
        System.Array.Clear(actionWeights, 0, actionWeights.Length);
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
        actionClips[EatSlot] = eatClip;
        actionClips[DrinkSlot] = drinkClip;
        actionClips[TrumpetSlot] = trumpetClip;
        actionClips[AttackSlot] = attackClip;
        actionClips[LaySlot] = layClip;
        actionClips[SleepSlot] = sleepClip;
        actionClips[GetUpSlot] = getUpClip;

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
        actionMixer = AnimationMixerPlayable.Create(animationGraph, ActionSlotCount);
        for (int i = 0; i < ActionSlotCount; i++)
        {
            // Unassigned action clips keep an empty input so slot numbers stay fixed.
            if (!actionClips[i]) continue;
            actionPlayables[i] = AnimationClipPlayable.Create(animationGraph, actionClips[i]);
            actionPlayables[i].SetApplyFootIK(false);
            animationGraph.Connect(actionPlayables[i], 0, actionMixer, i);
            actionMixer.SetInputWeight(i, 0f);
        }
        rootMixer = AnimationMixerPlayable.Create(animationGraph, 2);
        animationGraph.Connect(animationMixer, 0, rootMixer, 0);
        animationGraph.Connect(actionMixer, 0, rootMixer, 1);
        rootMixer.SetInputWeight(0, 1f);
        rootMixer.SetInputWeight(1, 0f);

        // Layer 1 overrides only the neck, head and trunk with the eat or trumpet clip, for acting on the move.
        layerMixer = AnimationLayerMixerPlayable.Create(animationGraph, 2);
        animationGraph.Connect(rootMixer, 0, layerMixer, 0);
        layerMixer.SetInputWeight(0, 1f);
        layerMixer.SetInputWeight(1, 0f);
        AvatarMask upperMask = BuildUpperBodyMask(bones);
        if ((eatClip || trumpetClip) && upperMask)
        {
            upperMixer = AnimationMixerPlayable.Create(animationGraph, 2);
            if (eatClip)
            {
                upperEatPlayable = AnimationClipPlayable.Create(animationGraph, eatClip);
                upperEatPlayable.SetApplyFootIK(false);
                animationGraph.Connect(upperEatPlayable, 0, upperMixer, 0);
            }
            if (trumpetClip)
            {
                upperTrumpetPlayable = AnimationClipPlayable.Create(animationGraph, trumpetClip);
                upperTrumpetPlayable.SetApplyFootIK(false);
                animationGraph.Connect(upperTrumpetPlayable, 0, upperMixer, 1);
            }
            animationGraph.Connect(upperMixer, 0, layerMixer, 1);
            layerMixer.SetLayerMaskFromAvatarMask(1, upperMask);
        }
        idleTime = gaitPhase = turnPhase = actionWeight = fullBodyWeight = upperBodyWeight = eatMoving = 0f;
        System.Array.Clear(actionWeights, 0, actionWeights.Length);
        action = pendingAction = ElephantAction.None;
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(animationGraph, "Elephant gait", elephantAnimator);
        output.SetSourcePlayable(layerMixer);
        animationGraph.Play();
    }

    // Neck and everything below it (head, trunk, ears, jaw, tusks), as paths relative to the animator.
    private AvatarMask BuildUpperBodyMask(Transform[] bones)
    {
        Transform neck = System.Array.Find(bones, b => b.name == "elephant_Neck_bone");
        UpperBodyBoneCount = 0;
        if (!neck) return null;
        Transform root = elephantAnimator.transform;
        var mask = new AvatarMask { transformCount = bones.Length };
        for (int i = 0; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            string path = bone == root ? "" : bone.name;
            for (Transform t = bone.parent; t && t != root; t = t.parent) path = t.name + "/" + path;
            bool upper = bone == neck || bone.IsChildOf(neck);
            mask.SetTransformPath(i, path);
            mask.SetTransformActive(i, upper);
            if (upper) UpperBodyBoneCount++;
        }
        return mask;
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

        UpdateActions(dt);
        animationGraph.Evaluate(0f);
        // Imported clips can still move this node even with root motion disabled.
        if (animationMotionRoot)
        {
            animationMotionRoot.localPosition = motionLocalPosition;
            animationMotionRoot.localRotation = motionLocalRotation;
        }
        ApplyBodyBend();
    }

    // Plays the current action clip, chains lie down -> sleep -> get up, and fades actions in and out.
    private void UpdateActions(float dt)
    {
        int current = ActionSlot(action);
        if (current >= 0)
        {
            AnimationClip clip = actionClips[current];
            float fade = Mathf.Min(actionFadeSeconds, clip.length * 0.5f);
            bool looping = current == SleepSlot;
            if (!looping && actionTimes[current] >= clip.length - fade)
            {
                // Start the next stage while this clip finishes, so the cross-fade covers the seam.
                if (action == ElephantAction.LieDown) StartAction(ElephantAction.Sleeping);
                else action = ElephantAction.None;
                current = ActionSlot(action);
            }
        }

        float step = dt / Mathf.Max(0.01f, actionFadeSeconds);
        float sum = 0f;
        for (int i = 0; i < ActionSlotCount; i++)
        {
            if (!actionClips[i]) continue;
            actionWeights[i] = Mathf.MoveTowards(actionWeights[i], i == current ? 1f : 0f, step);
            if (actionWeights[i] > 0f || i == current)
            {
                float length = actionClips[i].length;
                actionTimes[i] = i == SleepSlot ? Mathf.Repeat(actionTimes[i] + dt, length) : Mathf.Min(actionTimes[i] + dt, length);
            }
            sum += actionWeights[i];
        }
        actionWeight = Mathf.Clamp01(sum);

        // While walking or turning, eating (and trumpeting, if allowed) moves off the legs onto the neck, head and trunk.
        float moving = Mathf.Clamp01(Mathf.Max(Mathf.Abs(speed) / Mathf.Max(0.01f, walkSpeed * 0.5f),
            Mathf.Abs(yawRate) / Mathf.Max(1f, inPlaceTurnSpeed * 0.5f)));
        if (!upperMixer.IsValid() || !(eatWhileMoving || trumpetWhileMoving)) moving = 0f;
        eatMoving = Mathf.Lerp(eatMoving, moving, Smoothing(eatBodyBlendSeconds, dt));
        float eatSplit = eatWhileMoving && upperEatPlayable.IsValid() ? eatMoving : 0f;
        float trumpetSplit = trumpetWhileMoving && upperTrumpetPlayable.IsValid() ? eatMoving : 0f;
        float eatFull = actionWeights[EatSlot] * (1f - eatSplit);
        float trumpetFull = actionWeights[TrumpetSlot] * (1f - trumpetSplit);
        float fullSum = sum - actionWeights[EatSlot] - actionWeights[TrumpetSlot] + eatFull + trumpetFull;
        fullBodyWeight = Mathf.Clamp01(fullSum);
        float upperEat = actionWeights[EatSlot] * eatSplit, upperTrumpet = actionWeights[TrumpetSlot] * trumpetSplit;
        upperBodyWeight = Mathf.Clamp01(upperEat + upperTrumpet);
        for (int i = 0; i < ActionSlotCount; i++)
        {
            if (!actionClips[i]) continue;
            actionPlayables[i].SetTime(actionTimes[i]);
            float w = i == EatSlot ? eatFull : i == TrumpetSlot ? trumpetFull : actionWeights[i];
            actionMixer.SetInputWeight(i, fullSum > 0.0001f ? w / fullSum : 0f);
        }
        rootMixer.SetInputWeight(0, 1f - fullBodyWeight);
        rootMixer.SetInputWeight(1, fullBodyWeight);
        if (upperMixer.IsValid())
        {
            if (upperEatPlayable.IsValid()) upperEatPlayable.SetTime(actionTimes[EatSlot]);
            if (upperTrumpetPlayable.IsValid()) upperTrumpetPlayable.SetTime(actionTimes[TrumpetSlot]);
            upperMixer.SetInputWeight(0, upperBodyWeight > 0.0001f ? upperEat / upperBodyWeight : 0f);
            upperMixer.SetInputWeight(1, upperBodyWeight > 0.0001f ? upperTrumpet / upperBodyWeight : 0f);
            layerMixer.SetInputWeight(1, upperBodyWeight);
        }
    }

    // The clips only curve the body slightly, so add a sideways bend from hips to head and a lean into the turn.
    private void ApplyBodyBend()
    {
        float scale = 1f - fullBodyWeight;
        float bend = turnAmount * maxBodyBend * scale;
        float lean = -turnAmount * maxBodyLean * Mathf.Clamp01(Mathf.Max(0f, speed) / runSpeed) * scale;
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

    private void OnGUI()
    {
        if (!showKeyHints || InputLocked) return;
        if (!hintCameraSearched)
        {
            hintCameraSearched = true;
            foreach (ForestElephantCamera cam in FindObjectsByType<ForestElephantCamera>(FindObjectsInactive.Exclude))
                if (cam.target && (cam.target == transform || cam.target.IsChildOf(transform))) hintCamera = cam;
        }
        hintStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, padding = new RectOffset(10, 10, 8, 8) };
        string text =
            $"{forwardKey} / {backwardKey}   walk forward / back\n" +
            $"{turnLeftKey} / {turnRightKey}   turn left / right\n" +
            $"{runKey} + {forwardKey}   run\n" +
            $"{jumpKey}   jump\n" +
            $"{eatKey}   eat (can walk and turn)\n" +
            $"{drinkKey}   drink\n" +
            $"{trumpetKey}   trumpet\n" +
            $"{attackKey}   attack\n" +
            $"{lieDownKey}   lie down / get up\n" +
            $"{respawnKey}   respawn\n" +
            "Right mouse   orbit camera\n" +
            (hintCamera ? hintCamera.HintText + "\n" : "") +
            $"{keyHintsKey}   hide this list";
        Vector2 size = hintStyle.CalcSize(new GUIContent(text));
        GUI.Box(new Rect(12f, Screen.height - size.y - 12f, size.x, size.y), text, hintStyle);
    }

    private void OnDisable()
    {
        speed = 0f;
        yawRate = 0f;
        obstacleTurnRate = 0f;
        AvoidingObstacle = false;
        hasIntendedHeading = false;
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
