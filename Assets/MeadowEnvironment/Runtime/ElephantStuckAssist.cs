using UnityEngine;

/// <summary>
/// Gets a camera-driven elephant out of dead ends. Steering by leaning is coarse, so when the performer keeps
/// walking but the elephant has barely moved for <see cref="stuckSeconds"/>, this turns it toward the most open
/// direction, preferring the one closest to the current objective, walks it a few steps, then hands control back.
/// It only steps in while camera gestures drive the elephant (the keyboard always has full control).
/// Runs after <see cref="ElephantCameraLocomotion"/> and before the motor, adjusting the motor's external input.
/// </summary>
[DefaultExecutionOrder(-40)]
public sealed class ElephantStuckAssist : MonoBehaviour
{
    public ForestElephantMotor motor;
    [Tooltip("Camera input; the assist only acts while it is reading gestures.")]
    public ElephantCameraLocomotion cameraInput;
    [Tooltip("Optional. Escapes lean toward the current objective.")]
    public MeadowObjectives objectives;
    [Tooltip("Off for tests: act on any external input, not only camera gestures.")]
    public bool onlyWithCameraInput = true;

    [Min(0.2f)] public float stuckSeconds = 1f;
    [Tooltip("Moving less than this (m) over stuckSeconds while walking forward counts as stuck.")]
    [Min(0.05f)] public float stuckDistance = 0.4f;
    [Tooltip("How far a direction must be open (m) to escape that way.")]
    [Min(1f)] public float clearDistance = 3.5f;
    [Min(0.5f)] public float maxEscapeSeconds = 3f;
    public LayerMask obstacleMask = ~0;

    public bool Escaping { get; private set; }
    public int EscapeCount { get; private set; }
    /// <summary>World yaw the current escape heads for.</summary>
    public float EscapeYaw { get; private set; }

    CharacterController body;
    Vector3 windowStart;
    float windowTime, escapeUntil;
    Vector3 escapeFrom;
    readonly RaycastHit[] hits = new RaycastHit[16];

    void Reset()
    {
        motor = GetComponent<ForestElephantMotor>();
        cameraInput = FindAnyObjectByType<ElephantCameraLocomotion>();
        objectives = FindAnyObjectByType<MeadowObjectives>();
    }

    void Awake() { if (motor) body = motor.GetComponent<CharacterController>(); }

    void Update()
    {
        if (!motor || !motor.isActiveAndEnabled || motor.InputLocked) { Escaping = false; return; }
        bool camera = cameraInput && cameraInput.isActiveAndEnabled && cameraInput.Reading;
        if (onlyWithCameraInput && !camera) { Escaping = false; ResetWindow(); return; }

        Vector2 input = motor.ExternalMove;
        Vector3 pos = motor.transform.position;
        if (Escaping)
        {
            float delta = Mathf.DeltaAngle(motor.transform.eulerAngles.y, EscapeYaw);
            bool aligned = Mathf.Abs(delta) < 20f;
            // Turn on the spot toward the open way, then walk out along it.
            input.x = Mathf.Clamp(delta / 35f, -1f, 1f);
            input.y = aligned ? Mathf.Max(0.6f, input.y) : 0.1f;
            motor.ExternalMove = input;
            if (Time.time > escapeUntil || (aligned && Flat(pos - escapeFrom).magnitude > 2.5f))
            {
                Escaping = false;
                ResetWindow();
            }
            return;
        }

        if (input.y < 0.3f || motor.CurrentAction != ElephantAction.None) { ResetWindow(); return; }
        if (windowTime <= 0f) { windowStart = pos; windowTime = Time.time; return; }
        if (Time.time - windowTime < stuckSeconds) return;
        bool stuck = Flat(pos - windowStart).magnitude < stuckDistance;
        ResetWindow();
        if (stuck) BeginEscape(pos);
    }

    void ResetWindow() => windowTime = 0f;

    void BeginEscape(Vector3 pos)
    {
        float heading = motor.transform.eulerAngles.y;
        Vector3 goalDir = Vector3.zero;
        var goal = objectives ? objectives.Current : null;
        if (goal != null && goal.target) goalDir = Flat(goal.target.position - pos).normalized;

        float bestScore = float.NegativeInfinity, bestYaw = heading;
        for (int offset = -165; offset <= 180; offset += 15)
        {
            if (offset == 0) continue; // straight ahead is what is blocked
            float yaw = heading + offset;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float open = OpenDistance(pos, dir);
            if (open < clearDistance) continue;
            float toGoal = goalDir == Vector3.zero ? 0f : Vector3.Dot(dir, goalDir);
            float score = toGoal * 1.2f - Mathf.Abs(offset) / 180f * 0.6f + Mathf.Min(open, clearDistance * 2f) / (clearDistance * 2f) * 0.4f;
            if (score > bestScore) { bestScore = score; bestYaw = yaw; }
        }
        if (float.IsNegativeInfinity(bestScore)) bestYaw = heading + 180f; // boxed in: turn round
        EscapeYaw = bestYaw;
        Escaping = true;
        EscapeCount++;
        escapeFrom = pos;
        escapeUntil = Time.time + maxEscapeSeconds;
    }

    /// <summary>How far the elephant's body could move along a direction before hitting something (m).</summary>
    public float OpenDistance(Vector3 pos, Vector3 dir)
    {
        float radius = body ? body.radius * motor.transform.lossyScale.x * 0.9f : 1f;
        float height = body ? body.height * motor.transform.lossyScale.y : 3f;
        Vector3 bottom = pos + Vector3.up * (radius + 0.4f), top = pos + Vector3.up * Mathf.Max(radius + 0.4f, height - radius);
        float reach = clearDistance * 2f;
        int n = Physics.CapsuleCastNonAlloc(bottom, top, radius, dir, hits, reach, obstacleMask, QueryTriggerInteraction.Ignore);
        float best = reach;
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (c is TerrainCollider || c.transform.IsChildOf(motor.transform)) continue;
            if (hits[i].distance <= 0f)
            {
                // Already touching it: blocked if it lies on this side of the body.
                Vector3 centre = (bottom + top) * 0.5f;
                Vector3 to = Flat((SupportsClosestPoint(c) ? c.ClosestPoint(centre) : c.ClosestPointOnBounds(centre)) - centre);
                if (to.sqrMagnitude < 0.0001f || Vector3.Dot(to.normalized, dir) > 0.2f) best = 0f;
                continue;
            }
            best = Mathf.Min(best, hits[i].distance);
        }
        return best;
    }

    static bool SupportsClosestPoint(Collider c) =>
        c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider m && m.convex);

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
