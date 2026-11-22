using System;
using System.Collections.Generic;
using System.Linq;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Ports the reference DigiPhant camera input (Assets/DigiPhant/Scenes/DigiPhant.unity) onto the
/// ForestElephantMotor elephant of the meadow level. The receiver, calibration, preview and recording are
/// the unchanged DigiPhant components; ElephantCameraPoseLayer applies the gestures over the motor animation.
/// </summary>
public static class ElephantCameraInputSetup
{
    public const string LevelScenePath = "Assets/StudentWork/Scenes/L_Digiphant.unity";
    const string ControlsName = "DigiPhant Camera Input";

    // Same roles, inputs, bones and angles as the reference DigiPhantSetup.CreateTemplate.
    // Leg gestures yield to the gait animation while walking; the upper body keeps its gestures.
    struct Mapping
    {
        public string label; public int performer; public Movement movement; public string[] bones;
        public Vector3 axis; public float degrees; public float weightWhileMoving;
    }

    static readonly Mapping[] Mappings =
    {
        new Mapping { label = "Front left leg", performer = 1, movement = Movement.LeftFootLift, bones = new[] { "l_Humerus" }, axis = Vector3.right, degrees = -25, weightWhileMoving = 0 },
        new Mapping { label = "Front right leg", performer = 1, movement = Movement.RightFootLift, bones = new[] { "r_Humerus" }, axis = Vector3.right, degrees = -25, weightWhileMoving = 0 },
        new Mapping { label = "Rear left leg", performer = 2, movement = Movement.LeftFootLift, bones = new[] { "l_Femur" }, axis = Vector3.right, degrees = -25, weightWhileMoving = 0 },
        new Mapping { label = "Rear right leg", performer = 2, movement = Movement.RightFootLift, bones = new[] { "r_Femur" }, axis = Vector3.right, degrees = -25, weightWhileMoving = 0 },
        new Mapping { label = "Head turn", performer = 3, movement = Movement.Lean, bones = new[] { "Head" }, axis = Vector3.up, degrees = 25, weightWhileMoving = 1 },
        new Mapping { label = "Trunk curl", performer = 3, movement = Movement.RightHandHeight, bones = Enumerable.Range(1, 7).Select(i => "Trunk" + i).ToArray(), axis = Vector3.right, degrees = 12, weightWhileMoving = 1 },
        new Mapping { label = "Left ear", performer = 3, movement = Movement.ArmSpread, bones = new[] { "l_Ear1" }, axis = Vector3.up, degrees = 25, weightWhileMoving = 1 },
        new Mapping { label = "Right ear", performer = 3, movement = Movement.ArmSpread, bones = new[] { "r_Ear1" }, axis = Vector3.up, degrees = -25, weightWhileMoving = 1 },
        new Mapping { label = "Tail sway", performer = 2, movement = Movement.Lean, bones = new[] { "Tail1" }, axis = Vector3.up, degrees = 30, weightWhileMoving = 1 },
    };

    [MenuItem("DigiPhant/Student/Add Camera Input To Open Scene")]
    public static void AddToOpenScene()
    {
        if (UnityEngine.Object.FindAnyObjectByType<DigiPhantController>())
            throw new InvalidOperationException("This scene already has a DigiPhantController.");
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>();
        if (!motor) throw new InvalidOperationException("No ForestElephantMotor elephant in the open scene.");

        var bones = new Dictionary<string, Transform>();
        foreach (var t in motor.GetComponentsInChildren<Transform>(true))
            if (!bones.ContainsKey(t.name)) bones.Add(t.name, t);

        var go = new GameObject(ControlsName);
        Undo.RegisterCreatedObjectUndo(go, "Add DigiPhant camera input");
        var controller = go.AddComponent<DigiPhantController>();
        var preview = go.AddComponent<DigiPhantCameraPreview>();
        var layer = go.AddComponent<ElephantCameraPoseLayer>();
        preview.autoStartBridge = true;
        controller.inputMode = InputMode.TestSliders;

        var controls = new List<BoneControl>();
        var layers = new List<ElephantCameraPoseLayer.Layer>();
        foreach (var m in Mappings)
        {
            var targets = m.bones.Select(n =>
                bones.TryGetValue("elephant_" + n + "_bone", out var b) ? b
                    : throw new InvalidOperationException("Missing elephant bone elephant_" + n + "_bone")).ToArray();
            // The controller only receives, calibrates and smooths; it must not own bones (it would reset the gait).
            controls.Add(new BoneControl { label = m.label, performer = m.performer, movement = m.movement, bones = Array.Empty<Transform>() });
            Vector3 worldAxis = motor.transform.TransformDirection(m.axis);
            layers.Add(new ElephantCameraPoseLayer.Layer
            {
                control = m.label, bones = targets, degrees = m.degrees, weightWhileMoving = m.weightWhileMoving,
                localAxis = targets[0].InverseTransformDirection(worldAxis).normalized,
            });
        }
        controller.controls = controls.ToArray();
        controller.SetPerformerCount(3);
        layer.controller = controller;
        layer.motor = motor;
        layer.layers = layers.ToArray();
        layer.RebuildBoneList();

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkSceneDirty(go.scene);
        Selection.activeGameObject = go;
        Debug.Log("DIGIPHANT_CAMERA_INPUT_ADDED: " + go.scene.path);
    }

