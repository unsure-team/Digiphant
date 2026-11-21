using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Sets up the ANGRY MESH Meadow Environment (already on URP through its URP Template 17.3.0) as two scenes like the
/// StyleHex forest: an asset showcase and a walkable summer meadow with the elephant player.
/// Safe to rerun: each step skips work that is already done.
/// Tools/Meadow Environment/Set Up Level, or batch: -executeMethod MeadowEnvironmentSetup.SetUpBatch
/// </summary>
public static class MeadowEnvironmentSetup
{
    public const string VendorFolder = "Assets/ANGRY MESH";
    const string PackFolder = VendorFolder + "/Stylized Pack - Meadow Environment";
    public const string LevelFolder = "Assets/MeadowEnvironment";
    public const string WalkScene = LevelFolder + "/Scenes/Meadow Walk.unity";
    public const string ShowcaseScene = LevelFolder + "/Scenes/Meadow Asset Showcase.unity";
    const string VendorWalkScene = PackFolder + "/Scenes/Scene_MeadowEnvironment_01_Summer.unity";
    const string VendorShowcaseScene = PackFolder + "/Scenes/Scene_MeadowEnvironment_05_Overview.unity";
    const string ForestWalkScene = "Assets/StyleHexForest/Scenes/StyleHex Forest Walk.unity";
    const string ForestElephantMaterial = "Assets/StyleHexForest/Materials/Elephant StyleHex.mat";
    public const string MeadowElephantMaterial = LevelFolder + "/Materials/Elephant StyleHex Meadow.mat";
    const string ElephantNormalMap = "Assets/Elephant/Textures/Elephant_N.png";
    // The summer path runs under low tree canopies, and the pack's foliage shaders have no see-through fade, so the
    // walk camera stays low and close (about 3 m up) instead of the forest's 9 m / 18 degree framing.
    const float WalkCameraPitch = 10f;
    const float WalkCameraDistance = 6.5f;

    // Not needed once the URP template is applied: the HDRP and older URP templates, and the built-in
    // Post Processing v2 profiles (their scripts are not in this project).
    static readonly string[] Unneeded = { PackFolder + "/SRP Templates", PackFolder + "/Post Processing/Standard" };

