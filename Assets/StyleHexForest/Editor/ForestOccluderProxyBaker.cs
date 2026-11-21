using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bakes ForestOccluderProxies for every mesh in Assets/StyleHexForest/Meshes, so the elephant camera can tell
/// which trees and rocks really block its view. Rerun after adding or changing scenery meshes.
/// </summary>
public static class ForestOccluderProxyBaker
{
    const string MeshFolder = "Assets/StyleHexForest/Meshes";
    const string AssetPath = "Assets/StyleHexForest/Resources/" + ForestOccluderProxies.ResourcePath + ".asset";

    [MenuItem("Tools/StyleHex Forest/Bake Occluder Proxies")]
    public static void BakeFromMenu() => Debug.Log(Bake());

    public static void BakeBatch()
    {
        try { Debug.Log(Bake()); EditorApplication.Exit(0); }
        catch (System.Exception e) { Debug.LogError("Occluder proxy bake failed: " + e); EditorApplication.Exit(1); }
    }

    public static string Bake()
    {
        var proxies = AssetDatabase.LoadAssetAtPath<ForestOccluderProxies>(AssetPath);
        if (!proxies)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            proxies = ScriptableObject.CreateInstance<ForestOccluderProxies>();
            AssetDatabase.CreateAsset(proxies, AssetPath);
        }
        proxies.entries.Clear();
        int meshes = 0, spheres = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { MeshFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var seen = new HashSet<Mesh>();
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(asset is Mesh mesh) || !seen.Add(mesh)) continue;
                // Collision hulls (UCX_) are not drawn.
                if (mesh.name.StartsWith("UCX_")) continue;
                Vector4[] baked = ForestOccluderProxies.Bake(mesh.vertices, mesh.triangles, proxies.cellSize);
                proxies.entries.Add(new ForestOccluderProxies.Entry { mesh = mesh, spheres = baked });
                meshes++;
                spheres += baked.Length;
            }
        }
        EditorUtility.SetDirty(proxies);
        AssetDatabase.SaveAssets();
        return $"Occluder proxies baked: {meshes} meshes, {spheres} spheres ({proxies.cellSize} m cells) -> {AssetPath}";
    }
}
