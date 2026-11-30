using DigiPhant;
using UnityEngine;

/// <summary>
/// Splits the elephant's camera controls between performers by group size, and switches when the size changes.
///
/// Solo (1 person): the scene's own mapping. Left hand walks, lean steers, right hand eats, both hands drink.
/// Group (2+ people), one job each:
///   P1: left hand up walks forward (higher runs), right hand up backs up.
///   P2: lean left or right turns left or right.
///   P3 (P2 with two people): right hand eats near food, both hands drink near water.
/// Arms spread (ears) and the other body-part poses stay as DigiPhantController assigns them for the group size.
/// Mouth-open trumpet comes from any face (ElephantFaceActions).
/// The steering direction set with the flip key is kept across switches.
/// </summary>
[DefaultExecutionOrder(-70)] // Before the gesture (-60) and locomotion (-50) components read their mappings.
public sealed class ElephantPerformerRoles : MonoBehaviour
{
    public DigiPhantController controller;
    public ElephantCameraLocomotion locomotion;
    public ElephantGestureActions gestures;

    [Header("Group mode")]
    [Min(1)] public int movePerformer = 1;
    [Min(1)] public int steerPerformer = 2;
    [Tooltip("Eat/drink performer with three or more people; with two it is the steering performer.")]
    [Min(1)] public int actionPerformer = 3;

    /// <summary>Group size the current mapping was built for (0 before the first update).</summary>
    public int AppliedCount { get; private set; }
    public bool GroupMode => AppliedCount >= 2;

    MovementDriver soloForward, soloSteering;
    int soloGesturePerformer = 1;

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        locomotion = GetComponent<ElephantCameraLocomotion>();
        gestures = GetComponent<ElephantGestureActions>();
    }

    void Awake()
    {
        if (locomotion)
        {
            soloForward = Copy(locomotion.forward);
            soloSteering = Copy(locomotion.steering);
        }
        if (gestures) soloGesturePerformer = gestures.performer;
    }

    void Update()
    {
        int count = controller ? Mathf.Max(1, controller.performerCount) : 1;
        if (count != AppliedCount) Apply(count);
    }

    /// <summary>Builds the mapping for a group size. Public for tests.</summary>
    public void Apply(int count)
    {
        if (!locomotion) { AppliedCount = count; return; }
        // Keep whichever steering direction is in use now (the flip key may have changed it).
        float steerSign = SteerSign(locomotion.steering) ?? SteerSign(soloSteering) ?? -1f;
        if (count <= 1)
        {
            locomotion.forward = Copy(soloForward);
            locomotion.steering = Copy(soloSteering);
            SetSteerSign(locomotion.steering, steerSign);
            if (gestures) gestures.performer = soloGesturePerformer;
        }
        else
        {
            int mover = Mathf.Clamp(movePerformer, 1, count);
            int steerer = Mathf.Clamp(steerPerformer, 1, count);
            int actor = count >= 3 ? Mathf.Clamp(actionPerformer, 1, count) : steerer;
            var forward = Copy(soloForward);
            forward.combination = SignalCombination.Sum;
            forward.sources = new[]
            {
                new MovementSource { performer = mover, movement = Movement.LeftHandHeight, weight = 1f },
                new MovementSource { performer = mover, movement = Movement.RightHandHeight, weight = -1f },
            };
            locomotion.forward = forward;
            var steering = Copy(soloSteering);
            steering.combination = SignalCombination.Sum;
            steering.sources = new[] { new MovementSource { performer = steerer, movement = Movement.Lean, weight = steerSign } };
            locomotion.steering = steering;
            if (gestures) gestures.performer = actor;
        }
        AppliedCount = count;
    }

    static float? SteerSign(MovementDriver driver)
    {
        if (driver?.sources == null) return null;
        float sum = 0f;
        foreach (var s in driver.sources) if (s != null && s.movement == Movement.Lean) sum += s.weight;
        return Mathf.Abs(sum) < 0.0001f ? (float?)null : Mathf.Sign(sum);
    }

    static void SetSteerSign(MovementDriver driver, float sign)
    {
        if (driver?.sources == null) return;
        foreach (var s in driver.sources)
            if (s != null && s.movement == Movement.Lean) s.weight = Mathf.Abs(s.weight) * sign;
    }

    static MovementDriver Copy(MovementDriver d)
    {
        if (d == null) return new MovementDriver();
        var sources = new MovementSource[d.sources?.Length ?? 0];
        for (int i = 0; i < sources.Length; i++)
        {
            var s = d.sources[i];
            sources[i] = s == null ? null : new MovementSource { performer = s.performer, movement = s.movement, weight = s.weight };
        }
        return new MovementDriver { combination = d.combination, sources = sources, sensitivity = d.sensitivity, deadZone = d.deadZone };
    }
}
