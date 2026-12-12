#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrappyGoblins.Online.MatchServer.Editor
{
    /// <summary>
    /// Reproducible Editor & CLI build pipeline for the Linux x86_64 headless Dedicated Server (NET-002).
    /// Reads the server scene list from Assets/_Game/Settings/BuildProfiles/Server_Linux.asset
    /// so build automation stays synchronized with the committed Server_Linux Build Profile.
    /// </summary>
    public static class DedicatedServerBuildRunner
    {
        public const string LogPrefix = "[NET-002][BUILD]";
        public const string ServerLinuxProfilePath = "Assets/_Game/Settings/BuildProfiles/Server_Linux.asset";
        public const string FallbackServerScenePath = "Assets/_Game/Scenes/Arenas/Arena_Prototype.unity";
        public const string ExecutableFileName = "scrappy-goblins-server.x86_64";

        [MenuItem("Scrappy Goblins/Dedicated Server/Build Server_Linux (Linux x86_64 Headless)")]
        public static void BuildLinux64ServerFromMenu()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outputDir = Path.Combine(repoRoot, "builds", "server", "linux-x64");
            BuildLinux64Server(outputDir, developmentBuild: false);
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                bool devBuild = HasFlag(args, "-developmentServerBuild");

                string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
                string defaultDir = Path.Combine(repoRoot, "builds", "server", "linux-x64");
                string outputDir = ReadFlagValue(args, "-serverOutput") ?? defaultDir;

                bool ok = BuildLinux64Server(outputDir, devBuild);
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(ok ? 0 : 1);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"{LogPrefix}[FATAL] Unexpected build exception: {ex}");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
            }
        }

        public static bool BuildLinux64Server(string outputDirectory, bool developmentBuild)
        {
            string[] scenes = ResolveServerScenes();
            string fullOutputDir = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(fullOutputDir);

            string executablePath = Path.Combine(fullOutputDir, ExecutableFileName);
            Debug.Log(
                $"{LogPrefix} Starting Server_Linux build: target={BuildTarget.StandaloneLinux64}, subtarget=Server, " +
                $"development={developmentBuild}, scenes=[{string.Join(", ", scenes)}], output='{executablePath}'.");

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64))
            {
                Debug.LogError(
                    $"{LogPrefix}[FATAL] Build target 'StandaloneLinux64' (Dedicated Server) is not installed in this Unity Editor. " +
                    "Install 'Linux Dedicated Server Build Support' in Unity Hub.");
                return false;
            }

            BuildOptions options = BuildOptions.CompressWithLz4;
            if (developmentBuild)
            {
                options |= BuildOptions.Development;
            }

            var buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = executablePath,
                target = BuildTarget.StandaloneLinux64,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                options = options
            };

            BuildReport report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(
                    $"{LogPrefix}[SUCCESS] Built Dedicated Server executable at '{executablePath}' " +
                    $"(size={summary.totalSize} bytes, time={summary.totalTime.TotalSeconds:0.1}s, warnings={summary.totalWarnings}).");
                return true;
            }

            Debug.LogError(
                $"{LogPrefix}[FAILED] Dedicated Server build ended with result={summary.result} " +
                $"(errors={summary.totalErrors}, warnings={summary.totalWarnings}).");
            return false;
        }

        public static string[] ResolveServerScenes()
        {
            var profileObj = AssetDatabase.LoadMainAssetAtPath(ServerLinuxProfilePath);
            if (profileObj != null)
            {
                var so = new SerializedObject(profileObj);
                var scenesProp = so.FindProperty("m_Scenes");
                if (scenesProp != null && scenesProp.isArray)
                {
                    var enabledScenes = new List<string>();
                    for (int i = 0; i < scenesProp.arraySize; i++)
                    {
                        var entry = scenesProp.GetArrayElementAtIndex(i);
                        bool enabled = entry.FindPropertyRelative("m_enabled")?.boolValue ?? false;
                        string path = entry.FindPropertyRelative("m_path")?.stringValue ?? string.Empty;
                        if (enabled && !string.IsNullOrWhiteSpace(path))
                        {
                            enabledScenes.Add(path);
                        }
                    }

                    if (enabledScenes.Count > 0)
                    {
                        return enabledScenes.ToArray();
                    }
                }
            }

            Debug.LogWarning($"{LogPrefix} Could not read enabled scenes from '{ServerLinuxProfilePath}'; falling back to '{FallbackServerScenePath}'.");
            return new[] { FallbackServerScenePath };
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ReadFlagValue(string[] args, string flag)
        {
            if (args == null) return null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1]?.Trim();
                }
            }
            return null;
        }
    }
}
#endif
