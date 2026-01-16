using UnityEditor;
using UnityEngine;
using System;
using System.IO;
using System.Linq;
using UnityEditor.Build.Reporting;

/// <summary>
/// Build script for automated command-line builds.
/// Called by build.sh and build.ps1 scripts.
/// </summary>
public class BuildScript
{
    // Default build settings
    private static readonly string GameName = "DroneSwarm";
    private static readonly string DefaultScene = "Assets/Terrain/Scenes/TerrainDemoScene.unity";

    /// <summary>
    /// Main build entry point called from command line.
    /// Parses command line arguments and triggers the appropriate build.
    /// </summary>
    public static void Build()
    {
        Debug.Log("=== Drone Swarm Build Script ===");

        // Parse command line arguments
        string[] args = Environment.GetCommandLineArgs();
        string buildPath = GetArgValue(args, "-buildPath");
        bool isDevelopment = HasArg(args, "-development");
        BuildTarget target = GetBuildTarget(args);

        if (string.IsNullOrEmpty(buildPath))
        {
            // Default build path based on target
            string targetFolder = GetTargetFolderName(target);
            buildPath = Path.Combine("Builds", targetFolder, GetDefaultExecutableName(target));
        }

        Debug.Log($"Build Target: {target}");
        Debug.Log($"Build Path: {buildPath}");
        Debug.Log($"Development Build: {isDevelopment}");

        // Get scenes to build
        string[] scenes = GetScenesToBuild();
        Debug.Log($"Scenes to build: {string.Join(", ", scenes)}");

        // Configure build options
        BuildPlayerOptions buildOptions = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = buildPath,
            target = target,
            options = isDevelopment ? BuildOptions.Development : BuildOptions.None
        };

        // Execute build
        BuildReport report = BuildPipeline.BuildPlayer(buildOptions);
        BuildSummary summary = report.summary;

