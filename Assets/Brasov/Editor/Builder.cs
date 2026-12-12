using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Brasov.EditorTools
{
    /// <summary>
    /// Player builds from the Brasov menu, and from the command line for CI:
    /// <c>Unity -batchmode -quit -projectPath . -executeMethod Brasov.EditorTools.Builder.BuildFromCommandLine -buildTarget StandaloneWindows64 -buildPath Builds/Windows</c>
    /// </summary>
    public static class Builder
    {
        const string ExeName = "DupaBlocurileGri";

        [MenuItem("Brasov/Build/Windows (64-bit)", priority = 20)]
        static void BuildWindows() => BuildInteractive(BuildTarget.StandaloneWindows64, "Builds/Windows");

        [MenuItem("Brasov/Build/Linux (64-bit)", priority = 21)]
        static void BuildLinux() => BuildInteractive(BuildTarget.StandaloneLinux64, "Builds/Linux");

        [MenuItem("Brasov/Build/macOS", priority = 22)]
        static void BuildMac() => BuildInteractive(BuildTarget.StandaloneOSX, "Builds/macOS");

        [MenuItem("Brasov/Open Save Folder", priority = 40)]
        static void OpenSaves()
        {
            string dir = Path.Combine(Application.persistentDataPath, "DupaBlocurileGri");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        static void BuildInteractive(BuildTarget target, string folder)
        {
            var report = Build(target, folder, false);
            bool ok = report != null && report.summary.result == BuildResult.Succeeded;
            if (ok) EditorUtility.RevealInFinder(OutputPath(target, folder));
            else EditorUtility.DisplayDialog("Brasov", "The build failed. See the Console for details.", "OK");
        }

        /// <summary>Entry point for <c>-executeMethod</c>. Reads <c>-buildTarget</c> and <c>-buildPath</c>; exits with 1 on failure.</summary>
        public static void BuildFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            var target = EditorUserBuildSettings.activeBuildTarget;
            string folder = null, fullPath = null;
            bool development = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-buildTarget" && i + 1 < args.Length && Enum.TryParse(args[i + 1], true, out BuildTarget t)) target = t;
                if (args[i] == "-buildPath" && i + 1 < args.Length) folder = args[i + 1];
                // GameCI's unity-builder passes the whole output path, file name included.
                if (args[i] == "-customBuildPath" && i + 1 < args.Length) fullPath = args[i + 1];
                if (args[i] == "-development") development = true;
            }
            if (string.IsNullOrEmpty(folder)) folder = "Builds/" + target;
            var report = Build(target, folder, development, fullPath);
            bool ok = report != null && report.summary.result == BuildResult.Succeeded;
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static BuildReport Build(BuildTarget target, string folder, bool development, string fullPath = null)
        {
            // A fresh checkout (CI) has none of the generated settings yet.
            ProjectSetup.Run(false);
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ProjectSetup.ScenePath) == null)
            {
                Debug.LogError("[Brasov] The startup scene is missing: " + ProjectSetup.ScenePath);
                return null;
            }
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = string.IsNullOrEmpty(fullPath) ? OutputPath(target, folder) : fullPath,
                target = target,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[Brasov] Build {s.result}: {s.outputPath} · {s.totalSize / (1024 * 1024)} MB · {s.totalErrors} errors · {s.totalTime}");
            return report;
        }

        static string OutputPath(BuildTarget target, string folder)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return Path.Combine(folder, ExeName + ".exe");
                case BuildTarget.StandaloneOSX:
                    return Path.Combine(folder, ExeName + ".app");
                default:
                    return Path.Combine(folder, ExeName);
            }
        }
    }
}
