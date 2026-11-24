using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor tools for the reusable eating interaction: give the elephant an EdibleEater, mark scene objects
/// as Edible (for example every P_Mushroom_Red_04_Summer instance), and validate the eating logic.
/// Changes are scene overrides with Undo; the vendor prefabs under Assets/ANGRY MESH are not modified.
/// Batch: Unity -batchmode -projectPath . -executeMethod EdibleSetup.RunValidationBatch
/// </summary>
public static class EdibleSetup
{
    public const string MushroomPrefabName = "P_Mushroom_Red_04_Summer";
    const string MouthBoneName = "elephant_Trunk7-nub_bone";

    [MenuItem("DigiPhant/Student/Eating/Add Eater To Elephant")]
    public static void AddEaterToElephant()
    {
        var motor = UnityEngine.Object.FindAnyObjectByType<ForestElephantMotor>();
        if (!motor) { Debug.LogError("No ForestElephantMotor elephant in the open scene."); return; }
        var eater = motor.GetComponent<EdibleEater>();
        if (!eater) eater = Undo.AddComponent<EdibleEater>(motor.gameObject);
        Undo.RecordObject(eater, "Configure EdibleEater");
        eater.motor = motor;
        eater.mouth = motor.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == MouthBoneName);
        if (!eater.mouth) Debug.LogWarning($"{MouthBoneName} not found; the eater measures from the elephant root. Assign Mouth by hand.");
        EditorSceneManager.MarkSceneDirty(motor.gameObject.scene);
        Selection.activeObject = eater;
        Debug.Log($"EdibleEater ready on {motor.name} (mouth: {(eater.mouth ? eater.mouth.name : "root")}). Press E near food in Play mode.");
    }

    [MenuItem("DigiPhant/Student/Eating/Make Red Mushrooms Edible")]
    public static void MakeMushroomsEdible() => MakeInstancesEdible(MushroomPrefabName);

    [MenuItem("DigiPhant/Student/Eating/Make Instances Of Selected Prefab Edible")]
    public static void MakeSelectedPrefabEdible()
    {
        var root = Selection.activeGameObject ? PrefabUtility.GetNearestPrefabInstanceRoot(Selection.activeGameObject) : null;
        var source = root ? PrefabUtility.GetCorrespondingObjectFromSource(root) : null;
        if (!source) { Debug.LogError("Select a prefab instance in the scene first."); return; }
        MakeInstancesEdible(source.name);
    }

    [MenuItem("DigiPhant/Student/Eating/Make Selected Objects Edible")]
    public static void MakeSelectedEdible()
    {
        int added = 0;
        foreach (var go in Selection.gameObjects)
            if (!go.GetComponent<Edible>()) { Undo.AddComponent<Edible>(go); added++; }
        Debug.Log($"Added Edible to {added} selected object(s).");
    }

    /// <summary>Adds Edible to every root instance in the open scenes whose source prefab has this name.</summary>
    public static int MakeInstancesEdible(string prefabName)
    {
        int added = 0, found = 0;
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            var go = t.gameObject;
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) continue;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            if (!source || source.name != prefabName) continue;
            found++;
            if (go.GetComponent<Edible>()) continue;
            Undo.AddComponent<Edible>(go);
            EditorSceneManager.MarkSceneDirty(go.scene);
            added++;
        }
        Debug.Log($"{prefabName}: {found} instance(s) in the open scene, Edible added to {added}.");
        return added;
    }

    [MenuItem("DigiPhant/Student/Eating/Validate Eating Logic")]
    public static void RunValidationFromMenu()
    {
        try { Debug.Log(RunValidation()); }
        catch (Exception e) { Debug.LogError("Eating validation failed: " + e.Message); }
    }

    public static void RunValidationBatch()
    {
        try { Debug.Log(RunValidation()); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogError("Eating validation failed: " + e); EditorApplication.Exit(1); }
    }

    /// <summary>Builds temporary objects, checks reach, nearest choice, single consumption and events, then cleans up.</summary>
    public static string RunValidation()
    {
        var log = new StringBuilder("Eating validation passed\n");
        var temp = new GameObject("__EdibleValidation") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var eaterGo = new GameObject("Eater"); eaterGo.transform.SetParent(temp.transform);
            var mouth = new GameObject("Mouth").transform; mouth.SetParent(eaterGo.transform);
            mouth.position = new Vector3(1000, 0, 1000);
            var eater = eaterGo.AddComponent<EdibleEater>();
            eater.mouth = mouth; eater.reachRadius = 1.5f; eater.trigger = EdibleEater.Trigger.ScriptOnly;

            Edible Make(string n, Vector3 offset, float nutrition)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = n; go.transform.SetParent(temp.transform);
                go.transform.position = mouth.position + offset;
                var e = go.AddComponent<Edible>();
                e.nutrition = nutrition; e.consumeSeconds = 0f;
                return e;
            }
            var self = eaterGo.AddComponent<Edible>();
            Check(eater.FindNearest() == null, "an eater never picks an Edible on itself");
            UnityEngine.Object.DestroyImmediate(self);
            var near = Make("Near", new Vector3(0.5f, 0, 0), 2f);
            var mid = Make("Mid", new Vector3(0, 0, 1.2f), 3f);
            var far = Make("Far", new Vector3(3f, 0, 0), 5f);

            int eatenEvents = 0;
            near.onEaten.AddListener(() => eatenEvents++);
            Edible reported = null;
            eater.onAte.AddListener(e => reported = e);

            Check(Edible.Available.Contains(near) && Edible.Available.Contains(far), "edibles register themselves when enabled");
            Check(eater.FindNearest() == near, "nearest edible in reach is chosen");
            Check(eater.TryEatNearest(), "eating the nearest edible succeeds");
            Check(eatenEvents == 1 && reported == near, "onEaten and onAte fire once with the eaten food");
            Check(!near.IsAvailable && !Edible.Available.Contains(near), "eaten food leaves the available list");
            Check(!near.GetComponent<Renderer>().enabled && !near.GetComponent<Collider>().enabled, "eaten food hides its renderer and collider");
            Check(!near.Consume(eater) && eatenEvents == 1, "food cannot be eaten twice");
            log.AppendLine("- nearest in reach eaten once, events fired, hidden afterwards");

            Check(eater.TryEatNearest() && !mid.IsAvailable, "next nearest edible in reach is eaten");
            Check(!eater.TryEatNearest() && far.IsAvailable, "food beyond reach is left alone");
            far.extraReach = 2f;
            Check(eater.FindNearest() == far, "extraReach extends reach for large food");
            log.AppendLine("- out-of-reach food ignored; extraReach respected");

            Check(eater.EatenCount == 2 && Mathf.Approximately(eater.TotalNutrition, 5f), "eater totals count and nutrition");
            near.regrowSeconds = 0f; near.Respawn();
            Check(near.IsAvailable && near.GetComponent<Renderer>().enabled, "Respawn restores the food");
            log.AppendLine("- totals tracked; respawn restores availability");
        }
        finally { UnityEngine.Object.DestroyImmediate(temp); }
        return log.ToString();
    }

    static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("Expected: " + what);
    }
}
