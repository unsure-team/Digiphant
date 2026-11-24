using UnityEngine;

/// <summary>
/// Lets a Forest Animals Pack animal live on its own: it idles, grazes or looks around for a while, then walks to a
/// spot near its home, and so on. Shy animals run away when the elephant comes close. The animal is moved by this
/// script along the terrain (the pack's Walk and Run clips play in place) and steers around trees, rocks and walls.
/// Drives the pack's Animator triggers (Idle, Graze, Look, Rest, Sleep, Walk, Run).
/// </summary>
[RequireComponent(typeof(Animator))]
public sealed class ForestAnimalWander : MonoBehaviour
{
    [Tooltip("Centre of the area it wanders in. Empty: where it starts.")]
    public Transform home;
    [Min(1f)] public float homeRadius = 7f;
    [Min(0.05f)] public float walkSpeed = 1f;
    [Min(0.05f)] public float runSpeed = 4f;
    [Min(10f)] public float turnSpeed = 140f;

    [Header("Pauses")]
    [Tooltip("Animator triggers it picks from while standing still.")]
    public string[] pauseStates = { "Idle", "Graze", "Look" };
    public Vector2 pauseSeconds = new Vector2(3f, 8f);
    [Tooltip("Chance that a pause is a long Rest or Sleep instead.")]
    [Range(0f, 1f)] public float restChance = 0f;
    public string restState = "Rest";
    public Vector2 restSeconds = new Vector2(12f, 25f);

    [Header("Elephant")]
    [Tooltip("Runs away when the elephant is closer than this (0: never).")]
    [Min(0f)] public float fleeDistance = 0f;
    [Tooltip("Turns to look at the elephant when it is closer than this (0: never).")]
    [Min(0f)] public float noticeDistance = 10f;
    public Transform elephant;

    [Header("Ground and obstacles")]
    [Min(0.05f)] public float bodyRadius = 0.4f;
    public LayerMask obstacleMask = ~0;

    public enum Mode { Pause, Walk, Flee }
    public Mode CurrentMode { get; private set; }
    public string CurrentState { get; private set; }
    public Vector3 HomePosition => home ? home.position : homePosition;

    Animator animator;
    Terrain terrain;
    Collider[] ownColliders;
    Vector3 homePosition, destination;
    float modeUntil, speed, stuckTime;
    float yaw;
    readonly RaycastHit[] hits = new RaycastHit[8];

