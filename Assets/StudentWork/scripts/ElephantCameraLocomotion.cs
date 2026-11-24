using DigiPhant;
using UnityEngine;

/// <summary>
/// Walks and turns the <see cref="ForestElephantMotor"/> elephant from DigiPhant camera gestures, with the same
/// default mapping as the reference DigiPhantLocomotion: P1 raises the left hand above neutral to walk (higher runs,
/// lower backs up) and leans the torso (or tilts the shoulders when seated) to turn.
///
/// The motor keeps doing the moving, so obstacle sliding, actions, jumping and the keyboard all still work;
/// this only feeds <see cref="ForestElephantMotor.ExternalMove"/>. Needs Camera mode and a set neutral pose.
/// </summary>
[DefaultExecutionOrder(-50)] // Before ForestElephantMotor.Update reads ExternalMove.
public sealed class ElephantCameraLocomotion : MonoBehaviour
{
    public DigiPhantController controller;
    public ForestElephantMotor motor;
    [Tooltip("Optional. While a mapped picture card is up, travel pauses so raising the card does not walk the elephant.")]
    public ElephantPropActions pictureCards;

    public bool enableLocomotion = true;
    public MovementDriver forward = new MovementDriver
    {
        sources = new[] { new MovementSource { performer = 1, movement = Movement.LeftHandHeight } },
    };
    public MovementDriver steering = new MovementDriver
    {
        sources = new[] { new MovementSource { performer = 1, movement = Movement.Lean } },
    };
    [Tooltip("Forward input above this runs; below it walks at a proportional speed.")]
    [Range(0.2f, 0.95f)] public float runThreshold = 0.65f;
    [Tooltip("Higher follows the body faster; lower is steadier.")]
    [Range(0f, 20f)] public float inputSmoothing = 6f;
    public bool pauseWhileCardShown = true;

    /// <summary>Smoothed forward (-1..1) and turn (-1..1) input this frame.</summary>
    public float Forward { get; private set; }
    public float Turn { get; private set; }
    /// <summary>True when camera gestures are being read (Camera mode, calibrated, P1 visible).</summary>
    public bool Reading { get; private set; }
    public bool PausedForCard { get; private set; }

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
        pictureCards = GetComponent<ElephantPropActions>();
    }

    void Update() => Step(Time.realtimeSinceStartup, Mathf.Min(Time.deltaTime, 0.1f));

    void OnDisable() => Release();

    /// <summary>Stops feeding the motor and clears what this component gave it.</summary>
    public void Release()
    {
        Forward = Turn = 0f;
        Reading = PausedForCard = false;
        if (motor) { motor.ExternalMove = Vector2.zero; motor.ExternalRun = false; }
    }

    /// <summary>
    /// One update: reads the gestures, smooths them and hands them to the motor. Returns the motor input.
    /// <paramref name="now"/> is realtimeSinceStartup, like DigiPhantController. Public for editor validation.
    /// </summary>
    public Vector2 Step(float now, float dt)
    {
        float desiredForward = 0f, desiredTurn = 0f;
        Reading = enableLocomotion && controller && controller.inputMode == InputMode.Camera && controller.IsCalibrated
                  && forward.TryRead(controller, now, out desiredForward)
                  & steering.TryRead(controller, now, out desiredTurn);
        if (!Reading) desiredForward = desiredTurn = 0f;

        PausedForCard = Reading && pauseWhileCardShown && pictureCards && controller.TryGetProp(now, out var card, out var confidence)
                        && confidence >= pictureCards.minimumConfidence && pictureCards.ActionFor(card) != ElephantAction.None;
        if (PausedForCard) desiredForward = desiredTurn = 0f;

        if (!Reading) Forward = Turn = 0f; // Lost tracking stops at once instead of coasting.
        else
        {
            float blend = inputSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-inputSmoothing * Mathf.Max(0f, dt));
            Forward = Mathf.Lerp(Forward, Mathf.Clamp(desiredForward, -1f, 1f), blend);
            Turn = Mathf.Lerp(Turn, Mathf.Clamp(desiredTurn, -1f, 1f), blend);
            if (Mathf.Abs(Forward) < 0.015f) Forward = 0f;
            if (Mathf.Abs(Turn) < 0.015f) Turn = 0f;
        }

        // The motor runs at y * runSpeed with run held, otherwise y * walkSpeed; match DigiPhantLocomotion's
        // speed curve: proportional walking up to runThreshold, then a blend from walking to running speed.
        bool run = Forward > runThreshold;
        float y = Forward;
        if (motor && Forward > 0f)
            y = run ? Mathf.Lerp(motor.walkSpeed / Mathf.Max(0.01f, motor.runSpeed), 1f, Mathf.InverseLerp(runThreshold, 1f, Forward))
                    : Forward / runThreshold;
        var move = new Vector2(Turn, y);
        if (motor) { motor.ExternalMove = move; motor.ExternalRun = run; }
        return move;
    }
}
