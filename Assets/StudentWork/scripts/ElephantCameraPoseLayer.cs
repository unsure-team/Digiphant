using System;
using System.Collections.Generic;
using DigiPhant;
using UnityEngine;

/// <summary>
/// Adds the camera (or test-slider) gestures from <see cref="DigiPhantController"/> on top of the
/// pose that <see cref="ForestElephantMotor"/> animates.
///
/// The reference DigiPhant scene lets DigiPhantController write bones directly, resetting them to a
/// rest pose every frame. That would erase the motor's walk/idle animation, so in the meadow level the
/// controller only receives, calibrates and smooths input (its controls have no bones) and this layer
/// rotates the bones after the motor has evaluated its animation.
/// Mapping from input to elephant is deliberately data-only: replace or retrain the mapping later
/// without touching the receiver.
/// </summary>
[DefaultExecutionOrder(50)] // After ForestElephantMotor and DigiPhantController (0), before ForestElephantCamera (100).
public sealed class ElephantCameraPoseLayer : MonoBehaviour
{
    [Serializable]
    public class Layer
    {
        [Tooltip("Label of the matching entry in DigiPhantController.controls.")]
        public string control;
        public Transform[] bones = Array.Empty<Transform>();
        [Tooltip("Rotation axis in each bone's local coordinates.")]
        public Vector3 localAxis = Vector3.forward;
        [Tooltip("Rotation per bone for a control value of 1. Negative values invert direction.")]
        public float degrees = 20f;
        [Tooltip("Share of this gesture kept while the elephant walks or runs. 0 lets the gait animation own the joint.")]
        [Range(0f, 1f)] public float weightWhileMoving = 1f;
        [Tooltip("Share of this gesture kept while an action (eat, drink...) plays. 0 lets the action clip own the " +
                 "joint, e.g. so the trunk curl does not bend the eating trunk away from the food.")]
        [Range(0f, 1f)] public float weightDuringAction = 1f;
    }

    public DigiPhantController controller;
    public ForestElephantMotor motor;
    public Layer[] layers = Array.Empty<Layer>();
    [Tooltip("Hide the motor's key list at start while the DigiPhant panel uses the same corner. Press H to show it.")]
    public bool hideMotorKeyHints = true;

    struct Applied { public Quaternion written, basePose; }
    readonly Dictionary<Transform, Applied> applied = new Dictionary<Transform, Applied>();
    readonly List<Transform> distinctBones = new List<Transform>();
    readonly HashSet<string> warned = new HashSet<string>();

    /// <summary>0 when the elephant stands still, 1 at walking speed or faster.</summary>
    public float MovingAmount =>
        motor && motor.isActiveAndEnabled ? Mathf.Clamp01(Mathf.Abs(motor.Speed) / Mathf.Max(0.01f, motor.walkSpeed)) : 0f;

    /// <summary>0 with no action playing, 1 while an action (eat, drink...) fully plays; blends with the motor's fade.</summary>
    public float ActionAmount => motor && motor.isActiveAndEnabled ? Mathf.Clamp01(motor.ActionWeight) : 0f;

    void Reset()
    {
        controller = GetComponent<DigiPhantController>();
        motor = FindAnyObjectByType<ForestElephantMotor>();
    }

    void OnEnable() => RebuildBoneList();

    void Start()
    {
        if (hideMotorKeyHints && motor && controller && controller.showControls) motor.showKeyHints = false;
    }

    void OnValidate() => RebuildBoneList();

    void OnDisable() => RestoreBasePose();

    void LateUpdate() => Apply(MovingAmount);

    public void RebuildBoneList()
    {
        distinctBones.Clear();
        if (layers == null) return;
        foreach (var layer in layers)
            if (layer?.bones != null)
                foreach (var bone in layer.bones)
                    if (bone && !distinctBones.Contains(bone)) distinctBones.Add(bone);
    }

    /// <summary>Current smoothed value in [-1, 1] that DigiPhantController computed for a control label.</summary>
    public bool TryGetControlValue(string label, out float value)
    {
        value = 0f;
        if (!controller || controller.controls == null) return false;
        foreach (var c in controller.controls)
            if (c != null && c.label == label) { value = c.current; return true; }
        if (warned.Add(label)) Debug.LogWarning($"ElephantCameraPoseLayer: no DigiPhant control named '{label}'.", this);
        return false;
    }

    /// <summary>
    /// Rotates the mapped bones on top of whatever pose they hold now. Public so editor validation can drive it.
    /// A bone that still holds the rotation written last frame was not re-animated, so the stored base pose is
    /// reused; this keeps rotations from accumulating on bones the animation does not touch.
    /// </summary>
    public void Apply(float movingAmount)
    {
        if (!controller || layers == null) return;
        foreach (var bone in distinctBones)
        {
            if (!bone) continue;
            Quaternion now = bone.localRotation;
            Quaternion basePose = applied.TryGetValue(bone, out var last) && now.Equals(last.written) ? last.basePose : now;
            bone.localRotation = basePose;
            applied[bone] = new Applied { written = basePose, basePose = basePose };
        }

        foreach (var layer in layers)
        {
            if (layer?.bones == null || layer.localAxis.sqrMagnitude < 0.0001f) continue;
            if (!TryGetControlValue(layer.control, out float value) || Mathf.Abs(value) < 0.0001f) continue;
            float weight = Mathf.Lerp(1f, layer.weightWhileMoving, Mathf.Clamp01(movingAmount))
                           * Mathf.Lerp(1f, layer.weightDuringAction, ActionAmount);
            var offset = Quaternion.AngleAxis(value * layer.degrees * weight, layer.localAxis.normalized);
            foreach (var bone in layer.bones)
                if (bone) bone.localRotation *= offset;
        }

        foreach (var bone in distinctBones)
            if (bone && applied.TryGetValue(bone, out var entry))
                applied[bone] = new Applied { written = bone.localRotation, basePose = entry.basePose };
    }

    /// <summary>Puts back the pose the layer started from on bones it last wrote.</summary>
    public void RestoreBasePose()
    {
        foreach (var pair in applied)
            if (pair.Key && pair.Key.localRotation.Equals(pair.Value.written)) pair.Key.localRotation = pair.Value.basePose;
        applied.Clear();
    }
}
