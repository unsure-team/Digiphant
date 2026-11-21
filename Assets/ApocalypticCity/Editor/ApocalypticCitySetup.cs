using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEditor.Rendering.Universal;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// One-off migration of the Post Apocalyptic World Pack (built-in pipeline) into this URP project, as two scenes:
/// an asset showcase and a walkable city with the elephant player from the StyleHex forest.
/// Safe to rerun: each step skips work that is already done.
/// Tools/Apocalyptic City/Set Up Level, or batch: -executeMethod ApocalypticCitySetup.SetUpBatch
/// </summary>
public static class ApocalypticCitySetup
{
    public const string VendorFolder = "Assets/Apocalyptic_World";
    public const string LevelFolder = "Assets/ApocalypticCity";
    public const string WalkScene = LevelFolder + "/Scenes/Apocalyptic City Walk.unity";
    public const string ShowcaseScene = LevelFolder + "/Scenes/Apocalyptic City Asset Showcase.unity";
    public const string VolumeProfilePath = LevelFolder + "/Settings/Apocalyptic City Volume.asset";
    const string VendorWalkScene = VendorFolder + "/Scenes/SCENE_Apocalyptic_World.unity";
    const string VendorShowcaseScene = VendorFolder + "/Scenes/SCENE_Apocalyptic_World_Assets.unity";
    const string ForestWalkScene = "Assets/StyleHexForest/Scenes/StyleHex Forest Walk.unity";
    const string ElephantMaterial = "Assets/Elephant/Materials/M_Elephant.mat";
    public const string VolumeObjectName = "Global Volume (Apocalyptic City)";

    // Street spot used for the elephant in the earlier BG_City prototype.
    static readonly Vector3 WalkSpawn = new Vector3(-15f, 0f, -56f);
    const float WalkYaw = 0f;

