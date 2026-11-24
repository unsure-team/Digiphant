using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Drives ForestElephantMotor frame by frame on a flat test floor and checks speed ramps,
/// tank-style turning, gait blending, stride matching, body bend, and jumping.
/// Run from the menu, or in batch mode:
/// Unity -batchmode -projectPath . -executeMethod ForestElephantMotorValidation.RunBatch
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
        Check(motor.idleClip && motor.walkClip && motor.walkLeftClip && motor.walkRightClip && motor.runClip &&
              motor.runLeftClip && motor.runRightClip && motor.backwardClip && motor.turnLeftClip && motor.turnRightClip,
            "Motor clips are not all assigned in " + scenePath);

        // Walk and run must step with the same legs at the same phase, or blending scissors the legs.
        var visual = motor.elephantAnimator.gameObject;
        Transform Bone(string name) => Array.Find(visual.GetComponentsInChildren<Transform>(true), t => t.name == name);
        var foot = Bone("elephant_l_Wrist_hlp");
        var head = Bone("elephant_Head_bone");
        Check(foot && head, "Expected elephant bones not found");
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

        var weightHistory = new List<float[]>();
        float maxYawStep = 0f, totalYaw = 0f;
        void Step(float steer, float throttle, bool run = false, bool jump = false, int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                Physics.SyncTransforms();
                float yaw = motor.transform.eulerAngles.y;
                motor.Simulate(new Vector2(steer, throttle), run, jump && i == 0, false, Dt);
                float step = Mathf.DeltaAngle(yaw, motor.transform.eulerAngles.y);
                maxYawStep = Mathf.Max(maxYawStep, Mathf.Abs(step));
                totalYaw += step;
                motor.UpdateAnimation(Dt);
                var w = new float[ForestElephantMotor.SlotCount];
                for (int s = 0; s < w.Length; s++) w[s] = motor.GetAnimationWeight(s);
                weightHistory.Add(w);
            }
        }
        int Frames(float seconds) => Mathf.RoundToInt(seconds / Dt);
        float W(params int[] slots) { float sum = 0f; foreach (int s in slots) sum += motor.GetAnimationWeight(s); return sum; }
        float HeadSideways() => motor.transform.InverseTransformPoint(head.position).x;

        // Settle on the floor.
        Step(0f, 0f, frames: Frames(1f));
        Check(motor.IsGrounded, "Elephant is not grounded on the test floor");
        Check(motor.Speed == 0f && W(ForestElephantMotor.IdleSlot) > 0.99f, "Not idle at rest");
        float headAtRest = HeadSideways();

        // W: ramps up to walk speed.
        Step(0f, 1f, frames: Frames(0.2f));
        Check(motor.Speed > 0.1f && motor.Speed < motor.walkSpeed * 0.6f, $"Walk start not ramped: {motor.Speed:F2} m/s after 0.2 s");
        Step(0f, 1f, frames: Frames(2f));
        Check(Mathf.Abs(motor.Speed - motor.walkSpeed) < 0.01f, $"Walk speed {motor.Speed:F2} != {motor.walkSpeed}");
        Check(W(ForestElephantMotor.WalkSlot) > 0.95f, "Walk clip not dominant while walking");
        float slip = StrideSlip(motor, () => Step(0f, 1f, frames: Frames(1f)), motor.walkStrideLength);
        Check(slip < 0.03f, $"Walk feet slide: phase vs distance mismatch {slip:P1}");
        float headWalking = HeadSideways();
        log.AppendLine($"walk: {motor.Speed:F2} m/s, stride mismatch {slip:P1}");

        // W + D: curves right with the body bent into the turn.
        Step(1f, 1f, frames: Frames(2f));
        Check(W(ForestElephantMotor.WalkRightSlot) > 0.8f, $"Walk-right clip weight only {W(ForestElephantMotor.WalkRightSlot):F2}");
        Check(motor.YawRate > 0f && Mathf.Abs(motor.YawRate - motor.walkTurnSpeed) < 1f, $"Walking turn rate {motor.YawRate:F0} deg/s");
        float bendWalking = HeadSideways() - headWalking;
        Check(bendWalking > 0.2f, $"Head only moved {bendWalking:F2} m into a right turn");
        log.AppendLine($"walk+turn right: head bends {bendWalking:F2} m into the turn");
        Step(0f, 1f, frames: Frames(2f));

        // Shift + W: runs.
        Step(0f, 1f, run: true, frames: Frames(0.3f));
        Check(motor.Speed < motor.runSpeed * 0.6f, $"Run start not ramped: {motor.Speed:F2} m/s after 0.3 s");
        Step(0f, 1f, run: true, frames: Frames(2f));
        Check(Mathf.Abs(motor.Speed - motor.runSpeed) < 0.01f, $"Run speed {motor.Speed:F2} != {motor.runSpeed}");
        Check(W(ForestElephantMotor.RunSlot) > 0.95f, "Run clip not dominant while running");
        slip = StrideSlip(motor, () => Step(0f, 1f, run: true, frames: Frames(1f)), motor.runStrideLength);
        Check(slip < 0.03f, $"Run feet slide: phase vs distance mismatch {slip:P1}");
        log.AppendLine($"run: {motor.Speed:F2} m/s, stride mismatch {slip:P1}");

        // Release: decelerates instead of stopping dead.
        Step(0f, 0f, frames: Frames(0.25f));
        Check(motor.Speed > 1f, $"Stopped too abruptly: {motor.Speed:F2} m/s after 0.25 s");
        Step(0f, 0f, frames: Frames(2f));
        Check(motor.Speed == 0f && W(ForestElephantMotor.IdleSlot) > 0.95f, "Did not return to idle");
        log.AppendLine("stop: decelerated to idle");

        // S: walks backward without turning around.
        Quaternion facing = motor.transform.rotation;
        Vector3 start = motor.transform.position;
        Step(0f, -1f, frames: Frames(2f));
        Check(Mathf.Abs(motor.Speed + motor.backwardSpeed) < 0.01f, $"Backward speed {motor.Speed:F2} != -{motor.backwardSpeed}");
        Check(Quaternion.Angle(facing, motor.transform.rotation) < 0.5f, "Backing up changed the heading");
        Check(Vector3.Dot(motor.transform.position - start, motor.transform.forward) < -1f, "Did not move backward");
        Check(W(ForestElephantMotor.BackwardSlot) > 0.95f, "Backward clip not dominant while backing up");
        Step(0f, 0f, frames: Frames(2f));
        log.AppendLine($"backward: {motor.backwardSpeed:F2} m/s, heading kept");

        // A on the spot: eases into a full 360 degree turn using the turn clip.
        start = motor.transform.position;
        maxYawStep = 0f; totalYaw = 0f;
        Step(-1f, 0f);
        Check(Mathf.Abs(motor.YawRate) < motor.inPlaceTurnSpeed * 0.5f, "Turn rate did not ease in");
        Step(-1f, 0f, frames: Frames(360f / motor.inPlaceTurnSpeed + 1f));
        Check(totalYaw < -360f, $"Only turned {totalYaw:F0} degrees");
        Check(maxYawStep <= motor.inPlaceTurnSpeed * Dt + 0.01f, $"In-place turn too fast: {maxYawStep / Dt:F0} deg/s");
        Check(W(ForestElephantMotor.TurnLeftSlot) > 0.8f, $"Turn-left clip weight only {W(ForestElephantMotor.TurnLeftSlot):F2}");
        float bendInPlace = headAtRest - HeadSideways();
        Check(bendInPlace > 0.2f, $"Head only moved {bendInPlace:F2} m into an in-place left turn");
        Check(Vector3.Distance(start, motor.transform.position) < 0.05f, "Turning on the spot moved the elephant");
        Step(0f, 0f, frames: Frames(2f));
        Check(Mathf.Abs(HeadSideways() - headAtRest) < 0.02f, "Body did not straighten after turning");
        log.AppendLine($"turn on spot: {-totalYaw:F0} deg, max {maxYawStep / Dt:F0} deg/s, head bends {bendInPlace:F2} m");

        // Jump keeps working.
        int jumps = motor.JumpCount;
        Step(0f, 0f, jump: true, frames: Frames(2f));
        Check(motor.JumpCount == jumps + 1, "Jump did not trigger");
        Check(Mathf.Abs(motor.PeakJumpHeight - motor.jumpHeight) < 0.15f, $"Jump height {motor.PeakJumpHeight:F2} != {motor.jumpHeight}");
        Check(motor.IsGrounded, "Did not land");
        log.AppendLine($"jump: peak {motor.PeakJumpHeight:F2} m");

        // Actions.
        Check(motor.eatClip && motor.drinkClip && motor.trumpetClip && motor.attackClip && motor.layClip && motor.sleepClip && motor.getUpClip,
            "Action clips are not all assigned in " + scenePath);
        float maxActionStep = 0f;
        void ActionStep(float throttle, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                float before = motor.ActionWeight;
                Step(0f, throttle);
                maxActionStep = Mathf.Max(maxActionStep, Mathf.Abs(motor.ActionWeight - before));
            }
        }

        // Eat on the move: the legs keep walking and turning while the neck, head and trunk eat.
        Check(motor.eatWhileMoving && motor.UpperBodyBoneCount > 10, $"Upper-body eat mask has only {motor.UpperBodyBoneCount} bones");
        float maxEatStep = 0f;
        void EatStep(float steer, float throttle, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                float full = motor.FullBodyActionWeight, upper = motor.UpperBodyActionWeight;
                Step(steer, throttle);
                maxEatStep = Mathf.Max(maxEatStep, Mathf.Abs(motor.FullBodyActionWeight - full), Mathf.Abs(motor.UpperBodyActionWeight - upper));
            }
        }
        Step(0f, 1f, frames: Frames(2f));
        motor.RequestAction(ElephantAction.Eat);
        EatStep(0f, 1f, 1);
        Check(motor.CurrentAction == ElephantAction.Eat && motor.Speed > motor.walkSpeed * 0.95f, "Eat did not start while walking");
        EatStep(0f, 1f, Frames(1.5f));
        Check(Mathf.Abs(motor.Speed - motor.walkSpeed) < 0.01f, $"Walking slowed to {motor.Speed:F2} m/s while eating");
        Check(motor.UpperBodyActionWeight > 0.9f && motor.FullBodyActionWeight < 0.05f,
            $"Walking eat weights: upper {motor.UpperBodyActionWeight:F2}, full {motor.FullBodyActionWeight:F2}");
        Check(W(ForestElephantMotor.WalkSlot) > 0.95f, "Legs stopped walking while eating");
        float yawBefore = motor.transform.eulerAngles.y;
        EatStep(-1f, 1f, Frames(1f));
        Check(motor.CurrentAction == ElephantAction.Eat && motor.YawRate < -motor.walkTurnSpeed * 0.9f, "Could not turn while eating");
        Check(W(ForestElephantMotor.WalkLeftSlot) > 0.8f, "Walk-left legs not used while eating in a turn");
        float walkTurned = Mathf.DeltaAngle(yawBefore, motor.transform.eulerAngles.y);
        EatStep(0f, 0f, Frames(1.5f));
        Check(motor.CurrentAction == ElephantAction.Eat && motor.FullBodyActionWeight > 0.9f,
            $"Stopping did not move eating onto the whole body (full {motor.FullBodyActionWeight:F2})");
        Vector3 eatSpot = motor.transform.position;
        yawBefore = motor.transform.eulerAngles.y;
        EatStep(1f, 0f, Frames(1.5f));
        float spotTurned = Mathf.DeltaAngle(yawBefore, motor.transform.eulerAngles.y);
        Check(motor.CurrentAction == ElephantAction.Eat && spotTurned > 30f, $"Turned only {spotTurned:F0} degrees on the spot while eating");
        Check(motor.UpperBodyActionWeight > 0.8f && W(ForestElephantMotor.TurnRightSlot) > 0.8f, "Turn-right legs not used while eating on the spot");
        Check(Vector3.Distance(eatSpot, motor.transform.position) < 0.05f, "Turning on the spot while eating moved the elephant");
        int eatGuard = 0;
        while (motor.CurrentAction == ElephantAction.Eat && eatGuard++ < Frames(10f)) EatStep(0f, 0f, 1);
        EatStep(0f, 0f, Frames(1f));
        Check(motor.CurrentAction == ElephantAction.None && motor.ActionWeight < 0.01f && motor.UpperBodyActionWeight < 0.01f, "Eat did not finish");
        Check(maxEatStep < 0.1f, $"Eat blend jumped {maxEatStep:F2} in one frame");
        log.AppendLine($"eat on the move: walked at {motor.walkSpeed} m/s, turned {walkTurned:F0} deg walking and {spotTurned:F0} deg on the spot, max blend step {maxEatStep:F3}");

        // A jump cancels eating.
        motor.RequestAction(ElephantAction.Eat);
        Step(0f, 0f, frames: Frames(0.5f));
        Check(motor.CurrentAction == ElephantAction.Eat, "Eat did not start from rest");
        Step(0f, 0f, jump: true, frames: Frames(1.5f));
        Check(motor.CurrentAction == ElephantAction.None, "Jump did not stop eating");

        // A fresh key press interrupts a standing action.
        ActionStep(0f, Frames(3f));
        motor.RequestAction(ElephantAction.Trumpet);
        ActionStep(0f, Frames(0.5f));
        Check(motor.CurrentAction == ElephantAction.Trumpet, "Trumpet did not start from rest");
        ActionStep(1f, Frames(0.5f));
        Check(motor.CurrentAction == ElephantAction.None && motor.Speed > 0.1f, "W did not interrupt trumpet");
        ActionStep(0f, Frames(2f));
        log.AppendLine("trumpet: interrupted by a fresh W press");

        // Drink and attack play through and return to idle.
        foreach (var (kind, clip) in new[] { (ElephantAction.Drink, motor.drinkClip), (ElephantAction.Attack, motor.attackClip) })
        {
            motor.RequestAction(kind);
            ActionStep(0f, 2);
            Check(motor.CurrentAction == kind, $"{kind} did not start");
            ActionStep(0f, Frames(clip.length + motor.actionFadeSeconds + 0.1f));
            Check(motor.CurrentAction == ElephantAction.None && motor.ActionWeight < 0.01f, $"{kind} did not finish");
        }
        log.AppendLine("drink, attack: played through");

        // Lie down, stay down, then get up when a movement key is pressed.
        motor.RequestAction(ElephantAction.LieDown);
        ActionStep(0f, Frames(motor.layClip.length + 0.2f));
        Check(motor.CurrentAction == ElephantAction.Sleeping, $"Expected Sleeping after lying down, got {motor.CurrentAction}");
        Vector3 bed = motor.transform.position;
        ActionStep(0f, Frames(2f));
        Check(motor.CurrentAction == ElephantAction.Sleeping, "Did not stay lying down");
        ActionStep(1f, 1);
        Check(motor.CurrentAction == ElephantAction.GettingUp, "W did not make the elephant get up");
        ActionStep(1f, Frames(motor.getUpClip.length - motor.actionFadeSeconds - 0.1f));
        Check(Vector3.Distance(bed, motor.transform.position) < 0.02f, "Moved before getting up finished");
        ActionStep(1f, Frames(1.5f));
        Check(motor.CurrentAction == ElephantAction.None && motor.Speed > 0.5f, "Did not walk away after getting up");
        Check(maxActionStep < 0.1f, $"Action blend jumped {maxActionStep:F2} in one frame");
        log.AppendLine($"lie down / sleep / get up: ok, max action blend step {maxActionStep:F3}");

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
        Check(motor.Speed == 0f && motor.YawRate == 0f, "Respawn did not reset motion");

        // Obstacles: holding W keeps the elephant going, sliding along walls and steering round what is straight ahead.
        GameObject Obstacle(PrimitiveType type, Vector3 localPosition, Vector3 scale, float yaw)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = "Validation Obstacle";
            go.transform.SetPositionAndRotation(motor.transform.TransformPoint(localPosition),
                motor.transform.rotation * Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = scale;
            Physics.SyncTransforms();
            return go;
        }
        (float progress, float lateral, float stalled) HoldForward(float seconds)
        {
            Vector3 origin = motor.transform.position;
            Vector3 ahead = motor.transform.forward, side = motor.transform.right;
            float stalled = 0f;
            for (int i = 0; i < Frames(seconds); i++)
            {
                Step(0f, 1f);
                if (i > Frames(1f) && motor.Velocity.magnitude < 0.2f) stalled += Dt;
            }
            Vector3 moved = motor.transform.position - origin;
            return (Vector3.Dot(moved, ahead), Vector3.Dot(moved, side), stalled);
        }
        void Restart()
        {
            motor.Respawn();
            Step(0f, 0f, frames: Frames(0.5f));
        }

        // No obstacle: no steering of its own.
        Restart();
        float heading0 = motor.transform.eulerAngles.y;
        var open = HoldForward(3f);
        Check(Mathf.Abs(Mathf.DeltaAngle(heading0, motor.transform.eulerAngles.y)) < 0.5f && !motor.AvoidingObstacle,
            "Elephant steered by itself with nothing in the way");

        // A wall across the path at 35 degrees: it slides along and keeps going.
        Restart();
        var slantedWall = Obstacle(PrimitiveType.Cube, new Vector3(0f, 2f, 4.5f), new Vector3(30f, 4f, 0.5f), 35f);
        var slanted = HoldForward(8f);
        UnityEngine.Object.DestroyImmediate(slantedWall);
        Check(slanted.stalled < 0.5f, $"Stalled {slanted.stalled:F1} s against a slanted wall");
        Check(new Vector2(slanted.progress, slanted.lateral).magnitude > motor.walkSpeed * 8f * 0.75f,
            $"Only covered {new Vector2(slanted.progress, slanted.lateral).magnitude:F1} m in 8 s along a slanted wall");

        // A wall straight across, 6 m wide: it turns, goes round the end and comes out beyond it.
        Restart();
        var wallAhead = Obstacle(PrimitiveType.Cube, new Vector3(0f, 2f, 4.5f), new Vector3(6f, 4f, 0.5f), 0f);
        var straight = HoldForward(14f);
        UnityEngine.Object.DestroyImmediate(wallAhead);
        Check(straight.progress > 7f, $"Did not get past a wall straight ahead (progress {straight.progress:F1} m)");
        Check(straight.stalled < 1.5f, $"Stalled {straight.stalled:F1} s at a wall straight ahead");

        // A tree trunk dead ahead: it goes round and carries on roughly the same way.
        Restart();
        var trunk = Obstacle(PrimitiveType.Cylinder, new Vector3(0f, 3f, 4f), new Vector3(0.8f, 3f, 0.8f), 0f);
        var treeRun = HoldForward(8f);
        UnityEngine.Object.DestroyImmediate(trunk);
        Check(treeRun.progress > 7f && Mathf.Abs(treeRun.lateral) < 4f, $"Tree trunk: progress {treeRun.progress:F1} m, sideways {treeRun.lateral:F1} m");
        Check(treeRun.stalled < 0.5f, $"Stalled {treeRun.stalled:F1} s at a tree trunk");

        // Steering hard the other way overrides the help.
        Restart();
        var wall2 = Obstacle(PrimitiveType.Cube, new Vector3(0f, 2f, 3.5f), new Vector3(30f, 4f, 0.5f), 35f);
        for (int i = 0; i < Frames(3f); i++) { Step(-1f, 1f); Check(motor.ObstacleTurnRate <= 0.5f, "Obstacle steering fought the player's steering"); }
        UnityEngine.Object.DestroyImmediate(wall2);

        // With the feature off, a wall straight ahead stops the elephant as before.
        Restart();
        motor.slideAroundObstacles = false;
        var wall3 = Obstacle(PrimitiveType.Cube, new Vector3(0f, 2f, 4.5f), new Vector3(6f, 4f, 0.5f), 0f);
        var off = HoldForward(6f);
        UnityEngine.Object.DestroyImmediate(wall3);
        motor.slideAroundObstacles = true;
        Check(off.progress < 4f, $"With sliding off the elephant still got through ({off.progress:F1} m)");
        log.AppendLine($"obstacles: open {open.progress:F1} m straight; slanted wall {new Vector2(slanted.progress, slanted.lateral).magnitude:F1} m in 8 s; " +
                       $"wall ahead past by {straight.progress:F1} m (stalled {straight.stalled:F1} s); trunk {treeRun.progress:F1} m ahead, {treeRun.lateral:F1} m aside; off: stopped at {off.progress:F1} m");
        motor.Respawn();

        // Camera: follows only while walking forward, frames actions, zooms with the wheel.
        var cam = UnityEngine.Object.FindAnyObjectByType<ForestElephantCamera>();
        Check(cam && cam.target, "No ForestElephantCamera with a target in " + scenePath);
        bool savedActionCamera = cam.actionCamera;
        float savedDistance = cam.distance, savedPitch = cam.pitch;
        var camera = cam.GetComponent<Camera>();
        float savedFov = camera.fieldOfView;
        float maxCamYawStep = 0f, maxCamAccel = 0f, lastCamRate = 0f;
        bool trackAccel = false;
        string maxAccelWhere = "";
        void CamStep(float steer, float throttle, int frames, bool held = false, float dx = 0f, float scroll = 0f)
        {
            for (int i = 0; i < frames; i++)
            {
                Step(steer, throttle);
                float before = cam.yaw;
                cam.Step(Dt, held, new Vector2(dx, 0f), i == 0 ? scroll : 0f);
                float rate = Mathf.DeltaAngle(before, cam.yaw) / Dt;
                if (cam.InsideElephant(cam.transform.position)) throw new Exception($"Camera is inside the elephant: steer {steer} throttle {throttle} held {held} action {motor.CurrentAction} blend {cam.ActionBlend:F2} placed {cam.PlacedDistance:F2} wanted {cam.EffectiveDistance:F2} pitch {cam.EffectivePitch:F1}+{cam.AvoidPitch:F1} cam local {motor.transform.InverseTransformPoint(cam.transform.position)} body {cam.BodyBounds.center} {cam.BodyBounds.size}");
                if (!held) maxCamYawStep = Mathf.Max(maxCamYawStep, Mathf.Abs(rate) * Dt);
                // Angular acceleration while following (not orbiting by hand, not action framing).
                bool tracked = !held && cam.ActionBlend == 0f;
                if (tracked && trackAccel && i > 0 && Mathf.Abs(rate - lastCamRate) / Dt > maxCamAccel)
                {
                    maxCamAccel = Mathf.Abs(rate - lastCamRate) / Dt;
                    maxAccelWhere = $"steer {steer} throttle {throttle} frame {i}/{frames} rate {lastCamRate:F1}->{rate:F1} following {cam.Following} engage {cam.FollowEngage:F2}";
                }
                trackAccel = tracked;
                lastCamRate = rate;
            }
        }
        float Heading() => motor.transform.eulerAngles.y;
        float CamOffset() => Mathf.Abs(Mathf.DeltaAngle(Heading(), cam.yaw));
        float CamFrontness() => Vector3.Dot((cam.transform.position - motor.transform.position).normalized, motor.transform.forward);

        Step(0f, 0f, frames: Frames(0.5f));
        cam.SnapToTarget();
        Check(cam.Motor == motor, "Camera did not find the elephant motor");
        Check(CamOffset() < 0.5f, "Camera did not start behind the elephant");

        float camYaw = cam.yaw;
        CamStep(-1f, 0f, Frames(2f));
        Check(Mathf.Abs(Mathf.DeltaAngle(camYaw, cam.yaw)) < 0.5f, "Camera moved while the elephant turned on the spot");
        Check(CamOffset() > 45f, "Elephant did not turn away from the camera");
        CamStep(0f, -1f, Frames(1.5f));
        Check(Mathf.Abs(Mathf.DeltaAngle(camYaw, cam.yaw)) < 0.5f, "Camera moved while the elephant backed up");
        CamStep(0f, 0f, Frames(1f));
        CamStep(0f, 1f, Frames(4f));
        Check(CamOffset() < 5f, $"Camera still {CamOffset():F0} degrees off after walking forward");
        log.AppendLine($"camera: still while turning/backing, behind after walking (max {maxCamYawStep / Dt:F0} deg/s)");

        // Dead zone: a small steering correction does not move the camera; it recentres after walking straight.
        CamStep(0f, 1f, Frames(3f));
        Check(!cam.Following && CamOffset() < 1f, "Camera not settled behind while walking straight");
        camYaw = cam.yaw;
        CamStep(1f, 1f, Frames(0.2f));
        float nudged = Mathf.Abs(Mathf.DeltaAngle(camYaw, Heading()));
        CamStep(0f, 1f, Frames(0.4f));
        Check(nudged > 2f && nudged < cam.followDeadZone, $"Steering nudge turned {nudged:F1} degrees; test expects a small correction");
        Check(Mathf.Abs(Mathf.DeltaAngle(camYaw, cam.yaw)) < 0.5f, "Camera followed a small steering correction inside the dead zone");
        CamStep(0f, 1f, Frames(3f));
        Check(CamOffset() < 1f, $"Camera did not recentre after walking straight ({CamOffset():F1} deg)");

        // Leaving the dead zone eases in: the camera starts slowly instead of jumping to full speed.
        CamStep(0f, 1f, Frames(3f));
        float rampAccel = 0f, firstRate = -1f;
        bool wasFollowing = cam.Following;
        lastCamRate = 0f; trackAccel = false;
        for (int i = 0; i < Frames(2f); i++)
        {
            float yawBefore2 = cam.yaw;
            Step(1f, 1f);
            cam.Step(Dt, false, Vector2.zero, 0f);
            float rate = Mathf.DeltaAngle(yawBefore2, cam.yaw) / Dt;
            if (i > 0) rampAccel = Mathf.Max(rampAccel, Mathf.Abs(rate - lastCamRate) / Dt);
            if (!wasFollowing && cam.Following && firstRate < 0f) firstRate = Mathf.Abs(rate);
            wasFollowing = cam.Following;
            lastCamRate = rate;
        }
        Check(firstRate >= 0f && firstRate < 5f, $"Camera jumped to {firstRate:F1} deg/s on leaving the dead zone");
        Check(rampAccel < 250f, $"Camera turn accelerates at up to {rampAccel:F0} deg/s^2 leaving the dead zone");
        CamStep(0f, 1f, Frames(4f));
        log.AppendLine($"camera dead zone exit: first frame {firstRate:F1} deg/s, peak acceleration {rampAccel:F0} deg/s^2");

        // Walking turn: the camera trails the heading and looks ahead into the turn.
        CamStep(1f, 1f, Frames(3f));
        float trail = Mathf.DeltaAngle(cam.yaw, Heading());
        Check(trail > cam.turnLagAngle * 0.6f && trail < cam.turnLagAngle + 5f, $"Camera trails a right turn by {trail:F1} degrees, expected about {cam.turnLagAngle}");
        Check(cam.LookAheadOffset > cam.turnLookAhead * 0.6f, $"Look-ahead only {cam.LookAheadOffset:F2} m into a right turn");
        Check(Vector3.Dot(cam.transform.position - motor.transform.position, motor.transform.right) > 0f, "Camera is not on the inside of the right turn");
        CamStep(0f, 1f, Frames(4f));
        Check(Mathf.Abs(cam.LookAheadOffset) < 0.05f && CamOffset() < 1f, "Camera did not recentre after the turn");
        log.AppendLine($"camera turn: trails {trail:F1} deg, look-ahead {cam.turnLookAhead:F1} m, dead zone {cam.followDeadZone:F0} deg");

        // Running: pulls back, widens the view, and follows faster.
        float walkDistance = cam.EffectiveDistance, walkFov = camera.fieldOfView;
        // Time to swing back from 60 degrees off at a steady gait: get up to speed, orbit away while moving,
        // wait out the manual-orbit hold, then time the recentre.
        float RecenterTime(bool run)
        {
            for (int i = 0; i < Frames(3f); i++) { Step(0f, 1f, run); cam.Step(Dt, false, Vector2.zero, 0f); }
            for (int i = 0; i < Frames(0.5f); i++) { Step(0f, 1f, run); cam.Step(Dt, true, new Vector2(60f / cam.mouseSensitivity / Frames(0.5f), 0f), 0f); }
            for (int i = 0; i < Frames(cam.manualOrbitHold + 0.05f); i++) { Step(0f, 1f, run); cam.Step(Dt, false, Vector2.zero, 0f); }
            float t = 0f;
            for (int i = 0; i < Frames(10f) && CamOffset() > 10f; i++)
            {
                Step(0f, 1f, run);
                cam.Step(Dt, false, Vector2.zero, 0f);
                t += Dt;
            }
            return t;
        }
        float walkRecenter = RecenterTime(false);
        float runRecenter = RecenterTime(true);
        Check(cam.RunAmount > 0.95f, $"Run amount only {cam.RunAmount:F2} at full run");
        Check(cam.EffectiveDistance > walkDistance + cam.runExtraDistance * 0.9f, $"Run pull-back: {walkDistance:F1} -> {cam.EffectiveDistance:F1} m");
        Check(camera.fieldOfView > walkFov + cam.runExtraFov * 0.9f, $"Run FOV: {walkFov:F0} -> {camera.fieldOfView:F0}");
        Check(runRecenter < walkRecenter, $"Running recentred in {runRecenter:F2} s, walking in {walkRecenter:F2} s");
        CamStep(0f, 0f, Frames(4f));
        Check(Mathf.Abs(camera.fieldOfView - walkFov) < 0.1f && cam.RunAmount < 0.01f, "FOV did not return after running");
        log.AppendLine($"camera run: distance {walkDistance:F1} -> +{cam.runExtraDistance:F1} m, FOV {walkFov:F0} -> +{cam.runExtraFov:F0}, recentre 60 deg walking {walkRecenter:F2} s vs running {runRecenter:F2} s");

        // Manual orbit to the front is kept while standing, and only released by walking after the hold.
        CamStep(0f, 0f, Frames(1.5f));
        CamStep(0f, 0f, Frames(1f), held: true, dx: 180f / cam.mouseSensitivity / Frames(1f));
        Check(CamOffset() > 170f, $"Orbit only reached {CamOffset():F0} degrees");
        CamStep(0f, 0f, Frames(3f));
        Check(CamOffset() > 170f, "Camera drifted back while the elephant stood still");
        CamStep(0f, 1f, Frames(5f));
        Check(CamOffset() < 5f, "Camera did not return behind after walking forward");

        // Action camera: swings to the front three-quarter view and back again.
        CamStep(0f, 0f, Frames(2f));
        cam.actionCamera = true;
        motor.RequestAction(ElephantAction.Eat);
        CamStep(0f, 0f, Frames(2f));
        Check(motor.CurrentAction == ElephantAction.Eat, "Eat did not start for the camera test");
        Check(cam.ActionBlend > 0.9f, $"Action camera blend only {cam.ActionBlend:F2}");
        Check(Mathf.Abs(CamOffset() - cam.eatFraming.angle) < 10f, $"Eat view at {CamOffset():F0} degrees, expected {cam.eatFraming.angle}");
        Check(CamFrontness() > 0.3f, "Action camera does not see the elephant's face");
        Check(Mathf.Abs(cam.EffectivePitch - cam.eatFraming.pitch) < 2f, "Eat framing pitch not applied");
        while (motor.CurrentAction != ElephantAction.None) CamStep(0f, 0f, 1);
        CamStep(0f, 0f, Frames(4f));
        Check(CamOffset() < 5f && cam.ActionBlend < 0.01f, $"Camera did not return behind after eating ({CamOffset():F0} deg)");
        log.AppendLine($"action camera: eat view {cam.eatFraming.angle:F0} deg, returned behind");

        // Orbiting during an action hands control back to the player.
        motor.RequestAction(ElephantAction.Trumpet);
        CamStep(0f, 0f, Frames(0.5f));
        CamStep(0f, 0f, Frames(0.2f), held: true, dx: 1f);
        CamStep(0f, 0f, Frames(2f));
        Check(cam.ActionBlend < 0.05f, "Manual orbit did not cancel the action framing");
        float overridden = cam.yaw;
        CamStep(0f, 0f, Frames(1f));
        Check(Mathf.Abs(Mathf.DeltaAngle(overridden, cam.yaw)) < 0.5f, "Camera kept moving after a manual orbit");
        while (motor.CurrentAction != ElephantAction.None) CamStep(0f, 0f, 1);

        // With the action camera off, actions leave the camera alone.
        CamStep(0f, 1f, Frames(5f));
        CamStep(0f, 0f, Frames(2f));
        cam.actionCamera = false;
        camYaw = cam.yaw;
        motor.RequestAction(ElephantAction.Drink);
        CamStep(0f, 0f, Frames(2f));
        Check(motor.CurrentAction == ElephantAction.Drink, "Drink did not start for the camera test");
        Check(Mathf.Abs(Mathf.DeltaAngle(camYaw, cam.yaw)) < 0.5f && cam.ActionBlend == 0f, "Action camera moved while switched off");
        while (motor.CurrentAction != ElephantAction.None) CamStep(0f, 0f, 1);
        Check(maxCamYawStep < 150f * Dt, $"Camera swung {maxCamYawStep / Dt:F0} deg/s");

        // Zoom: one wheel notch moves smoothly and stays within limits.
        float before = cam.CurrentDistance;
        CamStep(0f, 0f, 1, scroll: 120f);
        Check(cam.TargetDistance < before && cam.CurrentDistance > cam.TargetDistance, "Wheel zoom did not ease in");
        CamStep(0f, 0f, Frames(1f));
        Check(Mathf.Abs(cam.CurrentDistance - cam.TargetDistance) < 0.05f, "Zoom did not settle");
        CamStep(0f, 0f, 1, scroll: 100000f);
        Check(Mathf.Approximately(cam.TargetDistance, cam.minDistance), "Zoom in not clamped");
        CamStep(0f, 0f, 1, scroll: -100000f);
        Check(Mathf.Approximately(cam.TargetDistance, cam.maxDistance), "Zoom out not clamped");
        log.AppendLine($"zoom: {before:F1} m -> notch {before * Mathf.Exp(-120f * cam.zoomSensitivity):F1} m, range {cam.minDistance}-{cam.maxDistance} m");

        Check(maxCamAccel < 400f, $"Camera follow accelerates at up to {maxCamAccel:F0} deg/s^2 ({maxAccelWhere})");
        log.AppendLine($"camera follow: peak angular acceleration {maxCamAccel:F0} deg/s^2");

        // See-through and collision. Standing still, camera snapped behind.
        var toon = Shader.Find("NPR Explorer/Forest Toon");
        Check(toon && toon.FindPropertyIndex("_FadeOccluder") >= 0 && toon.FindPropertyIndex("_ObjectFade") >= 0,
            "Forest Toon is missing _FadeOccluder or _ObjectFade");
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            foreach (var m in r.sharedMaterials)
                if (m && m.shader == toon && (m.name.Contains("Terrain") || m.name.Contains("Grass") || m.name.Contains("Floor")) && m.GetFloat("_FadeOccluder") != 0f)
                    throw new Exception($"Ground material {m.name} would fade");
        Check(cam.FadeGroupCount > 0, "No see-through objects found in the scene");
        Check(cam.BakedFadeGroupCount >= cam.FadeGroupCount * 0.9f,
            $"Only {cam.BakedFadeGroupCount} of {cam.FadeGroupCount} see-through objects have baked volumes; run Tools/StyleHex Forest/Bake Occluder Proxies");
        log.AppendLine($"see-through objects: {cam.FadeGroupCount}, with baked volumes {cam.BakedFadeGroupCount}");
        CamStep(0f, 0f, Frames(1f));
        cam.SnapToTarget();
        CamStep(0f, 0f, Frames(0.5f));
        var leavesMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/StyleHexForest/Materials/SH Leaves Broadleaf.mat");
        Check(leavesMaterial, "Leaves material not found");
        Vector3 camPivot = motor.transform.position + cam.targetOffset;
        Vector3 midway = Vector3.Lerp(camPivot, cam.transform.position, 0.6f);
        // A test "tree": a leaf-material block with its own collision hull, like the UE trees (UCX_ siblings).
        var tree = new GameObject("Validation Tree");
        var leaves = GameObject.CreatePrimitive(PrimitiveType.Cube);
        UnityEngine.Object.DestroyImmediate(leaves.GetComponent<Collider>());
        leaves.name = "Leaves";
        leaves.transform.SetParent(tree.transform, false);
        leaves.GetComponent<Renderer>().sharedMaterial = leavesMaterial;
        var hull = new GameObject("UCX_Validation Tree").AddComponent<BoxCollider>();
        hull.transform.SetParent(tree.transform, false);
        tree.transform.position = midway;
        tree.transform.localScale = new Vector3(3f, 6f, 1f);
        tree.transform.rotation = Quaternion.LookRotation(motor.transform.forward);
        cam.RefreshOccluders();
        Physics.SyncTransforms();
        var leafRenderer = leaves.GetComponent<Renderer>();
        Check(!cam.IsCameraObstacle(hull), "Tree hull still counts as a camera obstacle");
        float wantedDistance = cam.EffectiveDistance;
        CamStep(0f, 0f, Frames(0.6f));
        Check(Mathf.Abs(cam.PlacedDistance - wantedDistance) < 0.05f, $"Tree pushed the camera in: {cam.PlacedDistance:F2} of {wantedDistance:F2} m");
        Check(Mathf.Abs(cam.FadeOpacityOf(leafRenderer) - cam.fadeMinOpacity) < 0.01f && leafRenderer.sharedMaterial != leavesMaterial && leafRenderer.sharedMaterial.shader == leavesMaterial.shader,
            $"Blocking tree opacity {cam.FadeOpacityOf(leafRenderer):F2}, expected {cam.fadeMinOpacity}");
        cam.collideWithFadeable = true;
        CamStep(0f, 0f, 2);
        Check(cam.PlacedDistance < wantedDistance - 1f, "collideWithFadeable did not make the tree an obstacle again");
        cam.collideWithFadeable = false;
        // Orbit 90 degrees so the tree is out of the sight line (scenery is treated as static, so it is not moved).
        float maxOutStep = 0f, lastPlaced = cam.PlacedDistance;
        for (int i = 0; i < Frames(2f); i++)
        {
            bool orbiting = i < Frames(0.5f);
            CamStep(0f, 0f, 1, held: orbiting, dx: orbiting ? 90f / cam.mouseSensitivity / Frames(0.5f) : 0f);
            maxOutStep = Mathf.Max(maxOutStep, cam.PlacedDistance - lastPlaced);
            lastPlaced = cam.PlacedDistance;
        }
        Check(cam.FadeOpacityOf(leafRenderer) == 1f && leafRenderer.sharedMaterial == leavesMaterial && !leafRenderer.HasPropertyBlock(),
            "Tree did not fade back in (and get its own material back) after it stopped blocking");
        Check(maxOutStep < 0.3f, $"Camera jumped {maxOutStep:F2} m in one frame moving back out");
        log.AppendLine($"see-through: whole tree faded to {cam.fadeMinOpacity}, camera kept {wantedDistance:F1} m through it, eased out (max {maxOutStep:F2} m/frame)");

        // A wall close behind the elephant: the camera tilts up over the body instead of entering it.
        cam.SnapToTarget();
        CamStep(0f, 0f, Frames(0.2f));
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Validation Wall";
        wall.transform.localScale = new Vector3(12f, 12f, 0.5f);
        wall.transform.rotation = Quaternion.LookRotation(motor.transform.forward);
        Bounds body = cam.BodyBounds;
        Vector3 rump = motor.transform.TransformPoint(body.center - new Vector3(0f, 0f, body.extents.z));
        wall.transform.position = rump - motor.transform.forward * 0.55f;
        Physics.SyncTransforms();
        bool everInside = false;
        for (int i = 0; i < Frames(1.5f); i++)
        {
            CamStep(0f, 0f, 1);
            everInside |= cam.InsideElephant(cam.transform.position);
        }
        Check(!everInside, "Camera entered the elephant when a wall pushed it in");
        Check(cam.AvoidPitch > 5f, $"Camera only tilted {cam.AvoidPitch:F1} degrees to clear the wall; placed {cam.PlacedDistance:F2} of {cam.EffectiveDistance:F2} m, body {body.center} {body.size}, rump {motor.transform.InverseTransformPoint(rump)}, cam local {motor.transform.InverseTransformPoint(cam.transform.position)}");
        float wallSide = Vector3.Dot(cam.transform.position - wall.transform.position, -motor.transform.forward);
        log.AppendLine($"body box {body.size} at {body.center}");
        log.AppendLine($"wall behind the elephant: tilted up {cam.AvoidPitch:F0} deg, camera stayed outside the body ({(wallSide < 0f ? "in front of" : "behind")} the wall)");
        UnityEngine.Object.DestroyImmediate(wall);
        UnityEngine.Object.DestroyImmediate(tree);
        cam.RefreshOccluders();
        CamStep(0f, 0f, Frames(1.5f));
        Check(cam.AvoidPitch < 0.5f, "Camera did not tilt back down after the wall was removed");

        cam.actionCamera = savedActionCamera;
        cam.distance = savedDistance;
        cam.pitch = savedPitch;
        camera.fieldOfView = savedFov;
        motor.Respawn();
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
