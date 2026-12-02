using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class StandaloneMacBuild
{
    const string ScenePath = "Assets/StudentWork/Scenes/Meadow Summer.unity";
    const string DefaultOutput = "Builds/macOS/DigiPhant.app";
    const string BridgeSource = "Builds/Support/DigiPhantBridge";
    const string IconPath = "Assets/StudentWork/Icon/DigiPhantIcon.png"; // source: Tools/icon/DigiPhantIcon.svg

    [MenuItem("DigiPhant/Build macOS Standalone")]
    public static void BuildFromMenu() => Build();

    // Command-line entry point:
    // Unity -batchmode -quit -projectPath ... -executeMethod StandaloneMacBuild.Build
    public static void Build()
    {
        string root = Directory.GetParent(Application.dataPath).FullName;
        string output = Path.GetFullPath(Path.Combine(root, CommandLineOutput() ?? DefaultOutput));
        string bridge = Path.GetFullPath(Path.Combine(root, BridgeSource));
        string bridgeExecutable = Path.Combine(bridge, "DigiPhantBridge");

        if (!File.Exists(bridgeExecutable))
            throw new FileNotFoundException(
                "Build the standalone camera helper before running the Unity build.", bridgeExecutable);

        ApplyAppIcon();
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = output,
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None
        });

        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException(
                $"macOS build failed: {report.summary.result}, {report.summary.totalErrors} errors");

        string tracking = Path.Combine(output, "Contents/Resources/DigiPhantTracking/DigiPhantBridge");
        if (Directory.Exists(tracking)) Directory.Delete(tracking, true);
        CopyDirectory(bridge, tracking);

        Run("/usr/bin/xattr", $"-cr {Quote(output)}");
        Run("/usr/bin/codesign", $"--force --deep --sign - {Quote(output)}");
        UnityEngine.Debug.Log($"DIGIPHANT_STANDALONE_BUILD_OK {output}");
    }

    // Uses the DigiPhant icon as the default player icon unless the team has already chosen one.
    [MenuItem("DigiPhant/Apply App Icon")]
    public static void ApplyAppIcon()
    {
        var current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        if (current.Length > 0 && current[0] != null) return;

        var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
        if (importer == null)
            throw new FileNotFoundException("App icon texture is missing.", IconPath);
        importer.textureType = TextureImporterType.Default;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
        UnityEngine.Debug.Log("DigiPhant app icon set from " + IconPath);
    }

    static string CommandLineOutput()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-buildOutput") return args[i + 1];
        return null;
    }

    static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        foreach (string directory in Directory.GetDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    static void Run(string executable, string arguments)
    {
        var info = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var process = Process.Start(info))
        {
            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException(
                    $"{Path.GetFileName(executable)} failed ({process.ExitCode}): {stderr}\n{stdout}");
        }
    }

    static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
}
