#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ScrappyGoblins.Online.MatchServer.Editor
{
    /// <summary>REL-002: one non-development build per invocation, using the committed Build Profile.</summary>
    public static class ReleaseBuildRunner
    {
        public static void BuildFromCommandLine()
        {
            try
            {
                Build(Argument("-releaseTarget"), Argument("-releaseOutput"), Argument("-releaseCommit"));
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw;
            }
        }

        public static void Build(string target, string outputDirectory, string sourceCommit)
        {
            if (string.IsNullOrEmpty(sourceCommit) || sourceCommit.Length != 40 || !sourceCommit.All(Uri.IsHexDigit))
                throw new ArgumentException("Pass the full source commit with -releaseCommit.");
            string profileName, executable;
            BuildTarget platform;
            switch (target)
            {
                case "macos": profileName = "Client_macOS"; executable = "Scrappy Goblins.app"; platform = BuildTarget.StandaloneOSX; break;
                case "windows64": profileName = "Client_Windows"; executable = "Scrappy Goblins.exe"; platform = BuildTarget.StandaloneWindows64; break;
                case "linux64": profileName = "Client_Linux"; executable = "scrappy-goblins.x86_64"; platform = BuildTarget.StandaloneLinux64; break;
                case "server-linux64": profileName = "Server_Linux"; executable = DedicatedServerBuildRunner.ExecutableFileName; platform = BuildTarget.StandaloneLinux64; break;
                default: throw new ArgumentException("Unknown release target: " + target);
            }
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("-releaseOutput is required.");
            if (EditorUserBuildSettings.activeBuildTarget != platform)
                throw new BuildFailedException("Start Unity with the matching -activeBuildProfile before invoking this method.");
            string profilePath = "Assets/_Game/Settings/BuildProfiles/" + profileName + ".asset";
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(profilePath);
            if (profile == null) throw new BuildFailedException("Missing profile: " + profilePath);
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, platform))
                throw new BuildFailedException("Install the build module for " + profileName + " in Unity Hub.");
            string[] scenes = profile.GetScenesForBuild().Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0 || scenes.Any(scene => scene.Contains("/Sandbox/")))
                throw new BuildFailedException("A release profile needs production scenes and must exclude Sandbox scenes.");
            string output = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(output);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
            {
                buildProfile = profile,
                locationPathName = Path.Combine(output, executable),
                options = BuildOptions.CompressWithLz4 | BuildOptions.DetailedBuildReport
            });
            var info = new ReleaseInfo
            {
                commit = sourceCommit, target = target, profile = profilePath, editor = Application.unityVersion,
                builtAtUtc = DateTime.UtcNow.ToString("O"), result = report.summary.result.ToString(), scenes = scenes,
                development = (report.summary.options & BuildOptions.Development) != 0,
                sizeBytes = report.summary.totalSize, errors = report.summary.totalErrors, warnings = report.summary.totalWarnings
            };
            File.WriteAllText(Path.Combine(output, "BUILD_INFO.json"), JsonUtility.ToJson(info, true));
            if (report.summary.result != BuildResult.Succeeded || info.development)
                throw new BuildFailedException("Release build failed or unexpectedly enabled Development Build: " + info.result);
            Debug.Log("[REL-002] " + target + " succeeded: " + sourceCommit + " -> " + output);
        }

        private static string Argument(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        [Serializable]
        private sealed class ReleaseInfo
        {
            public string commit, target, profile, editor, builtAtUtc, result;
            public string[] scenes;
            public bool development;
            public ulong sizeBytes;
            public int errors, warnings;
        }
    }
}
#endif
