using DigiPhant;
using UnityEngine;

/// <summary>
/// Opening the mouth wide makes the elephant trumpet. Reads the mouth opening (MediaPipe Face Landmarker
/// "jawOpen" blendshape, 0 closed .. 1 wide open) that the camera bridge sends to <see cref="DigiPhantController"/>.
/// The mouth must stay open past <see cref="openThreshold"/> for <see cref="holdSeconds"/>, plays the action once,
/// and re-arms only after the mouth closes below <see cref="closeThreshold"/>, so talking does not trigger it.
/// The value is absolute (no neutral pose needed).
/// </summary>
public sealed class ElephantFaceActions : MonoBehaviour
{
    public DigiPhantController controller;
    public ForestElephantMotor motor;
    public ElephantAction mouthOpenAction = ElephantAction.Trumpet;
    [Range(0.05f, 1f)] public float openThreshold = 0.5f;
    [Range(0f, 1f)] public float closeThreshold = 0.25f;
    [Min(0f)] public float holdSeconds = 0.25f;
    public bool logActions = true;

    /// <summary>Latest mouth opening, or -1 when no face is seen.</summary>
    public float MouthOpen { get; private set; } = -1f;
    public bool MouthIsOpen { get; private set; }
    public int TriggerCount { get; private set; }

    bool armed;
    float openSince = -1f;

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
    }

    void OnDisable() { armed = MouthIsOpen = false; openSince = -1f; MouthOpen = -1f; }

    void Update()
    {
        float now = Time.realtimeSinceStartup;
        bool seen = controller && controller.TryGetJawOpen(now, out float jaw);
        Step(now, seen, seen ? controller.JawOpen : 0f);
    }

    /// <summary>One update from a mouth reading. Returns the action requested this step, or None. Public for tests.</summary>
    public ElephantAction Step(float now, bool seen, float jawOpen)
    {
        if (!seen) { MouthOpen = -1f; MouthIsOpen = false; openSince = -1f; return ElephantAction.None; }
        MouthOpen = jawOpen;
        MouthIsOpen = jawOpen >= (MouthIsOpen ? closeThreshold : openThreshold);
        if (!MouthIsOpen) { armed = true; openSince = -1f; return ElephantAction.None; }
        if (openSince < 0f) openSince = now;
        if (!armed || now - openSince < holdSeconds || mouthOpenAction == ElephantAction.None) return ElephantAction.None;
        // RequestAction toggles a playing action off, so only ask when the elephant is free.
        if (!motor || !motor.isActiveAndEnabled || motor.InputLocked || motor.CurrentAction != ElephantAction.None || motor.PendingAction != ElephantAction.None)
            return ElephantAction.None;
        motor.RequestAction(mouthOpenAction);
        armed = false; // once per opening
        TriggerCount++;
        if (logActions) Debug.Log($"[Face] mouth open {jawOpen:F2} for {now - openSince:F2} s -> {mouthOpenAction}", this);
        return mouthOpenAction;
    }
}