    void Awake()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        ownColliders = GetComponentsInChildren<Collider>();
        homePosition = transform.position;
        yaw = transform.eulerAngles.y;
        terrain = Terrain.activeTerrain;
        if (!elephant)
        {
            var motor = FindAnyObjectByType<ForestElephantMotor>();
            if (motor) elephant = motor.transform;
        }
    }

    void Start()
    {
        // Spread the animals out in time so a herd does not move in step.
        BeginPause(Random.Range(0.3f, 1f));
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 pos = transform.position;
        float toElephant = elephant ? Flat(elephant.position - pos).magnitude : float.PositiveInfinity;

        if (fleeDistance > 0f && toElephant < fleeDistance && CurrentMode != Mode.Flee) BeginFlee();

        switch (CurrentMode)
        {
            case Mode.Pause:
                speed = Mathf.MoveTowards(speed, 0f, walkSpeed * 4f * dt);
                if (noticeDistance > 0f && toElephant < noticeDistance && CurrentState != restState && CurrentState != "Sleep")
                {
                    if (CurrentState != "Look") SetState("Look");
                    TurnToward(elephant.position - pos, turnSpeed * 0.5f, dt);
                    modeUntil = Mathf.Max(modeUntil, Time.time + 1f);
                }
                if (Time.time >= modeUntil) BeginWalk();
                break;
            case Mode.Walk:
                MoveToward(destination, walkSpeed, dt);
                if (Flat(destination - transform.position).magnitude < 0.6f || Time.time >= modeUntil) BeginPause();
                break;
            case Mode.Flee:
                if (elephant && toElephant < fleeDistance * 1.6f)
                {
                    // Keep running away from the elephant, but not too far from home.
                    Vector3 away = Flat(pos - elephant.position).normalized;
                    Vector3 back = Flat(HomePosition - pos);
                    if (back.magnitude > homeRadius * 1.8f) away = (away + back.normalized * 1.2f).normalized;
                    destination = pos + away * 4f;
                    modeUntil = Time.time + 1.5f;
                }
                MoveToward(destination, runSpeed, dt);
                if (Time.time >= modeUntil) BeginPause();
                break;
        }
        Ground();
    }

    void BeginPause(float scale = 1f)
    {
        CurrentMode = Mode.Pause;
        bool rest = restChance > 0f && Random.value < restChance && !string.IsNullOrEmpty(restState);
        SetState(rest ? restState : pauseStates.Length > 0 ? pauseStates[Random.Range(0, pauseStates.Length)] : "Idle");
        Vector2 range = rest ? restSeconds : pauseSeconds;
        modeUntil = Time.time + Random.Range(range.x, range.y) * scale;
    }

    void BeginWalk()
    {
        // A spot near home, in a direction that is not blocked straight away.
        Vector3 pos = transform.position;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 r = Random.insideUnitCircle * homeRadius;
            Vector3 candidate = HomePosition + new Vector3(r.x, 0f, r.y);
            Vector3 dir = Flat(candidate - pos);
            if (dir.magnitude < 1.5f) continue;
            if (Blocked(pos, dir.normalized, Mathf.Min(dir.magnitude, 3f))) continue;
            destination = candidate;
            CurrentMode = Mode.Walk;
            modeUntil = Time.time + dir.magnitude / walkSpeed * 2f + 2f;
            SetState("Walk");
            return;
        }
        BeginPause(0.5f);
    }

    void BeginFlee()
    {
        CurrentMode = Mode.Flee;
        SetState("Run");
        destination = transform.position + Flat(transform.position - elephant.position).normalized * 4f;
        modeUntil = Time.time + 1.5f;
    }

    void MoveToward(Vector3 target, float maxSpeed, float dt)
    {
        Vector3 pos = transform.position;
        Vector3 want = Flat(target - pos);
        if (want.sqrMagnitude < 0.0001f) return;
        want.Normalize();
        // Steer around whatever is ahead: try angles either side of the wanted heading.
        Vector3 heading = want;
        float look = Mathf.Max(1f, maxSpeed * 0.8f);
        if (Blocked(pos, want, look))
        {
            heading = Vector3.zero;
            for (int k = 1; k <= 6 && heading == Vector3.zero; k++)
                foreach (int side in new[] { 1, -1 })
                {
                    Vector3 d = Quaternion.Euler(0f, side * k * 25f, 0f) * want;
                    if (!Blocked(pos, d, look)) { heading = d; break; }
                }
        }
        if (heading == Vector3.zero)
        {
            // Boxed in: stop and try somewhere else soon.
            speed = 0f;
            stuckTime += dt;
            if (stuckTime > 0.6f) { stuckTime = 0f; BeginPause(0.4f); }
            return;
        }
        stuckTime = 0f;
        float turn = TurnToward(heading, turnSpeed, dt);
        float target01 = Mathf.Clamp01(1f - turn / 90f);
        speed = Mathf.MoveTowards(speed, maxSpeed * target01, maxSpeed * 3f * dt);
        Vector3 step = transform.forward * speed * dt;
        if (!Blocked(pos, transform.forward, step.magnitude + bodyRadius * 0.5f)) transform.position = pos + step;
    }

    /// <summary>Turns toward a direction; returns how many degrees were left to turn.</summary>
    float TurnToward(Vector3 direction, float degreesPerSecond, float dt)
    {
        direction = Flat(direction);
        if (direction.sqrMagnitude < 0.0001f) return 0f;
        float want = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        float left = Mathf.Abs(Mathf.DeltaAngle(yaw, want));
        yaw = Mathf.MoveTowardsAngle(yaw, want, degreesPerSecond * dt);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return left;
    }

    bool Blocked(Vector3 pos, Vector3 dir, float distance)
    {
        Vector3 origin = pos + Vector3.up * Mathf.Max(bodyRadius + 0.05f, 0.3f);
        int n = Physics.SphereCastNonAlloc(origin, bodyRadius, dir, hits, distance, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (c is TerrainCollider || IsOwn(c)) continue;
            // Overlaps at the start (distance 0) only block if the thing is ahead of us.
            if (hits[i].distance <= 0f && Vector3.Dot(c.ClosestPointOnBounds(origin) - origin, dir) <= 0f) continue;
            return true;
        }
        return false;
    }

    bool IsOwn(Collider c)
    {
        foreach (Collider own in ownColliders) if (own == c) return true;
        return false;
    }

    void Ground()
    {
        if (!terrain) return;
        Vector3 p = transform.position;
        p.y = terrain.SampleHeight(p) + terrain.transform.position.y;
        transform.position = p;
    }

    void SetState(string state)
    {
        if (CurrentState == state) return;
        CurrentState = state;
        foreach (AnimatorControllerParameter param in animator.parameters)
            if (param.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(param.nameHash);
        animator.SetTrigger(state);
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
        Vector3 c = Application.isPlaying ? HomePosition : (home ? home.position : transform.position);
        const int n = 32;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
            Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * homeRadius, c + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * homeRadius);
        }
        if (fleeDistance > 0f) { Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.4f); Gizmos.DrawWireSphere(transform.position, fleeDistance); }
    }
}