    /// <summary>Batch entry point: adds the camera input to L_Digiphant, saves it, then validates the saved scene.</summary>
    public static void SetupLevelAndValidate()
    {
        var scene = EditorSceneManager.OpenScene(LevelScenePath);
        if (!UnityEngine.Object.FindAnyObjectByType<DigiPhantController>())
        {
            AddToOpenScene();
            EditorSceneManager.SaveScene(scene);
        }
        Validate();
    }

    [MenuItem("DigiPhant/Student/Validate Camera Input In Level")]
    public static void Validate()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(LevelScenePath);
        void Check(bool ok, string message) { if (!ok) throw new Exception("Camera input validation: " + message); }

        var c = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        Check(c, "no DigiPhantController");
        var layer = c.GetComponent<ElephantCameraPoseLayer>();
        Check(layer && layer.controller == c && layer.motor, "pose layer missing or unlinked");
        Check(c.GetComponent<DigiPhantCameraPreview>(), "camera preview missing");
        Check(c.controls.Length == Mappings.Length && c.controls.All(x => x.bones == null || x.bones.Length == 0),
            "controller must not own bones");
        Check(layer.layers.Length == Mappings.Length && layer.layers.All(l => l.bones.Length > 0 && l.bones.All(b => b)),
            "missing rig reference");
        Check(layer.layers.All(l => c.controls.Any(x => x.label == l.control)), "layer refers to an unknown control");
        layer.RebuildBoneList();

        var leg = layer.layers[0];
        var bone = leg.bones[0];
        Quaternion initial = bone.localRotation;

        // Test sliders drive the bone through the layer.
        c.inputMode = InputMode.TestSliders;
        c.controls[0].testValue = 1;
        c.ApplyControls(0, 1);
        layer.Apply(0);
        Quaternion driven = bone.localRotation;
        Check(Quaternion.Angle(initial, driven) > 10, "slider failed to drive bone");
        layer.Apply(0);
        Check(Quaternion.Angle(driven, bone.localRotation) < .01f, "rotation accumulated on an un-animated bone");

        // A fresh animation pose becomes the new base.
        Quaternion animated = initial * Quaternion.Euler(0, 0, 15);
        bone.localRotation = animated;
        layer.Apply(0);
        Check(Mathf.Abs(Quaternion.Angle(animated, bone.localRotation) - Quaternion.Angle(initial, driven)) < .5f,
            "gesture not layered over animation");

        // Leg gestures yield to the gait while moving.
        layer.Apply(1);
        Check(Quaternion.Angle(animated, bone.localRotation) < .01f, "leg gesture not suppressed while walking");

        c.ResetControls();
        c.ApplyControls(0, 1);
        layer.Apply(0);
        Check(Quaternion.Angle(animated, bone.localRotation) < .01f, "reset did not return to base pose");

        // Camera packets: calibrate, lift the left foot, then lose tracking.
        c.inputMode = InputMode.Camera;
        var baseline = new PoseFrame { version = 1, people = Enumerable.Range(1, 3).Select(i => new PerformerFrame {
            slot = i, values = new float[6], confidence = Enumerable.Repeat(1f, 6).ToArray() }).ToArray() };
        Check(c.AcceptPacket(JsonUtility.ToJson(baseline), 10), "baseline rejected");
        Check(c.CalibrateAt(10), "calibration failed");
        baseline.people[0].values[(int)Movement.LeftFootLift] = 1;
        Check(c.AcceptPacket(JsonUtility.ToJson(baseline), 10), "valid packet rejected");
        c.ApplyControls(10, 1);
        layer.Apply(0);
        Check(Quaternion.Angle(animated, bone.localRotation) > 10, "camera input failed to drive bone");
        c.ApplyControls(12, 2);
        layer.Apply(0);
        Check(Quaternion.Angle(animated, bone.localRotation) < .5f, "stale tracking did not return to neutral");

        layer.RestoreBasePose();
        EditorSceneManager.OpenScene(LevelScenePath); // Discard validation changes.
        Debug.Log("DIGIPHANT_CAMERA_INPUT_VALIDATION_OK: rig, sliders, layering, gait yield, packets, timeout");
    }
}