    [MenuItem("Tools/Meadow Environment/Set Up Level")]
    public static void SetUpFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(SetUp());
    }

    public static void SetUpBatch()
    {
        try { Debug.Log(SetUp()); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("Meadow Environment setup failed: " + e); EditorApplication.Exit(1); }
    }

    public static string SetUp()
    {
        var log = new StringBuilder("Meadow Environment setup\n");
        EnsureFolder(LevelFolder + "/Scenes");
        foreach (string folder in Unneeded)
            if (AssetDatabase.IsValidFolder(folder) && AssetDatabase.DeleteAsset(folder)) log.AppendLine("removed " + folder);
        MoveScene(VendorWalkScene, WalkScene, log);
        MoveScene(VendorShowcaseScene, ShowcaseScene, log);
        SetUpScene(WalkScene, log);
        SetUpScene(ShowcaseScene, log);
        AssetDatabase.SaveAssets();
        return log.ToString();
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // Moving (not copying) keeps the scene GUIDs and leaves one copy of each scene in the project.
    static void MoveScene(string from, string to, StringBuilder log)
    {
        if (File.Exists(to)) return;
        if (!File.Exists(from)) throw new FileNotFoundException("Vendor scene missing", from);
        string error = AssetDatabase.MoveAsset(from, to);
        if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        log.AppendLine($"moved {Path.GetFileName(from)} -> {to}");
    }

    static void SetUpScene(string scenePath, StringBuilder log)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var transforms = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
        Camera original = transforms.Select(t => t.GetComponent<Camera>())
            .Where(c => c && !c.GetComponent<ForestElephantCamera>())
            .OrderByDescending(c => c.CompareTag("MainCamera")).ThenByDescending(c => c.enabled).FirstOrDefault();

        if (scenePath == WalkScene)
        {
            var walkCamera = UnityEngine.Object.FindAnyObjectByType<ForestElephantCamera>(FindObjectsInactive.Include);
            if (walkCamera) { walkCamera.pitch = WalkCameraPitch; walkCamera.distance = WalkCameraDistance; }
        }

        // Spawn in front of the pack's own camera, facing the same way, far enough ahead that the follow camera ends up
        // about where that camera stands (a clear view, not inside the bushes): the start of the summer path, and the
        // open floor in front of the showcase rows. Reruns move an existing elephant there too.
        float yaw = original ? original.transform.eulerAngles.y : 0f;
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        var followTemplate = UnityEngine.Object.FindAnyObjectByType<ForestElephantCamera>(FindObjectsInactive.Include);
        float ahead = followTemplate ? followTemplate.distance * Mathf.Cos(followTemplate.pitch * Mathf.Deg2Rad) : 8.5f;
        Vector3 hint = original ? original.transform.position + forward * ahead : Vector3.zero;
        // If there is no floor right there (the showcase floor only lies under the asset rows), walk forward to its edge.
        string ground = null;
        Vector3 feet = hint;
        for (int i = 0; i <= 60 && ground == null; i++) feet = FindGround(hint + forward * (i * 2f), out ground, 40f);
        if (ground == null) throw new InvalidOperationException($"No walkable ground in front of {hint} in {scenePath}");
        feet = ClearSpot(feet, forward);
        if (!transforms.Any(t => t.GetComponent<ForestElephantMotor>())) ImportPlayer(scene, feet, yaw, log);
        else PlacePlayer(feet, yaw);
        UseNprElephant();
        log.AppendLine($"{Path.GetFileNameWithoutExtension(scenePath)}: elephant at {feet} yaw {yaw:F0} on {FindGroundName(feet)}");

        // Only the elephant's follow camera renders and listens; the pack's free-fly camera is switched off.
        foreach (Camera camera in transforms.Select(t => t.GetComponent<Camera>()).Where(c => c))
        {
            if (camera.GetComponent<ForestElephantCamera>()) continue;
            camera.enabled = false;
            foreach (MonoBehaviour behaviour in camera.GetComponents<MonoBehaviour>())
                if (behaviour && !(behaviour is UniversalAdditionalCameraData)) behaviour.enabled = false;
            if (camera.TryGetComponent(out AudioListener listener)) listener.enabled = false;
            if (camera.CompareTag("MainCamera")) camera.tag = "Untagged";
        }
        foreach (ForestElephantCamera follow in UnityEngine.Object.FindObjectsByType<ForestElephantCamera>(FindObjectsInactive.Include))
        {
            Camera camera = follow.GetComponent<Camera>();
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, original ? original.farClipPlane : 1000f);
            if (original) { camera.clearFlags = original.clearFlags; camera.backgroundColor = original.backgroundColor; }
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            if (original) data.antialiasing = original.GetUniversalAdditionalCameraData().antialiasing;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + scenePath);
    }

    // Highest walkable surface under the hint (searching 8 m above to `below` m below), ignoring the player and cameras.
    static Vector3 FindGround(Vector3 hint, out string colliderName, float below = 30f)
    {
        Physics.SyncTransforms();
        var hit = Physics.RaycastAll(hint + Vector3.up * 8f, Vector3.down, 8f + below, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > 0.7f && !h.collider.GetComponentInParent<ForestElephantMotor>() && !h.collider.GetComponentInParent<Camera>())
            .OrderBy(h => h.distance).FirstOrDefault();
        colliderName = hit.collider ? hit.collider.name : null;
        return hit.collider ? hit.point + Vector3.up * 0.05f : hint;
    }

    static string FindGroundName(Vector3 feet)
    {
        FindGround(feet, out string name);
        return name;
    }

    // Steps along `step` from the spot until the elephant's capsule fits without touching anything but the ground.
    static Vector3 ClearSpot(Vector3 feet, Vector3 step)
    {
        for (int i = 0; i < 40; i++)
        {
            Vector3 candidate = FindGround(feet + step * i, out string ground);
            if (ground == null) continue;
            bool blocked = Physics.OverlapCapsule(candidate + Vector3.up * 1.0f, candidate + Vector3.up * 2.5f, 0.9f, ~0, QueryTriggerInteraction.Ignore)
                .Any(c => !c.GetComponentInParent<ForestElephantMotor>());
            if (!blocked) return candidate;
        }
        return feet;
    }

    // The StyleHex NPR elephant, tuned for the meadow: the meadow's painted props and trees carry visible texture and
    // no outlines, so this copy shows the skin texture and its wrinkles (normal map folded into the light bands) and
    // the outline is switched off. The forest material is left as it is.
    static void UseNprElephant()
    {
        Material material = MeadowElephantMaterialAsset();
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>(FindObjectsInactive.Include);
        if (!material || !motor) return;
        foreach (SkinnedMeshRenderer skin in motor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (skin.name.Contains("Outline")) { skin.gameObject.SetActive(false); continue; }
            skin.gameObject.SetActive(true);
            skin.sharedMaterials = Enumerable.Repeat(material, skin.sharedMaterials.Length).ToArray();
        }
    }

    static Material MeadowElephantMaterialAsset()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MeadowElephantMaterial);
        if (!material)
        {
            EnsureFolder(Path.GetDirectoryName(MeadowElephantMaterial).Replace('\\', '/'));
            if (!AssetDatabase.CopyAsset(ForestElephantMaterial, MeadowElephantMaterial)) return null;
            material = AssetDatabase.LoadAssetAtPath<Material>(MeadowElephantMaterial);
        }
        // Darker, richer body and deeper shadow band than the pale forest elephant, to sit with the meadow's
        // saturated painted colours.
        material.SetColor("_GradientTop", new Color(0.58f, 0.56f, 0.55f));
        material.SetColor("_GradientBottom", new Color(0.40f, 0.39f, 0.41f));
        material.SetColor("_ShadowColor", new Color(0.50f, 0.55f, 0.70f));
        material.SetColor("_MidColor", new Color(0.80f, 0.83f, 0.88f));
        material.SetFloat("_TextureStrength", 0.6f);
        material.SetFloat("_TextureMipBias", 0.75f);
        material.SetFloat("_TextureColorMix", 0.2f);
        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ElephantNormalMap));
        material.SetFloat("_BumpScale", 1.2f);
        material.SetFloat("_NormalDetailInfluence", 0.6f);
        material.SetFloat("_NormalSmoothing", 0.15f);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    static void PlacePlayer(Vector3 feet, float yaw)
    {
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>(FindObjectsInactive.Include);
        motor.transform.SetPositionAndRotation(feet, facing);
        if (motor.spawnPoint) motor.spawnPoint.SetPositionAndRotation(feet, facing);
        var follow = UnityEngine.Object.FindAnyObjectByType<ForestElephantCamera>(FindObjectsInactive.Include);
        follow.yaw = yaw;
        Quaternion view = Quaternion.Euler(follow.pitch, yaw, 0f);
        follow.transform.SetPositionAndRotation(feet + follow.targetOffset + view * Vector3.back * follow.distance, view);
    }

    // Brings the elephant, its follow camera and spawn point over from the forest walk scene (not saved).
    static void ImportPlayer(Scene target, Vector3 feet, float yaw, StringBuilder log)
    {
        Scene forest = EditorSceneManager.OpenScene(ForestWalkScene, OpenSceneMode.Additive);
        try
        {
            var forestTransforms = forest.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            GameObject player = forestTransforms.Select(t => t.GetComponent<ForestElephantMotor>()).First(m => m).gameObject;
            GameObject cameraObject = forestTransforms.Select(t => t.GetComponent<ForestElephantCamera>()).First(c => c).gameObject;
            GameObject spawn = player.GetComponent<ForestElephantMotor>().spawnPoint ? player.GetComponent<ForestElephantMotor>().spawnPoint.gameObject : null;
            foreach (GameObject go in new[] { player, cameraObject, spawn })
            {
                if (!go) continue;
                if (go.transform.parent) go.transform.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(go, target);
            }
            if (spawn) spawn.name = "Elephant Spawn Point";
            PlacePlayer(feet, yaw);
            log.AppendLine($"imported elephant player, camera and spawn from {Path.GetFileName(ForestWalkScene)}");
        }
        finally
        {
            EditorSceneManager.CloseScene(forest, true); // discard: the forest scene is left untouched
        }
    }
}
