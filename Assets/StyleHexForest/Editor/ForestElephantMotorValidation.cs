using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Drives ForestElephantMotor frame by frame on a flat test floor and checks speed ramps,
/// turn limits, gait blending, stride matching, and jumping.
/// Run from the menu, or in batch mode:
/// Unity -batchmode -quit -projectPath . -executeMethod ForestElephantMotorValidation.RunBatch
/// </summary>
public static class ForestElephantMotorValidation
{
    static readonly string[] ScenePaths =
    {
        "Assets/StyleHexForest/Scenes/StyleHex Forest Walk.unity",
        "Assets/StyleHexForest/Scenes/StyleHex Asset Showcase.unity",
    };
    const float Dt = 1f / 60f;

    [MenuItem("Tools/StyleHex Forest/Validate Elephant Locomotion")]
    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        try { Debug.Log(RunAll()); }
        catch (Exception e) { Debug.LogError("Elephant locomotion validation failed: " + e.Message); }
    }

    public static void RunBatch()
    {
        try { Debug.Log(RunAll()); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("Elephant locomotion validation failed: " + e); EditorApplication.Exit(1); }
    }

    public static string RunAll()
    {
        var log = new StringBuilder("Elephant locomotion validation passed\n");
        foreach (var path in ScenePaths) log.Append(Run(path));
        return log.ToString();
    }

    public static string Run(string scenePath)
    {
        var log = new StringBuilder($"[{System.IO.Path.GetFileNameWithoutExtension(scenePath)}]\n");
        void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>();
        Check(motor, "No ForestElephantMotor in " + scenePath);
        Check(motor.idleClip && motor.walkClip && motor.walkLeftClip && motor.walkRightClip &&
              motor.runClip && motor.runLeftClip && motor.runRightClip, "Motor clips are not all assigned in " + scenePath);

        // Walk and run must step with the same legs at the same phase, or blending scissors the legs.
        var visual = motor.elephantAnimator.gameObject;
        var foot = Array.Find(visual.GetComponentsInChildren<Transform>(true), t => t.name == "elephant_l_Wrist_hlp");
        Check(foot, "Front foot bone elephant_l_Wrist_hlp not found");
        float[] FootTrack(AnimationClip clip, float offset)
        {
            var track = new float[32];
            for (int i = 0; i < track.Length; i++)
            {
                clip.SampleAnimation(visual, clip.length * Mathf.Repeat(i / (float)track.Length + offset, 1f));
                track[i] = Vector3.Dot(foot.position - visual.transform.position, visual.transform.forward);
            }
            return track;
        }
        Vector3 rootPosition = motor.animationMotionRoot.localPosition;
        Quaternion rootRotation = motor.animationMotionRoot.localRotation;
        float phaseMatch = Correlation(FootTrack(motor.walkClip, 0f), FootTrack(motor.runClip, motor.runPhaseOffset));
        motor.animationMotionRoot.SetLocalPositionAndRotation(rootPosition, rootRotation);
        Check(phaseMatch > 0.9f, $"Walk and run legs out of phase (correlation {phaseMatch:F2}); adjust runPhaseOffset");
        log.AppendLine($"walk/run leg phase correlation: {phaseMatch:F2}");

        // Isolate the elephant on a flat floor so scenery cannot affect the numbers.
        foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            if (!(c is CharacterController)) c.enabled = false;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.localScale = new Vector3(1000f, 1f, 1000f);
        floor.transform.position = motor.transform.position + Vector3.down * 0.5f;

        Invoke(motor, "Awake");
        Invoke(motor, "OnEnable");
        Check(motor.AnimationActive, "Animation graph did not start");
        motor.Respawn();
        Vector3 camForward = Vector3.ProjectOnPlane(motor.cameraTransform ? motor.cameraTransform.forward : Vector3.forward, Vector3.up).normalized;
        var character = motor.GetComponent<CharacterController>();
        character.enabled = false;
        motor.transform.rotation = Quaternion.LookRotation(camForward, Vector3.up);
        character.enabled = true;

        var weightHistory = new List<float[]>();
        float maxYawStep = 0f;
        void Step(Vector2 input, bool run = false, bool jump = false, int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                Physics.SyncTransforms();
                float yaw = motor.transform.eulerAngles.y;
                motor.Simulate(input, run, jump && i == 0, false, Dt);
                maxYawStep = Mathf.Max(maxYawStep, Mathf.Abs(Mathf.DeltaAngle(yaw, motor.transform.eulerAngles.y)));
                motor.UpdateAnimation(Dt);
                var w = new float[ForestElephantMotor.SlotCount];
                for (int s = 0; s < w.Length; s++) w[s] = motor.GetAnimationWeight(s);
                weightHistory.Add(w);
            }
        }
        int Frames(float seconds) => Mathf.RoundToInt(seconds / Dt);
        float Gait(int slot0, int slot1, int slot2) =>
            motor.GetAnimationWeight(slot0) + motor.GetAnimationWeight(slot1) + motor.GetAnimationWeight(slot2);

        // Settle on the floor.
        Step(Vector2.zero, frames: Frames(1f));
        Check(motor.IsGrounded, "Elephant is not grounded on the test floor");
        Check(motor.Speed == 0f && motor.GetAnimationWeight(ForestElephantMotor.IdleSlot) > 0.99f, "Not idle at rest");

        // Walk: ramps up rather than jumping to full speed.
        Step(Vector2.up, frames: Frames(0.2f));
        Check(motor.Speed > 0.1f && motor.Speed < motor.walkSpeed * 0.6f, $"Walk start not ramped: {motor.Speed:F2} m/s after 0.2 s");
        Step(Vector2.up, frames: Frames(2f));
        Check(Mathf.Abs(motor.Speed - motor.walkSpeed) < 0.01f, $"Walk speed {motor.Speed:F2} != {motor.walkSpeed}");
        Check(Gait(ForestElephantMotor.WalkSlot, ForestElephantMotor.WalkLeftSlot, ForestElephantMotor.WalkRightSlot) > 0.95f, "Walk clip not dominant while walking");
        float slip = StrideSlip(motor, () => Step(Vector2.up, frames: Frames(1f)), motor.walkStrideLength);
        Check(slip < 0.03f, $"Walk feet slide: phase vs distance mismatch {slip:P1}");
        log.AppendLine($"walk: {motor.Speed:F2} m/s, stride mismatch {slip:P1}");

        // Run with Shift.
        Step(Vector2.up, run: true, frames: Frames(0.3f));
        Check(motor.Speed < motor.runSpeed * 0.6f, $"Run start not ramped: {motor.Speed:F2} m/s after 0.3 s");
        Step(Vector2.up, run: true, frames: Frames(2f));
        Check(Mathf.Abs(motor.Speed - motor.runSpeed) < 0.01f, $"Run speed {motor.Speed:F2} != {motor.runSpeed}");
        Check(Gait(ForestElephantMotor.RunSlot, ForestElephantMotor.RunLeftSlot, ForestElephantMotor.RunRightSlot) > 0.95f, "Run clip not dominant while running");
        slip = StrideSlip(motor, () => Step(Vector2.up, run: true, frames: Frames(1f)), motor.runStrideLength);
        Check(slip < 0.03f, $"Run feet slide: phase vs distance mismatch {slip:P1}");
        log.AppendLine($"run: {motor.Speed:F2} m/s, stride mismatch {slip:P1}");

        // Release: decelerates instead of stopping dead.
        Step(Vector2.zero, frames: Frames(0.25f));
        Check(motor.Speed > 1f, $"Stopped too abruptly: {motor.Speed:F2} m/s after 0.25 s");
        Step(Vector2.zero, frames: Frames(2f));
        Check(motor.Speed == 0f && motor.GetAnimationWeight(ForestElephantMotor.IdleSlot) > 0.95f, "Did not return to idle");
        log.AppendLine("stop: decelerated to idle");

        // Reverse while walking: limited turn rate, curved gait, slows down.
        Step(Vector2.up, frames: Frames(2f));
        maxYawStep = 0f;
        Vector3 before = motor.transform.forward;
        float maxLean = 0f, minSpeed = float.MaxValue;
        int framesToTurn = 0;
        while (Vector3.Angle(motor.transform.forward, -camForward) > 5f && framesToTurn < Frames(5f))
        {
            Step(Vector2.down);
            framesToTurn++;
            maxLean = Mathf.Max(maxLean, motor.GetAnimationWeight(ForestElephantMotor.WalkLeftSlot) + motor.GetAnimationWeight(ForestElephantMotor.WalkRightSlot));
            minSpeed = Mathf.Min(minSpeed, motor.Speed);
        }
        Check(Vector3.Angle(before, motor.transform.forward) > 170f, "Elephant did not turn around");
        Check(maxYawStep <= motor.walkTurnSpeed * Dt + 0.01f, $"Turn rate exceeded: {maxYawStep / Dt:F0} deg/s");
        Check(framesToTurn * Dt > 1.2f, $"Turned around too fast: {framesToTurn * Dt:F2} s");
        Check(maxLean > 0.5f, $"Turn clips barely used: max weight {maxLean:F2}");
        Check(minSpeed < motor.walkSpeed * 0.8f, "Did not slow down while reversing");
        log.AppendLine($"reverse: {framesToTurn * Dt:F2} s, max {maxYawStep / Dt:F0} deg/s, lean weight {maxLean:F2}, min speed {minSpeed:F2}");

        // Jump keeps working.
        int jumps = motor.JumpCount;
        Step(Vector2.zero, frames: Frames(2f));
        Step(Vector2.zero, jump: true, frames: Frames(2f));
        Check(motor.JumpCount == jumps + 1, "Jump did not trigger");
        Check(Mathf.Abs(motor.PeakJumpHeight - motor.jumpHeight) < 0.15f, $"Jump height {motor.PeakJumpHeight:F2} != {motor.jumpHeight}");
        Check(motor.IsGrounded, "Did not land");
        log.AppendLine($"jump: peak {motor.PeakJumpHeight:F2} m");

        // No popping: weights always sum to one and never jump between frames.
        float maxDelta = 0f;
        for (int f = 0; f < weightHistory.Count; f++)
        {
            float sum = 0f;
            for (int s = 0; s < ForestElephantMotor.SlotCount; s++)
            {
                sum += weightHistory[f][s];
                if (f > 0) maxDelta = Mathf.Max(maxDelta, Mathf.Abs(weightHistory[f][s] - weightHistory[f - 1][s]));
            }
            Check(Mathf.Abs(sum - 1f) < 0.02f, $"Blend weights sum to {sum:F3} at frame {f}");
        }
        Check(maxDelta < 0.1f, $"Blend weight jumped {maxDelta:F2} in one frame");
        log.AppendLine($"blend: max per-frame weight change {maxDelta:F3} over {weightHistory.Count} frames");

        motor.Respawn();
        Check(motor.Speed == 0f, "Respawn did not reset speed");
        Invoke(motor, "OnDisable");
        UnityEngine.Object.DestroyImmediate(floor);
        return log.ToString();
    }

    // Fraction by which the distance travelled differs from what the gait cycle implies.
    static float StrideSlip(ForestElephantMotor motor, Action advance, float stride)
    {
        Vector3 start = motor.transform.position;
        float phase = motor.GaitPhase;
        advance();
        float cycles = Mathf.Repeat(motor.GaitPhase - phase, 1f);
        float distance = Vector3.ProjectOnPlane(motor.transform.position - start, Vector3.up).magnitude;
        // One second at these speeds is under one full cycle for walk; for run add whole cycles back.
        float expectedCycles = distance / stride;
        cycles += Mathf.Floor(expectedCycles);
        if (Mathf.Abs(cycles + 1f - expectedCycles) < Mathf.Abs(cycles - expectedCycles)) cycles += 1f;
        return Mathf.Abs(cycles - expectedCycles) / Mathf.Max(0.001f, expectedCycles);
    }

    static float Correlation(float[] a, float[] b)
    {
        float meanA = 0f, meanB = 0f;
        for (int i = 0; i < a.Length; i++) { meanA += a[i] / a.Length; meanB += b[i] / b.Length; }
        float cov = 0f, varA = 0f, varB = 0f;
        for (int i = 0; i < a.Length; i++)
        {
            float x = a[i] - meanA, y = b[i] - meanB;
            cov += x * y; varA += x * x; varB += y * y;
        }
        return cov / Mathf.Sqrt(varA * varB + 1e-9f);
    }

    static void Invoke(ForestElephantMotor motor, string method) =>
        typeof(ForestElephantMotor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(motor, null);
}
