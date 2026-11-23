using System;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Checks both Meadow Environment scenes: no missing scripts, every material on a URP shader, the URP volume,
/// one active camera, and the elephant standing, walking, jumping and colliding on the real scene colliders.
/// Tools/Meadow Environment/Validate Level, or batch: -executeMethod MeadowEnvironmentValidation.RunBatch
/// </summary>
public static class MeadowEnvironmentValidation
{
    const float Dt = 1f / 60f;
    static readonly string[] BuiltInShaders = { "Standard", "Standard (Specular setup)", "Particles/Standard Surface", "Hidden/InternalErrorShader" };

    [MenuItem("Tools/Meadow Environment/Validate Level")]
    public static void RunFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        try { Debug.Log(RunAll()); }
        catch (Exception e) { Debug.LogError("Meadow Environment validation failed: " + e.Message); }
    }

    public static void RunBatch()
    {
        try { Debug.Log(RunAll()); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("Meadow Environment validation failed: " + e); EditorApplication.Exit(1); }
    }

    public static string RunAll()
    {
        var log = new StringBuilder("Meadow Environment validation passed\n");
        log.Append(Run(MeadowEnvironmentSetup.ShowcaseScene));
        log.Append(Run(MeadowEnvironmentSetup.WalkScene));
        return log.ToString();
    }

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    public static string Run(string scenePath)
    {
        var log = new StringBuilder($"[{System.IO.Path.GetFileNameWithoutExtension(scenePath)}]\n");
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var transforms = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();

        int missing = transforms.Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
        Check(missing == 0, $"{missing} missing scripts");

        var renderers = transforms.SelectMany(t => t.GetComponents<Renderer>()).ToArray();
        var badMaterials = renderers.SelectMany(r => r.sharedMaterials.Select(m => (r, m)))
            .Where(x => !x.m || !x.m.shader || !x.m.shader.isSupported || BuiltInShaders.Contains(x.m.shader.name))
            .Select(x => $"{x.r.name}: {(x.m ? x.m.name + " (" + (x.m.shader ? x.m.shader.name : "no shader") + ")" : "empty slot")}")
            .Distinct().ToArray();
        Check(badMaterials.Length == 0, $"{badMaterials.Length} renderers without a URP material, e.g. {string.Join("; ", badMaterials.Take(5))}");
        var shaders = renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.shader.name).Distinct().OrderBy(n => n).ToArray();
        log.AppendLine($"renderers {renderers.Length}, shaders: {string.Join(", ", shaders)}");

        var volume = transforms.Select(t => t.GetComponent<Volume>()).FirstOrDefault(v => v && v.isGlobal && v.sharedProfile);
        Check(volume, "Global URP volume is missing");
        Check(transforms.Any(t => t.name.StartsWith("ASP_Global_Settings")), "ASP Global Settings prefab is missing (needed for wind and foliage)");

        var cameras = transforms.Select(t => t.GetComponent<Camera>()).Where(c => c && c.enabled && c.gameObject.activeInHierarchy).ToArray();
        Check(cameras.Length == 1 && cameras[0].GetComponent<ForestElephantCamera>(), $"Expected only the elephant camera enabled, found {cameras.Length}");
        Check(cameras[0].GetUniversalAdditionalCameraData().renderPostProcessing, "Post-processing is off on the elephant camera");
        int listeners = transforms.Count(t => t.TryGetComponent(out AudioListener l) && l.enabled && t.gameObject.activeInHierarchy);
        Check(listeners == 1, $"{listeners} active audio listeners");

        var motor = transforms.Select(t => t.GetComponent<ForestElephantMotor>()).FirstOrDefault(m => m);
        Check(motor && motor.spawnPoint && motor.cameraTransform, "Elephant player is not set up");
        var cam = cameras[0].GetComponent<ForestElephantCamera>();
        Check(cam.target == motor.transform, "Camera does not follow the elephant");

        // Play the elephant on the real scene colliders.
        Invoke(motor, "Awake");
        Invoke(motor, "OnEnable");
        Check(motor.AnimationActive, "Elephant animation did not start");
        motor.Respawn();
        cam.SnapToTarget();
        bool cameraInside = false;
        void Step(float steer, float throttle, int frames, bool jump = false)
        {
            for (int i = 0; i < frames; i++)
            {
                Physics.SyncTransforms();
                motor.Simulate(new Vector2(steer, throttle), false, jump && i == 0, false, Dt);
                motor.UpdateAnimation(Dt);
                cam.Step(Dt, false, Vector2.zero, 0f);
                cameraInside |= cam.InsideElephant(cam.transform.position);
            }
        }
        Vector3 spawn = motor.transform.position;
        Step(0f, 0f, 90);
        Check(motor.IsGrounded, $"Elephant is not standing on anything at {spawn}");
        Check(spawn.y - motor.transform.position.y < 0.5f, $"Elephant dropped {spawn.y - motor.transform.position.y:F2} m after spawning");
        Vector3 start = motor.transform.position;
        Step(0f, 1f, 180);
        float walked = Vector3.Distance(start, motor.transform.position);
        Check(walked > 1f, $"Elephant only moved {walked:F2} m walking forward for 3 s");
        Check(motor.IsGrounded, "Elephant is not grounded after walking");
        int jumps = motor.JumpCount;
        Step(0f, 0f, 120, jump: true);
        Check(motor.JumpCount == jumps + 1 && motor.IsGrounded, "Jump failed");
        // Walk a full circle to bump into whatever is around and check the camera stays out of walls and the body.
        float maxCameraOverlap = 0f;
        for (int i = 0; i < 4; i++)
        {
            Step(1f, 1f, 120);
            foreach (Collider c in Physics.OverlapSphere(cam.transform.position, 0.05f, ~0, QueryTriggerInteraction.Ignore))
                if (cam.IsCameraObstacle(c) && !(c is CharacterController)) maxCameraOverlap = 1f;
        }
        Check(!cameraInside, "Camera went inside the elephant");
        Check(maxCameraOverlap == 0f, "Camera ended inside a wall or building");
        Check(motor.transform.position.y > spawn.y - 5f, "Elephant fell through the ground");
        log.AppendLine($"elephant: spawn {spawn}, grounded, walked {walked:F1} m in 3 s, jumped, circled; camera stayed clear");

        Invoke(motor, "OnDisable");
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single); // drop the simulated state
        return log.ToString();
    }

    static void Invoke(ForestElephantMotor motor, string method) =>
        typeof(ForestElephantMotor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(motor, null);
}