        // Report results
        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"Build succeeded: {summary.totalSize} bytes");
            Debug.Log($"Build time: {summary.totalTime}");
            EditorApplication.Exit(0);
        }
        else
        {
            Debug.LogError($"Build failed: {summary.result}");
            foreach (var step in report.steps)
            {
                foreach (var message in step.messages)
                {
                    if (message.type == LogType.Error || message.type == LogType.Exception)
                    {
                        Debug.LogError($"  {message.content}");
                    }
                }
            }
            EditorApplication.Exit(1);
        }
    }

    /// <summary>
    /// Get scenes to include in the build.
    /// Returns scenes from build settings or default scene.
    /// </summary>
    private static string[] GetScenesToBuild()
    {
        // Try to get scenes from build settings
        var buildScenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();

        if (buildScenes.Length > 0)
        {
            return buildScenes;
        }

        // Fall back to default scene
        if (File.Exists(DefaultScene))
        {
            return new string[] { DefaultScene };
        }

        // Find any scene as last resort
        string[] allScenes = AssetDatabase.FindAssets("t:Scene")
            .Select(guid => AssetDatabase.GUIDToAssetPath(guid))
            .Where(path => !path.Contains("/Editor/"))
            .ToArray();

        if (allScenes.Length > 0)
        {
            Debug.LogWarning($"No build scenes configured. Using first found scene: {allScenes[0]}");
            return new string[] { allScenes[0] };
        }

        Debug.LogError("No scenes found to build!");
        return new string[0];
    }

    /// <summary>
    /// Parse build target from command line arguments.
    /// </summary>
    private static BuildTarget GetBuildTarget(string[] args)
    {
        string targetArg = GetArgValue(args, "-buildTarget");

        if (string.IsNullOrEmpty(targetArg))
        {
            // Default to current platform
            return EditorUserBuildSettings.activeBuildTarget;
        }

        switch (targetArg.ToLower())
        {
            case "win64":
            case "standalonewindows64":
                return BuildTarget.StandaloneWindows64;

            case "win":
            case "standalonewindows":
                return BuildTarget.StandaloneWindows;

            case "osx":
            case "osxuniversal":
            case "standaloneosx":
                return BuildTarget.StandaloneOSX;

            case "linux64":
            case "standalonelinux64":
                return BuildTarget.StandaloneLinux64;

            case "android":
                return BuildTarget.Android;

            case "ios":
                return BuildTarget.iOS;

            case "webgl":
                return BuildTarget.WebGL;

            default:
                Debug.LogWarning($"Unknown build target '{targetArg}', using current platform");
                return EditorUserBuildSettings.activeBuildTarget;
        }
    }

    /// <summary>
    /// Get folder name for build target.
    /// </summary>
    private static string GetTargetFolderName(BuildTarget target)
    {
        switch (target)
        {
            case BuildTarget.StandaloneWindows64:
            case BuildTarget.StandaloneWindows:
                return "Windows";
            case BuildTarget.StandaloneOSX:
                return "macOS";
            case BuildTarget.StandaloneLinux64:
                return "Linux";
            case BuildTarget.Android:
                return "Android";
            case BuildTarget.iOS:
                return "iOS";
            case BuildTarget.WebGL:
                return "WebGL";
            default:
                return target.ToString();
        }
    }

    /// <summary>
    /// Get default executable name for build target.
    /// </summary>
    private static string GetDefaultExecutableName(BuildTarget target)
    {
        switch (target)
        {
            case BuildTarget.StandaloneWindows64:
            case BuildTarget.StandaloneWindows:
                return $"{GameName}.exe";
            case BuildTarget.StandaloneOSX:
                return $"{GameName}.app";
            case BuildTarget.StandaloneLinux64:
                return GameName;
            case BuildTarget.Android:
                return $"{GameName}.apk";
            case BuildTarget.WebGL:
                return GameName;
            default:
                return GameName;
        }
    }

    /// <summary>
    /// Get value of a command line argument.
    /// </summary>
    private static string GetArgValue(string[] args, string argName)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(argName, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    /// <summary>
    /// Check if a command line argument is present.
    /// </summary>
    private static bool HasArg(string[] args, string argName)
    {
        return args.Any(a => a.Equals(argName, StringComparison.OrdinalIgnoreCase));
    }

    // Menu items for manual builds from Unity Editor

    [MenuItem("Build/Build Windows")]
    public static void BuildWindows()
    {
        BuildPlayer(BuildTarget.StandaloneWindows64, $"{GameName}.exe");
    }

    [MenuItem("Build/Build macOS")]
    public static void BuildMacOS()
    {
        BuildPlayer(BuildTarget.StandaloneOSX, $"{GameName}.app");
    }

    [MenuItem("Build/Build Linux")]
    public static void BuildLinux()
    {
        BuildPlayer(BuildTarget.StandaloneLinux64, GameName);
    }

    [MenuItem("Build/Build All Platforms")]
    public static void BuildAll()
    {
        BuildWindows();
        BuildMacOS();
        BuildLinux();
    }

    [MenuItem("Build/Open Builds Folder")]
    public static void OpenBuildsFolder()
    {
        string buildsPath = Path.GetFullPath("Builds");
        if (!Directory.Exists(buildsPath))
        {
            Directory.CreateDirectory(buildsPath);
        }
        EditorUtility.RevealInFinder(buildsPath);
    }

    /// <summary>
    /// Build player for a specific target from the Editor menu.
    /// </summary>
    private static void BuildPlayer(BuildTarget target, string executableName)
    {
        string targetFolder = GetTargetFolderName(target);
        string buildPath = Path.Combine("Builds", targetFolder, executableName);

        string[] scenes = GetScenesToBuild();

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = buildPath,
            target = target,
            options = BuildOptions.None
        };

        Debug.Log($"Building {target} to {buildPath}...");

        BuildReport report = BuildPipeline.BuildPlayer(options);

        if (report.summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"Build succeeded: {buildPath}");
            EditorUtility.RevealInFinder(buildPath);
        }
        else
        {
            Debug.LogError($"Build failed: {report.summary.result}");
        }
    }
}
