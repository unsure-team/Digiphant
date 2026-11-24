using System;
using DigiPhant;
using UnityEngine;

/// <summary>
/// Plays an elephant action when a performer holds up a picture card that the camera bridge's
/// Teachable Machine model recognises: mushroom → Eat, water → Drink by default.
///
/// A card must be recognised above <see cref="minimumConfidence"/> for <see cref="holdSeconds"/> before it counts,
/// so a passing glimpse or a flickering prediction does nothing. Each raise plays the action once; lower the card
/// (or show another one) to trigger it again. A card raised while another action plays waits until it ends.
/// Labels match the Teachable Machine class names, ignoring case; unmapped labels such as "none" re-arm.
/// </summary>
public sealed class ElephantPropActions : MonoBehaviour
{
    [Serializable]
    public class Mapping
    {
        [Tooltip("Teachable Machine class name (labels.txt).")]
        public string label;
        public ElephantAction action;
    }

    public DigiPhantController controller;
    public ForestElephantMotor motor;
    public Mapping[] mappings =
    {
        new Mapping { label = "mushroom", action = ElephantAction.Eat },
        new Mapping { label = "water", action = ElephantAction.Drink },
    };
    [Tooltip("Model confidence a card needs before it counts.")]
    [Range(0f, 1f)] public float minimumConfidence = 0.8f;
    [Tooltip("Seconds the same card must stay recognised before the action starts.")]
    [Min(0f)] public float holdSeconds = 0.5f;
    [Tooltip("Repeat the action while the card stays up, instead of once per raise.")]
    public bool repeatWhileHeld;

    /// <summary>Card recognised steadily for holdSeconds, or empty.</summary>
    public string StableLabel { get; private set; } = "";

    string candidate = "", fired = "";
    float candidateSince;

    void Reset()
    {
        controller = FindAnyObjectByType<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
    }

    void Update() => Step(Time.realtimeSinceStartup);

    /// <summary>
    /// One update at time <paramref name="now"/> (realtimeSinceStartup, like DigiPhantController).
    /// Returns the action requested this step, or None. Public so editor validation can drive it.
    /// </summary>
    public ElephantAction Step(float now)
    {
        string seen = controller && controller.TryGetProp(now, out var label, out var confidence) && confidence >= minimumConfidence
            ? label : "";
        if (!string.Equals(seen, candidate, StringComparison.OrdinalIgnoreCase)) { candidate = seen; candidateSince = now; }
        if (now - candidateSince < holdSeconds) return ElephantAction.None;
        StableLabel = candidate;

        var action = ActionFor(StableLabel);
        if (action == ElephantAction.None) { fired = ""; return ElephantAction.None; }
        if (!repeatWhileHeld && string.Equals(fired, StableLabel, StringComparison.OrdinalIgnoreCase)) return ElephantAction.None;
        // RequestAction toggles a playing action off, so only ask when the elephant is free.
        if (!motor || !motor.isActiveAndEnabled || motor.CurrentAction != ElephantAction.None || motor.PendingAction != ElephantAction.None)
            return ElephantAction.None;
        motor.RequestAction(action);
        fired = StableLabel;
        return action;
    }

    public ElephantAction ActionFor(string label)
    {
        if (string.IsNullOrEmpty(label) || mappings == null) return ElephantAction.None;
        foreach (var m in mappings)
            if (m != null && string.Equals(m.label?.Trim(), label, StringComparison.OrdinalIgnoreCase)) return m.action;
        return ElephantAction.None;
    }
}
