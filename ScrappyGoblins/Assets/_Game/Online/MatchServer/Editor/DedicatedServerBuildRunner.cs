#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrappyGoblins.Online.MatchServer.Editor
{
    /// <summary>
    /// Reproducible Editor & CLI build pipeline for the Linux x86_64 headless Dedicated Server (NET-002).
    /// Builds directly from Assets/_Game/Settings/BuildProfiles/Server_Linux.asset so the committed Build Profile
    /// (scene list, player settings overrides, server subtarget) is the single source of build settings.
    /// </summary>
    public static class DedicatedServerBuildRunner
    {
        public const string LogPrefix = "[NET-002][BUILD]";
        public const string ServerLinuxProfilePath = "Assets/_Game/Settings/BuildProfiles/Server_Linux.asset";
        public const string ExecutableFileName = "scrappy-goblins-server.x86_64";

        [MenuItem("Scrappy Goblins/Dedicated Server/Build Server_Linux (Linux x86_64 Headless)")]
        public static void BuildLinux64ServerFromMenu()
        {
            BuildLinux64Server(DefaultOutputDirectory(), developmentBuild: false);
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                bool devBuild = HasFlag(args, "-developmentServerBuild");
                string outputDir = ReadFlagValue(args, "-serverOutput") ?? DefaultOutputDirectory();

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
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ServerLinuxProfilePath);
            if (profile == null)
            {
                Debug.LogError($"{LogPrefix}[FATAL] Build Profile not found at '{ServerLinuxProfilePath}'.");
                return false;
            }

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64))
            {
                Debug.LogError(
                    $"{LogPrefix}[FATAL] Build target 'StandaloneLinux64' (Dedicated Server) is not installed in this Unity Editor. " +
                    "Install 'Linux Dedicated Server Build Support' in Unity Hub.");
                return false;
            }

            string fullOutputDir = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(fullOutputDir);
            string executablePath = Path.Combine(fullOutputDir, ExecutableFileName);

            string[] scenes = profile.GetScenesForBuild().Where(s => s.enabled).Select(s => s.path).ToArray();
            Debug.Log(
                $"{LogPrefix} Starting Server_Linux build from profile '{ServerLinuxProfilePath}': " +
                $"development={developmentBuild}, scenes=[{string.Join(", ", scenes)}], output='{executablePath}'.");

            BuildOptions options = BuildOptions.CompressWithLz4;
            if (developmentBuild)
            {
                options |= BuildOptions.Development;
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = executablePath,
                options = options
            });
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

        private static string DefaultOutputDirectory()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            return Path.Combine(repoRoot, "builds", "server", "linux-x64");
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
