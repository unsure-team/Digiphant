using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Import rules for meshes/textures exported from the StyleHex UE package.
// Only touches assets under Assets/StyleHexForest.
internal sealed class StyleHexImportSettings : AssetPostprocessor
{
    const string Root = "Assets/StyleHexForest/";

    void OnPreprocessModel()
    {
        if (!assetPath.StartsWith(Root)) return;
        var importer = (ModelImporter)assetImporter;
        importer.globalScale = 1;
        importer.useFileScale = true;          // UE FBX is in centimetres
        importer.bakeAxisConversion = true;    // Z-up FBX -> Y-up mesh data
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importBlendShapes = false;
        importer.importVisibility = false;
        importer.addCollider = false;
        importer.isReadable = assetPath.Contains("/Terrain/");
        importer.importNormals = ModelImporterNormals.Import;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.generateSecondaryUV = false;
    }

    void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.StartsWith(Root)) return;
        // UE exports simple collision as UCX_/UBX_/USP_ meshes: turn them into hidden convex colliders.
        foreach (var t in root.GetComponentsInChildren<Transform>(true).ToArray())
        {
            string n = t.name;
            if (!(n.StartsWith("UCX_") || n.StartsWith("UBX_") || n.StartsWith("USP_") || n.StartsWith("UCP_"))) continue;
            var filter = t.GetComponent<MeshFilter>();
            var renderer = t.GetComponent<MeshRenderer>();
            if (filter && filter.sharedMesh)
            {
                var collider = t.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = true;
            }
            if (renderer) Object.DestroyImmediate(renderer);
            if (filter) Object.DestroyImmediate(filter);
        }
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Root + "Textures/")) return;
        var importer = (TextureImporter)assetImporter;
        string name = Path.GetFileNameWithoutExtension(assetPath);
        bool mask = name.Contains("Opacity");
        bool normal = name.EndsWith("_N");
        bool linear = mask || normal || name.EndsWith("_ORM") || name.Contains("Noise") || name.Contains("Gradient") || name.Contains("Grid_Mask");
        importer.textureType = normal ? TextureImporterType.NormalMap : mask ? TextureImporterType.SingleChannel : TextureImporterType.Default;
        if (normal) importer.flipGreenChannel = true;   // UE normal maps are DirectX (Y-); Unity expects OpenGL (Y+)
        if (mask)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(settings);
        }
        importer.sRGBTexture = !linear;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Bilinear;
        importer.anisoLevel = 2;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Compressed;
    }
}
