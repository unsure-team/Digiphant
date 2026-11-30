using DigiPhant;
using UnityEngine;
using UnityEngine.InputSystem;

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
    [Tooltip("Optional. While its right-hand gesture is up (eat, or drink with both hands), travel pauses so the " +
             "raised left hand of the drink gesture does not walk the elephant.")]
    public ElephantGestureActions gestureActions;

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
    [Tooltip("Press in Play Mode to flip which way leaning turns, for a camera whose image comes mirrored. " +
             "The title menu's lean follows. Not saved: set the steering source weight's sign to keep it.")]
    public Key flipSteeringKey = Key.M;

    /// <summary>Smoothed forward (-1..1) and turn (-1..1) input this frame.</summary>
    public float Forward { get; private set; }
    public float Turn { get; private set; }
    /// <summary>True when camera gestures are being read (Camera mode, calibrated, P1 visible).</summary>
    public bool Reading { get; private set; }
    public bool PausedForCard { get; private set; }
    public bool PausedForGesture { get; private set; }

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
        pictureCards = GetComponent<ElephantPropActions>();
        gestureActions = GetComponent<ElephantGestureActions>();
    }

    float flipNoticeUntil = float.NegativeInfinity;
    GUIStyle noticeStyle;

    /// <summary>True when leaning to the performer's right turns the elephant right, with an unmirrored camera image.</summary>
    public bool LeanRightTurnsRight
    {
        get
        {
            float sum = 0f;
            if (steering?.sources != null)
                foreach (var source in steering.sources)
                    if (source != null && source.movement == Movement.Lean) sum += source.weight;
            // The bridge measures lean in the unmirrored image, where leaning right reads as negative.
            return sum < 0f;
        }
    }

    void Update()
    {
        Keyboard keyboard = Application.isFocused ? Keyboard.current : null;
        if (keyboard != null && flipSteeringKey != Key.None && keyboard[flipSteeringKey].wasPressedThisFrame) FlipSteering();
        Step(Time.realtimeSinceStartup, Mathf.Min(Time.deltaTime, 0.1f));
    }

    /// <summary>Reverses which way leaning turns (every steering source's sign) and shows a short notice.</summary>
    public void FlipSteering()
    {
        if (steering?.sources != null)
            foreach (var source in steering.sources)
                if (source != null) source.weight = -source.weight;
        flipNoticeUntil = Time.realtimeSinceStartup + 3f;
    }

    void OnGUI()
    {
        if (Time.realtimeSinceStartup > flipNoticeUntil) return;
        noticeStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        noticeStyle.fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height / 32f));
        string text = "Steering flipped: lean right turns " + (LeanRightTurnsRight ? "RIGHT" : "LEFT") + "  (" + flipSteeringKey + " to flip again)";
        Vector2 size = noticeStyle.CalcSize(new GUIContent(text)) + new Vector2(noticeStyle.fontSize, noticeStyle.fontSize * 0.5f);
        // Low on the screen, clear of the title menu (drawn on top of IMGUI) and the DigiPhant panel's top corner.
        GUI.Box(new Rect((Screen.width - size.x) * 0.5f, Screen.height * 0.7f, size.x, size.y), text, noticeStyle);
    }

    void OnDisable() => Release();

    bool DrivesForward(int performer)
    {
        if (forward?.sources == null) return false;
        foreach (var source in forward.sources)
            if (source != null && source.performer == performer) return true;
        return false;
    }

    /// <summary>Stops feeding the motor and clears what this component gave it.</summary>
    public void Release()
    {
        Forward = Turn = 0f;
        Reading = PausedForCard = PausedForGesture = false;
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
        // Solo: the eat/drink hand belongs to the person who walks, so it always pauses walking.
        // Group: another person eats or drinks, so it pauses walking only at food or water, where the action plays.
        PausedForGesture = Reading && gestureActions && gestureActions.isActiveAndEnabled && gestureActions.SuppressWalking
                           && (DrivesForward(gestureActions.performer) || gestureActions.ActionAvailableHere);
        if (PausedForGesture) desiredForward = 0f;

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
