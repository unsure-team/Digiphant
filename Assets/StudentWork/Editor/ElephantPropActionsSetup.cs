using System;
using System.Linq;
using DigiPhant;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Adds <see cref="ElephantPropActions"/> (picture card → Eat / Drink) next to the DigiPhant camera input
/// in L_Digiphant, and validates the card-to-action logic with simulated bridge packets.
/// </summary>
public static class ElephantPropActionsSetup
{
    [MenuItem("DigiPhant/Student/Add Picture Card Actions To Open Scene")]
    public static void AddToOpenScene()
    {
        var controller = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        if (!controller) throw new InvalidOperationException("Add the DigiPhant camera input first (DigiPhant/Student/Add Camera Input To Open Scene).");
        if (controller.GetComponent<ElephantPropActions>()) throw new InvalidOperationException("Picture card actions are already added.");
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>();
        if (!motor) throw new InvalidOperationException("No ForestElephantMotor elephant in the open scene.");

        var props = Undo.AddComponent<ElephantPropActions>(controller.gameObject);
        props.controller = controller;
        props.motor = motor;
        EditorUtility.SetDirty(controller.gameObject);
        EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);
        Selection.activeGameObject = controller.gameObject;
        Debug.Log("DIGIPHANT_PICTURE_CARDS_ADDED: " + controller.gameObject.scene.path);
    }

    /// <summary>Batch entry point: adds the component to L_Digiphant if missing, saves, then validates the saved scene.</summary>
    public static void SetupLevelAndValidate()
    {
        var scene = EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath);
        var controller = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        if (controller && !controller.GetComponent<ElephantPropActions>())
        {
            AddToOpenScene();
            EditorSceneManager.SaveScene(scene);
        }
        Validate();
    }

    [MenuItem("DigiPhant/Student/Validate Picture Card Actions In Level")]
    public static void Validate()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath);
        void Check(bool ok, string message) { if (!ok) throw new Exception("Picture card validation: " + message); }

        var c = UnityEngine.Object.FindAnyObjectByType<DigiPhantController>();
        Check(c, "no DigiPhantController");
        var props = c.GetComponent<ElephantPropActions>();
        Check(props && props.controller == c && props.motor, "ElephantPropActions missing or unlinked");
        var motor = props.motor;
        Check(motor.eatClip && motor.drinkClip, "motor has no eat or drink clip");
        Check(props.ActionFor("Mushroom") == ElephantAction.Eat && props.ActionFor("water") == ElephantAction.Drink
              && props.ActionFor("none") == ElephantAction.None, "default card mapping");

        c.inputMode = InputMode.Camera;
        string Packet(string label, float confidence) => JsonUtility.ToJson(new PoseFrame
        {
            version = 1, performerCount = c.performerCount, upperBodyOnly = c.upperBodyOnly,
            people = Array.Empty<PerformerFrame>(), prop = new PropPrediction { label = label, confidence = confidence },
        });
        float t = 100;
        ElephantAction Feed(string label, float confidence, float seconds)
        {
            var result = ElephantAction.None;
            for (float end = t + seconds; t < end; t += 0.05f)
            {
                Check(c.AcceptPacket(Packet(label, confidence), t), "packet rejected");
                var a = props.Step(t);
                if (a != ElephantAction.None) result = a;
            }
            return result;
        }
        // Edit mode never starts the motor's animation graph, so RequestAction does nothing there. Check what the
        // component asks for, and set the motor's private action state to simulate a busy elephant.
        var actionField = typeof(ForestElephantMotor).GetField("action",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Check(actionField != null, "ForestElephantMotor.action not found");

        // Old bridges send no prop: nothing happens.
        Check(c.AcceptPacket("{\"version\":1,\"performerCount\":" + c.performerCount + ",\"upperBodyOnly\":" +
                             (c.upperBodyOnly ? "true" : "false") + ",\"people\":[]}", t), "packet without prop rejected");
        Check(!c.TryGetProp(t, out _, out _), "missing prop reported as a card");

        Check(Feed("none", 0.99f, 1) == ElephantAction.None, "'none' triggered an action");
        Check(Feed("mushroom", 0.5f, 1) == ElephantAction.None, "low-confidence card triggered an action");
        Check(Feed("mushroom", 0.95f, props.holdSeconds * 0.5f) == ElephantAction.None, "card fired before the hold time");
        Check(Feed("mushroom", 0.95f, props.holdSeconds) == ElephantAction.Eat, "mushroom did not request Eat");
        Check(Feed("mushroom", 0.95f, 2) == ElephantAction.None, "holding the card repeated the action");
        Feed("none", 0.95f, 1);
        Check(Feed("water", 0.95f, 1) == ElephantAction.Drink, "water did not request Drink after re-arming");

        // Busy elephant: the card waits instead of toggling the playing action off.
        Feed("none", 0.95f, 1);
        actionField.SetValue(motor, ElephantAction.Trumpet);
        Check(Feed("mushroom", 0.95f, 1) == ElephantAction.None, "card interrupted a playing action");
        actionField.SetValue(motor, ElephantAction.None);
        Check(Feed("mushroom", 0.95f, 0.1f) == ElephantAction.Eat, "card did not fire once the elephant was free");

        // Lost bridge: the card expires after the tracking timeout.
        Check(!c.TryGetProp(t + c.trackingTimeout + 0.1f, out _, out _), "stale card did not expire");

        c.inputMode = InputMode.TestSliders;
        EditorSceneManager.OpenScene(ElephantCameraInputSetup.LevelScenePath); // Discard validation changes.
        Debug.Log("DIGIPHANT_PICTURE_CARDS_VALIDATION_OK: mapping, confidence, hold, once per raise, re-arm, busy wait, timeout");
    }
}
