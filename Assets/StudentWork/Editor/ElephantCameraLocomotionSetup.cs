using System;
using System.Linq;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Adds <see cref="ElephantCameraLocomotion"/> (body gestures walk and turn the elephant) next to the DigiPhant
/// camera input in L_Digiphant, and validates the gesture-to-motor mapping with simulated bridge packets.
/// </summary>
public static class ElephantCameraLocomotionSetup
{
    [MenuItem("DigiPhant/Student/Add Camera Locomotion To Open Scene")]
    public static void AddToOpenScene()
    {
        var controller = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        if (!controller) throw new InvalidOperationException("Add the DigiPhant camera input first (DigiPhant/Student/Add Camera Input To Open Scene).");
        if (controller.GetComponent<ElephantCameraLocomotion>()) throw new InvalidOperationException("Camera locomotion is already added.");
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>();
        if (!motor) throw new InvalidOperationException("No ForestElephantMotor elephant in the open scene.");

        var locomotion = Undo.AddComponent<ElephantCameraLocomotion>(controller.gameObject);
        locomotion.controller = controller;
        locomotion.motor = motor;
        locomotion.pictureCards = controller.GetComponent<ElephantPropActions>();
        EditorUtility.SetDirty(controller.gameObject);
        EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
        Selection.activeGameObject = controller.gameObject;
        Debug.Log("DIGIPHANT_CAMERA_LOCOMOTION_ADDED: " + controller.gameObject.scene.path);
    }

    /// <summary>Batch entry point: adds the component to L_Digiphant if missing, saves, then validates the saved scene.</summary>
    public static void SetupLevelAndValidate()
    {
        var scene = EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath);
        var controller = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        if (controller && !controller.GetComponent<ElephantCameraLocomotion>())
        {
            AddToOpenScene();
            EditorSceneManager.SaveScene(scene);
        }
        Validate();
    }

    [MenuItem("DigiPhant/Student/Validate Camera Locomotion In Level")]
    public static void Validate()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath);
        void Check(bool ok, string message) { if (!ok) throw new Exception("Camera locomotion validation: " + message); }

        var c = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        Check(c, "no DigiPhantController");
        var loco = c.GetComponent<ElephantCameraLocomotion>();
        Check(loco && loco.controller == c && loco.motor, "ElephantCameraLocomotion missing or unlinked");
        Check(loco.pictureCards == c.GetComponent<ElephantPropActions>() && loco.pictureCards, "picture cards not linked");
        var motor = loco.motor;

        c.inputMode = InputMode.Camera;
        var frame = new PoseFrame
        {
            version = 1, performerCount = c.performerCount, upperBodyOnly = c.upperBodyOnly,
            people = Enumerable.Range(1, c.performerCount).Select(i => new PerformerFrame
                { slot = i, values = new float[6], confidence = Enumerable.Repeat(1f, 6).ToArray() }).ToArray(),
        };
        float t = 200;
        Vector2 Run(float hand, float lean, float seconds, string card = null)
        {
            frame.people[0].values[(int)Movement.LeftHandHeight] = hand;
            frame.people[0].values[(int)Movement.Lean] = lean;
            frame.prop = card == null ? null : new PropPrediction { label = card, confidence = 0.95f };
            var move = Vector2.zero;
            for (float end = t + seconds; t < end; t += 0.02f)
            {
                Check(c.AcceptPacket(JsonUtility.ToJson(frame), t), "packet rejected");
                move = loco.Step(t, 0.02f);
            }
            return move;
        }

        // Before calibration nothing moves.
        Check(Run(1, 0, 0.5f) == Vector2.zero && !loco.Reading, "moved before the neutral pose was set");
        Run(0, 0, 0.1f);
        Check(c.CalibrateAt(t), "calibration failed");

        Check(Run(0, 0, 1) == Vector2.zero && loco.Reading, "neutral pose did not hold still");
        var walk = Run(0.4f, 0, 2);
        Check(walk.y > 0.4f && walk.y <= 1f && !motor.ExternalRun, "raised hand did not walk: " + walk);
        var run = Run(1, 0, 2);
        Check(motor.ExternalRun && run.y > motor.walkSpeed / motor.runSpeed, "high hand did not run: " + run);
        var back = Run(-0.6f, 0, 2);
        Check(back.y < 0 && !motor.ExternalRun, "lowered hand did not back up: " + back);
        var right = Run(0, 0.6f, 2);
        Check(right.x > 0.3f && Mathf.Abs(right.y) < 0.01f, "lean did not turn in place: " + right);
        var left = Run(0, -0.6f, 2);
        Check(left.x < -0.3f, "opposite lean did not turn the other way: " + left);
        Check(Run(0.05f, 0.05f, 1) == Vector2.zero, "small drift near neutral moved the elephant");

        // A mapped picture card pauses travel; an unmapped one does not.
        Run(0.4f, 0, 2);
        Check(Run(0.4f, 0, 2, "mushroom").magnitude < 0.02f && loco.PausedForCard, "picture card did not pause travel");
        Check(Run(0.4f, 0, 2, "none").y > 0.4f && !loco.PausedForCard, "'none' paused travel");

        // Lost tracking stops at once; disabling clears the motor input.
        Check(loco.Step(t + c.trackingTimeout + 0.1f, 0.02f) == Vector2.zero && !loco.Reading, "lost tracking kept moving");
        Run(0.4f, 0, 1);
        loco.Release();
        Check(motor.ExternalMove == Vector2.zero && !motor.ExternalRun, "release left motor input behind");

        EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath); // Discard validation changes.
        Debug.Log("DIGIPHANT_CAMERA_LOCOMOTION_VALIDATION_OK: calibration gate, walk, run, back, turn, dead zone, card pause, timeout, disable");
    }
}
