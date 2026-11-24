using DigiPhant;
using UnityEngine;

/// <summary>
/// Plays elephant actions from hand gestures, for performers without picture cards. By default (performer 1):
/// the RIGHT hand raised alone eats, BOTH hands raised drink. The left hand alone still walks
/// (<see cref="ElephantCameraLocomotion"/>), which is why walking pauses while the right hand is up
/// (<see cref="SuppressWalking"/>): raising both hands to drink must not walk the elephant.
///
/// A gesture must hold steady for <see cref="holdSeconds"/> before it counts, plays its action once, and re-arms
/// only after both hands come back down. The hands must also be seen down once before the first action, so the
/// hand raised to confirm the title menu does not eat straight away.
/// </summary>
[DefaultExecutionOrder(-60)] // Before ElephantCameraLocomotion (-50) reads SuppressWalking.
public sealed class ElephantGestureActions : MonoBehaviour
{
    public enum Gesture { None, RightHand, BothHands }

    public DigiPhantController controller;
    public ForestElephantMotor motor;
    [Min(1)] public int performer = 1;
    public ElephantAction rightHandAction = ElephantAction.Eat;
    public ElephantAction bothHandsAction = ElephantAction.Drink;
    [Tooltip("Hand height above the neutral pose that counts as raised (same scale as the title menu).")]
    [Range(0.1f, 2f)] public float raiseThreshold = 0.5f;
    [Tooltip("A raised hand counts as lowered again below this, so it does not flicker at the threshold.")]
    [Range(0f, 2f)] public float lowerThreshold = 0.3f;
    [Tooltip("Seconds a gesture must hold before it plays.")]
    [Min(0f)] public float holdSeconds = 0.5f;

    /// <summary>The gesture read this frame (before the hold time).</summary>
    public Gesture Current { get; private set; }
    /// <summary>True while the right hand is up: walking should pause.</summary>
    public bool SuppressWalking { get; private set; }
    /// <summary>The action played by the last gesture, or None.</summary>
    public ElephantAction LastAction { get; private set; }

    bool leftUp, rightUp, armed;
    Gesture candidate;
    float candidateSince;

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
    }

    void OnDisable()
    {
        leftUp = rightUp = armed = SuppressWalking = false;
        Current = candidate = Gesture.None;
    }

    void Update()
    {
        float now = Time.realtimeSinceStartup;
        bool reading = controller && controller.inputMode == InputMode.Camera && controller.IsCalibrated;
        float left = 0f, right = 0f;
        // A hand the camera cannot see counts as down.
        if (reading)
        {
            if (!controller.TryReadMovement(performer, Movement.LeftHandHeight, now, out left)) left = 0f;
            if (!controller.TryReadMovement(performer, Movement.RightHandHeight, now, out right)) right = 0f;
        }
        Step(now, reading, left, right);
    }

    /// <summary>
    /// One update from the two hand heights (above neutral). Returns the action requested this step, or None.
    /// Public so tests can drive it without a camera.
    /// </summary>
    public ElephantAction Step(float now, bool reading, float leftHand, float rightHand)
    {
        if (!reading)
        {
            leftUp = rightUp = armed = SuppressWalking = false;
            Current = candidate = Gesture.None;
            return ElephantAction.None;
        }
        leftUp = leftHand >= (leftUp ? lowerThreshold : raiseThreshold);
        rightUp = rightHand >= (rightUp ? lowerThreshold : raiseThreshold);
        SuppressWalking = rightUp;
        Current = rightUp ? (leftUp ? Gesture.BothHands : Gesture.RightHand) : Gesture.None;

        if (!rightUp && !leftUp) armed = true;
        if (Current != candidate) { candidate = Current; candidateSince = now; }
        if (!armed || candidate == Gesture.None || now - candidateSince < holdSeconds) return ElephantAction.None;

        ElephantAction action = candidate == Gesture.BothHands ? bothHandsAction : rightHandAction;
        if (action == ElephantAction.None) return ElephantAction.None;
        // RequestAction toggles a playing action off, so only ask when the elephant is free.
        if (!motor || !motor.isActiveAndEnabled || motor.InputLocked || motor.CurrentAction != ElephantAction.None || motor.PendingAction != ElephantAction.None)
            return ElephantAction.None;
        motor.RequestAction(action);
        LastAction = action;
        armed = false; // once per raise
        return action;
    }

    /// <summary>Short how-to for on-screen hints, e.g. "raise your right hand".</summary>
    public string HintFor(ElephantAction action) =>
        action == rightHandAction ? "raise your right hand" : action == bothHandsAction ? "raise both hands" : "";
}