    [MenuItem("Tools/Apocalyptic City/Set Up Level")]
    public static void SetUpFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(SetUp());
    }

    public static void SetUpBatch()
    {
        try { Debug.Log(SetUp()); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("Apocalyptic City setup failed: " + e); EditorApplication.Exit(1); }
    }

    public static string SetUp()
    {
        var log = new StringBuilder("Apocalyptic City setup\n");
        EnsureFolder(LevelFolder + "/Scenes");
        EnsureFolder(LevelFolder + "/Settings");
        MoveScene(VendorWalkScene, WalkScene, log);
        MoveScene(VendorShowcaseScene, ShowcaseScene, log);
        UpgradeMaterials(log);
        VolumeProfile profile = CreateVolumeProfile(log);
        SetUpScene(WalkScene, profile, WalkSpawn, WalkYaw, log);
        SetUpScene(ShowcaseScene, profile, null, 0f, log);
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

    // Built-in Standard / Standard (Specular setup) / Particles/Standard Surface -> URP, with URP's own upgraders.
    static void UpgradeMaterials(StringBuilder log)
    {
        var upgraders = new List<MaterialUpgrader>
        {
            new StandardUpgrader("Standard"),
            new StandardUpgrader("Standard (Specular setup)"),
            new ParticleUpgrader("Particles/Standard Surface"),
        };
        var oldShaders = new HashSet<string>(upgraders.Select(u => u.OldShaderPath));
        int upgraded = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { VendorFolder }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (!material || !material.shader || !oldShaders.Contains(material.shader.name)) continue;
            MaterialUpgrader.Upgrade(material, upgraders, MaterialUpgrader.UpgradeFlags.None);
            EditorUtility.SetDirty(material);
            upgraded++;
        }
        log.AppendLine($"materials upgraded to URP: {upgraded}");
    }

    // The pack's Post Processing v2 profile, rebuilt with URP Volume overrides. URP has no auto exposure or
    // screen-space reflections; depth of field was already off in the playable prototype.
    static VolumeProfile CreateVolumeProfile(StringBuilder log)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile) return profile;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        var tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.mode.Override(TonemappingMode.ACES);
        var colour = profile.Add<ColorAdjustments>(true);
        colour.postExposure.Override(1f);
        colour.contrast.Override(26f);
        colour.saturation.Override(-10f);
        var balance = profile.Add<WhiteBalance>(true);
        balance.temperature.Override(-1f);
        balance.tint.Override(15f);
        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.4f);
        vignette.smoothness.Override(0.2f);
        vignette.color.Override(Color.black);
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(1f);
        bloom.scatter.Override(0.75f);
        bloom.tint.Override(new Color(0.4766f, 0.5912f, 0.6604f));
        foreach (VolumeComponent component in profile.components)
        {
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
        }
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        log.AppendLine($"created {VolumeProfilePath}");
        return profile;
    }

    static void SetUpScene(string scenePath, VolumeProfile profile, Vector3? spawnHint, float yaw, StringBuilder log)
    {
        Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var transforms = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();

        // Post Processing v2 components have no script in this project.
        int missing = 0;
        foreach (Transform t in transforms) missing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

        // The pack has a wheel collider without a rigidbody; it cannot simulate and only logs errors.
        int wheels = 0;
        foreach (WheelCollider wheel in transforms.SelectMany(t => t.GetComponents<WheelCollider>()))
            if (!wheel.attachedRigidbody && wheel.enabled) { wheel.enabled = false; wheels++; }

        // URP post-processing.
        if (!scene.GetRootGameObjects().Any(r => r.name == VolumeObjectName))
        {
            var volumeObject = new GameObject(VolumeObjectName);
            var volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 1f;
            volume.sharedProfile = profile;
            SceneManager.MoveGameObjectToScene(volumeObject, scene);
        }

        Camera original = transforms.Select(t => t.GetComponent<Camera>())
            .Where(c => c && !c.GetComponent<ForestElephantCamera>())
            .OrderByDescending(c => c.CompareTag("MainCamera")).ThenByDescending(c => c.enabled).FirstOrDefault();
        // The showcase lays the assets out on a display floor with no colliders at all. Give every model a mesh
        // collider so the elephant walks on the floor and bumps into the assets instead of passing through them.
        if (!transforms.Any(t => t.TryGetComponent(out Collider c) && c.enabled && !(c is WheelCollider)))
            AddMeshColliders(transforms, scenePath, log);

        bool hasPlayer = transforms.Any(t => t.GetComponent<ForestElephantMotor>());
        if (!hasPlayer)
        {
            // Spawn: the given street spot, or where the scene's own camera looks at the ground.
            if (!spawnHint.HasValue && original) yaw = original.transform.eulerAngles.y;
            Vector3 hint = spawnHint ?? LookAtGround(original);
            Vector3 feet = FindGround(hint, out string ground);
            if (ground == null) throw new InvalidOperationException($"No walkable ground near {hint} in {scenePath}");
            feet = ClearSpot(feet, Quaternion.Euler(0f, yaw, 0f) * Vector3.back);
            ImportPlayer(scene, feet, yaw, log);
            log.AppendLine($"{Path.GetFileNameWithoutExtension(scenePath)}: elephant at {feet} yaw {yaw:F0} on {ground}");
        }

        // Only the elephant's follow camera renders and listens.
        foreach (Camera camera in transforms.Select(t => t.GetComponent<Camera>()).Where(c => c))
        {
            if (camera.GetComponent<ForestElephantCamera>()) continue;
            camera.enabled = false;
            if (camera.TryGetComponent(out AudioListener listener)) listener.enabled = false;
            if (camera.CompareTag("MainCamera")) camera.tag = "Untagged";
        }
        foreach (ForestElephantCamera follow in UnityEngine.Object.FindObjectsByType<ForestElephantCamera>(FindObjectsInactive.Include))
        {
            Camera camera = follow.GetComponent<Camera>();
            camera.farClipPlane = Mathf.Max(camera.farClipPlane, 1000f);
            if (original) { camera.clearFlags = original.clearFlags; camera.backgroundColor = original.backgroundColor; }
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }

        if (missing > 0 || wheels > 0) log.AppendLine($"{Path.GetFileNameWithoutExtension(scenePath)}: removed {missing} missing scripts, disabled {wheels} wheel colliders");
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save " + scenePath);
    }

    // Highest walkable surface under the hint (searching 8 m above to 30 m below), ignoring the player and cameras.
    static Vector3 FindGround(Vector3 hint, out string colliderName)
    {
        Physics.SyncTransforms();
        var hit = Physics.RaycastAll(hint + Vector3.up * 8f, Vector3.down, 38f, ~0, QueryTriggerInteraction.Ignore)
            .Where(h => h.normal.y > 0.7f && !h.collider.GetComponentInParent<ForestElephantMotor>() && !h.collider.GetComponentInParent<Camera>())
            .OrderBy(h => h.distance).FirstOrDefault();
        colliderName = hit.collider ? hit.collider.name : null;
        return hit.collider ? hit.point + Vector3.up * 0.05f : hint;
    }

    static void AddMeshColliders(Transform[] transforms, string scenePath, StringBuilder log)
    {
        int added = 0;
        foreach (MeshFilter filter in transforms.Select(t => t.GetComponent<MeshFilter>()).Where(f => f && f.sharedMesh))
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (!renderer || !renderer.enabled || !filter.gameObject.activeInHierarchy) continue;
            // Only the most detailed LOD gets a collider.
            LODGroup lod = filter.GetComponentInParent<LODGroup>();
            if (lod && !lod.GetLODs().Take(1).SelectMany(l => l.renderers).Contains(renderer)) continue;
            filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            added++;
        }
        log.AppendLine($"{Path.GetFileNameWithoutExtension(scenePath)}: added {added} mesh colliders");
    }

    // Where the camera's view centre meets the ground (or 60 m ahead if it does not).
    static Vector3 LookAtGround(Camera camera)
    {
        if (!camera) return Vector3.zero;
        Physics.SyncTransforms();
        var ray = new Ray(camera.transform.position, camera.transform.forward);
        return Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : ray.GetPoint(60f);
    }

    // Steps back from the spot until the elephant's capsule fits without touching anything but the ground.
    static Vector3 ClearSpot(Vector3 feet, Vector3 back)
    {
        for (int i = 0; i < 40; i++)
        {
            Vector3 candidate = FindGround(feet + back * i, out string ground);
            if (ground == null) continue;
            bool blocked = Physics.OverlapCapsule(candidate + Vector3.up * 1.0f, candidate + Vector3.up * 2.5f, 0.9f, ~0, QueryTriggerInteraction.Ignore)
                .Any(c => !c.GetComponentInParent<ForestElephantMotor>());
            if (!blocked) return candidate;
        }
        return feet;
    }

    // Brings the elephant, its follow camera and spawn point over from the forest walk scene (that scene is not saved),
    // then switches the elephant to its realistic URP material, which suits the city better than the forest's NPR look.
    static void ImportPlayer(Scene city, Vector3 feet, float yaw, StringBuilder log)
    {
        Scene forest = EditorSceneManager.OpenScene(ForestWalkScene, OpenSceneMode.Additive);
        try
        {
            var forestTransforms = forest.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            GameObject player = forestTransforms.Select(t => t.GetComponent<ForestElephantMotor>()).First(m => m).gameObject;
            GameObject cameraObject = forestTransforms.Select(t => t.GetComponent<ForestElephantCamera>()).First(c => c).gameObject;
            var motor = player.GetComponent<ForestElephantMotor>();
            GameObject spawn = motor.spawnPoint ? motor.spawnPoint.gameObject : null;
            foreach (GameObject go in new[] { player, cameraObject, spawn })
            {
                if (!go) continue;
                if (go.transform.parent) go.transform.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(go, city);
            }
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            if (spawn)
            {
                spawn.name = "Elephant Spawn Point";
                spawn.transform.SetPositionAndRotation(feet, facing);
            }
            player.transform.SetPositionAndRotation(feet, facing);

            var realistic = AssetDatabase.LoadAssetAtPath<Material>(ElephantMaterial);
            foreach (SkinnedMeshRenderer skin in player.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name.Contains("Outline")) { skin.gameObject.SetActive(false); continue; }
                if (realistic) skin.sharedMaterials = Enumerable.Repeat(realistic, skin.sharedMaterials.Length).ToArray();
            }

            var follow = cameraObject.GetComponent<ForestElephantCamera>();
            follow.yaw = yaw;
            Quaternion view = Quaternion.Euler(follow.pitch, yaw, 0f);
            cameraObject.transform.SetPositionAndRotation(feet + follow.targetOffset + view * Vector3.back * follow.distance, view);
            log.AppendLine($"imported elephant player, camera and spawn from {Path.GetFileName(ForestWalkScene)}");
        }
        finally
        {
            EditorSceneManager.CloseScene(forest, true); // discard: the forest scene is left untouched
        }
    }
}
