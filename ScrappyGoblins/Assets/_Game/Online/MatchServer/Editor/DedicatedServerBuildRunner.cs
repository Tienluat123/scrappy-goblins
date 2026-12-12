#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrappyGoblins.Online.MatchServer.Editor
{
    /// <summary>
    /// Reproducible Editor & CLI build pipeline for the headless Dedicated Server baseline (NET-002).
    /// Reads the server scene list from Assets/_Game/Settings/BuildProfiles/Server_Linux.asset
    /// so build automation stays synchronized with the committed Server_Linux Build Profile.
    /// </summary>
    public static class DedicatedServerBuildRunner
    {
        public const string LogPrefix = "[NET-002][BUILD]";
        public const string ServerLinuxProfilePath = "Assets/_Game/Settings/BuildProfiles/Server_Linux.asset";
        public const string FallbackServerScenePath = "Assets/_Game/Scenes/Arenas/Arena_Prototype.unity";
        public const string BinaryBaseName = "scrappy-goblins-server";

        [MenuItem("Scrappy Goblins/Dedicated Server/Build Server_Linux (Linux x86_64 Headless)")]
        public static void BuildLinux64ServerFromMenu()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outputDir = Path.Combine(repoRoot, "builds", "server", "linux-x64");
            BuildServer(BuildTarget.StandaloneLinux64, outputDir, developmentBuild: false);
        }

        [MenuItem("Scrappy Goblins/Dedicated Server/Build Host-OS Dedicated Server")]
        public static void BuildHostOsServerFromMenu()
        {
            BuildTarget hostTarget = GetCurrentHostStandaloneTarget();
            string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outputDir = Path.Combine(repoRoot, "builds", "server", GetTargetFolderSlug(hostTarget));
            BuildServer(hostTarget, outputDir, developmentBuild: false);
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                BuildTarget target = ResolveRequestedTarget(args);
                bool devBuild = HasFlag(args, "-developmentServerBuild");

                string repoRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
                string defaultDir = Path.Combine(repoRoot, "builds", "server", GetTargetFolderSlug(target));
                string outputDir = ReadFlagValue(args, "-serverOutput") ?? defaultDir;

                bool ok = BuildServer(target, outputDir, devBuild);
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

        public static bool BuildServer(BuildTarget target, string outputDirectory, bool developmentBuild)
        {
            string[] scenes = ResolveServerScenes();
            string fullOutputDir = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(fullOutputDir);

            string executablePath = Path.Combine(fullOutputDir, GetExecutableFileName(target));
            Debug.Log(
                $"{LogPrefix} Starting Dedicated Server build: target={target}, subtarget=Server, " +
                $"development={developmentBuild}, scenes=[{string.Join(", ", scenes)}], output='{executablePath}'.");

            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                Debug.LogError(
                    $"{LogPrefix}[FATAL] Build target '{target}' (Dedicated Server) is not installed in this Unity Editor. " +
                    "Install the corresponding Dedicated Server Build Support module in Unity Hub.");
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
                target = target,
                subtarget = (int)StandaloneBuildSubtarget.Server,
                options = options
            };

            BuildReport report;
            using (CreateUrpGlobalSettingsDowngradeGuard())
            {
                report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            }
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

        private static BuildTarget ResolveRequestedTarget(string[] args)
        {
            string raw = ReadFlagValue(args, "-serverTarget");
            if (string.IsNullOrWhiteSpace(raw) || string.Equals(raw, "linux64", StringComparison.OrdinalIgnoreCase))
            {
                return BuildTarget.StandaloneLinux64;
            }

            if (string.Equals(raw, "host", StringComparison.OrdinalIgnoreCase))
            {
                return GetCurrentHostStandaloneTarget();
            }

            if (string.Equals(raw, "win64", StringComparison.OrdinalIgnoreCase))
            {
                return BuildTarget.StandaloneWindows64;
            }

            if (string.Equals(raw, "macos", StringComparison.OrdinalIgnoreCase))
            {
                return BuildTarget.StandaloneOSX;
            }

            throw new ArgumentException($"Unsupported -serverTarget '{raw}' (expected linux64|host|win64|macos).");
        }

        private static BuildTarget GetCurrentHostStandaloneTarget()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    return BuildTarget.StandaloneWindows64;
                case RuntimePlatform.OSXEditor:
                    return BuildTarget.StandaloneOSX;
                default:
                    return BuildTarget.StandaloneLinux64;
            }
        }

        private static string GetTargetFolderSlug(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows64:
                    return "win-x64";
                case BuildTarget.StandaloneOSX:
                    return "macos";
                default:
                    return "linux-x64";
            }
        }

        private static string GetExecutableFileName(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneWindows64:
                    return BinaryBaseName + ".exe";
                case BuildTarget.StandaloneOSX:
                    return BinaryBaseName;
                default:
                    return BinaryBaseName + ".x86_64";
            }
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

        private static IDisposable CreateUrpGlobalSettingsDowngradeGuard()
        {
            const string globalSettingsPath = "Assets/Settings/UniversalRenderPipelineGlobalSettings.asset";
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(globalSettingsPath);
            if (asset == null)
            {
                return null;
            }

            FieldInfo lastVersionField = asset.GetType().GetField(
                "k_LastVersion",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (lastVersionField == null)
            {
                return null;
            }

            int expectedVersion = (int)lastVersionField.GetValue(null);
            var so = new SerializedObject(asset);
            SerializedProperty versionProp = so.FindProperty("m_AssetVersion");
            if (versionProp == null || versionProp.intValue <= expectedVersion)
            {
                return null;
            }

            string fullDiskPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", globalSettingsPath));
            byte[] originalBytes = File.Exists(fullDiskPath) ? File.ReadAllBytes(fullDiskPath) : null;

            Debug.LogWarning(
                $"{LogPrefix}[WARN] '{globalSettingsPath}' has m_AssetVersion={versionProp.intValue} " +
                $"(from Unity 6.6) while installed URP expects k_LastVersion={expectedVersion}. " +
                "Temporarily aligning version for BuildPlayer and restoring tracked file afterward.");

            versionProp.intValue = expectedVersion;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            return new FileRestoreScope(fullDiskPath, globalSettingsPath, originalBytes);
        }

        private sealed class FileRestoreScope : IDisposable
        {
            private readonly string _fullDiskPath;
            private readonly string _assetPath;
            private readonly byte[] _originalBytes;

            public FileRestoreScope(string fullDiskPath, string assetPath, byte[] originalBytes)
            {
                _fullDiskPath = fullDiskPath;
                _assetPath = assetPath;
                _originalBytes = originalBytes;
            }

            public void Dispose()
            {
                if (_originalBytes == null || string.IsNullOrEmpty(_fullDiskPath))
                {
                    return;
                }

                File.WriteAllBytes(_fullDiskPath, _originalBytes);
                AssetDatabase.ImportAsset(_assetPath, ImportAssetOptions.ForceSynchronousImport);
            }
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
