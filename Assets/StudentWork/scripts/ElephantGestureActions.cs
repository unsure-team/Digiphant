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
    [Tooltip("The right-hand gesture only counts once the left hand has been down this long. Walking keeps the left " +
             "hand up, and the camera sometimes swaps the two hands for a moment; this stops such a swap from eating.")]
    [Min(0f)] public float leftQuietSeconds = 0.75f;
    [Tooltip("Both hands must stay down this long before the next gesture can play.")]
    [Min(0f)] public float rearmSeconds = 0.25f;
    [Tooltip("Writes the recent hand heights to the Console whenever a gesture plays, to check misreads.")]
    public bool logActions = true;

    [Header("Where gestures work (keys always work)")]
    [Tooltip("Optional. With an eater, the eat gesture only works with food near the trunk.")]
    public EdibleEater eater;
    [Tooltip("Eat only works with an edible this close to the trunk tip (m).")]
    [Min(0f)] public float foodRange = 3.5f;
    [Tooltip("Optional. When set, the drink gesture only works this close to one of these spots.")]
    public Transform[] drinkSpots = new Transform[0];
    [Min(0f)] public float drinkRange = 11f;

    /// <summary>The gesture read this frame (before the hold time).</summary>
    public Gesture Current { get; private set; }
    /// <summary>True while the right hand is up: walking should pause.</summary>
    public bool SuppressWalking { get; private set; }
    /// <summary>
    /// True while the gesture being held would play its action right here (eat with food in reach, drink at the
    /// water). A group pauses walking only then, so the same hands elsewhere do not stop the elephant.
    /// </summary>
    public bool ActionAvailableHere =>
        Current != Gesture.None && AllowedHere(Current == Gesture.BothHands ? bothHandsAction : rightHandAction)
        && (Current == Gesture.BothHands ? bothHandsAction : rightHandAction) != ElephantAction.None;
    /// <summary>The action played by the last gesture, or None.</summary>
    public ElephantAction LastAction { get; private set; }

    bool leftUp, rightUp, armed;
    Gesture candidate;
    float candidateSince;
    float leftUpAt = float.NegativeInfinity, bothDownSince = float.NegativeInfinity;
    // Recent readings for the log: time, left, right.
    readonly Vector3[] history = new Vector3[90];
    int historyNext;

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
    }

    void OnDisable()
    {
        leftUp = rightUp = armed = SuppressWalking = false;
        Current = candidate = Gesture.None;
        leftUpAt = bothDownSince = float.NegativeInfinity;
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
            leftUpAt = bothDownSince = float.NegativeInfinity;
            return ElephantAction.None;
        }
        history[historyNext] = new Vector3(now, leftHand, rightHand);
        historyNext = (historyNext + 1) % history.Length;
        leftUp = leftHand >= (leftUp ? lowerThreshold : raiseThreshold);
        rightUp = rightHand >= (rightUp ? lowerThreshold : raiseThreshold);
        if (leftUp) leftUpAt = now;
        SuppressWalking = rightUp;
        Current = rightUp ? (leftUp ? Gesture.BothHands : Gesture.RightHand) : Gesture.None;

        if (rightUp || leftUp) bothDownSince = float.NegativeInfinity;
        else if (float.IsNegativeInfinity(bothDownSince)) bothDownSince = now;
        if (!rightUp && !leftUp && now - bothDownSince >= rearmSeconds) armed = true;
        if (Current != candidate) { candidate = Current; candidateSince = now; }
        // Right hand alone: the hold only starts once the left hand has been quiet long enough.
        if (candidate == Gesture.RightHand && now - leftUpAt < leftQuietSeconds) candidateSince = now;
        if (!armed || candidate == Gesture.None || now - candidateSince < holdSeconds) return ElephantAction.None;

        ElephantAction action = candidate == Gesture.BothHands ? bothHandsAction : rightHandAction;
        if (action == ElephantAction.None || !AllowedHere(action)) return ElephantAction.None;
        // RequestAction toggles a playing action off, so only ask when the elephant is free.
        if (!motor || !motor.isActiveAndEnabled || motor.InputLocked || motor.CurrentAction != ElephantAction.None || motor.PendingAction != ElephantAction.None)
            return ElephantAction.None;
        motor.RequestAction(action);
        LastAction = action;
        armed = false; // once per raise
        if (logActions) Debug.Log($"[Gestures] {candidate} -> {action}. Hand heights over the last second (left / right): {RecentHeights(now, 1f)}", this);
        return action;
    }

    /// <summary>
    /// True if the gesture for this action may play where the elephant is: eating needs food near the trunk and
    /// drinking a drink spot nearby (when those are set up), so a misread hand on the way does nothing.
    /// </summary>
    public bool AllowedHere(ElephantAction action)
    {
        if (action == ElephantAction.Eat && eater)
        {
            Vector3 mouth = eater.Mouth.position;
            foreach (Edible food in Edible.Available)
                if (food && Flat(food.BitePosition - mouth).magnitude <= foodRange) return true;
            return false;
        }
        if (action == ElephantAction.Drink && drinkSpots != null && drinkSpots.Length > 0 && motor)
        {
            foreach (Transform spot in drinkSpots)
                if (spot && Flat(spot.position - motor.transform.position).magnitude <= drinkRange) return true;
            return false;
        }
        return true;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    string RecentHeights(float now, float seconds)
    {
        var sb = new System.Text.StringBuilder();
        for (int k = 0; k < history.Length; k++)
        {
            Vector3 h = history[(historyNext + k) % history.Length];
            if (h.x <= 0f || now - h.x > seconds) continue;
            sb.Append($"{h.x - now:F2}s {h.y:F2}/{h.z:F2}  ");
        }
        return sb.ToString();
    }

    /// <summary>Short how-to for on-screen hints, e.g. "raise your right hand".</summary>
    public string HintFor(ElephantAction action) =>
        action == rightHandAction ? "raise your right hand" : action == bothHandsAction ? "raise both hands" : "";
}
