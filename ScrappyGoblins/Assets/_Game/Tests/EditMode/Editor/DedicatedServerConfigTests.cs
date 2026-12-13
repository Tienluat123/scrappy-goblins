using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Online.MatchServer;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for NET-002 Dedicated Server configuration resolution and validation.
    /// Every call passes explicit args and an isolated environment so results never depend on the host process.
    /// </summary>
    public class DedicatedServerConfigTests
    {
        private static readonly string[] NoArgs = Array.Empty<string>();

        private static Func<string, string> Env(params (string Name, string Value)[] vars)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string name, string value) in vars)
            {
                map[name] = value;
            }

            return name => map.TryGetValue(name, out string value) ? value : null;
        }

        private static DedicatedServerSettings ResolveValid(string[] args, Func<string, string> env)
        {
            bool ok = DedicatedServerConfig.TryResolve(args, env, out DedicatedServerSettings settings, out string reason);
            Assert.IsTrue(ok, $"Expected a valid configuration but got: {reason}");
            Assert.IsEmpty(reason);
            return settings;
        }

        private static string ResolveInvalid(string[] args, Func<string, string> env, out DedicatedServerSettings settings)
        {
            bool ok = DedicatedServerConfig.TryResolve(args, env, out settings, out string reason);
            Assert.IsFalse(ok, "Expected the configuration to be rejected.");
            Assert.IsNotEmpty(reason);
            Assert.AreEqual("invalid-config", settings.ConfigSource);
            return reason;
        }

        [Test]
        public void TryResolve_NoInputs_UsesDefaults()
        {
            DedicatedServerSettings settings = ResolveValid(NoArgs, Env());

            Assert.AreEqual(DedicatedServerConfig.DefaultListenIpv4, settings.ListenAddress);
            Assert.AreEqual(DedicatedServerConfig.DefaultPort, settings.Port);
            Assert.AreEqual(DedicatedServerConfig.DefaultProtocol, settings.ProtocolVersion);
            Assert.AreEqual(DedicatedServerConfig.DefaultTickRate, settings.TickRate);
            Assert.AreEqual(DedicatedServerConfig.DefaultMaxClients, settings.MaxClients);
            Assert.AreEqual(string.Empty, settings.HealthFilePath);
            Assert.AreEqual(0f, settings.AutoShutdownSeconds);
            Assert.AreEqual("Defaults", settings.ConfigSource);
            Assert.AreEqual(DedicatedServerConfig.DefaultMatchId, settings.MatchId);
            Assert.AreEqual(MatchFormat.TwoVsTwo, settings.MatchFormat);
        }

        [Test]
        public void TryResolve_MatchIdentity_CommandLineOverridesEnvironment()
        {
            Func<string, string> env = Env(("SG_SERVER_MATCH_ID", "env-match"), ("SG_SERVER_MATCH_FORMAT", "2v2"));

            DedicatedServerSettings settings = ResolveValid(new[] { "-matchId", "cli:match-7", "-MATCHFORMAT", "1V1" }, env);

            Assert.AreEqual("cli:match-7", settings.MatchId);
            Assert.AreEqual(MatchFormat.OneVsOne, settings.MatchFormat);
            Assert.AreEqual("Environment+CommandLine", settings.ConfigSource);
        }

        [Test]
        public void TryResolve_MatchIdentityFromEnvironment_IsApplied()
        {
            DedicatedServerSettings settings = ResolveValid(NoArgs,
                Env(("SG_SERVER_MATCH_ID", "alloc.42"), ("SG_SERVER_MATCH_FORMAT", "1v1")));

            Assert.AreEqual("alloc.42", settings.MatchId);
            Assert.AreEqual(MatchFormat.OneVsOne, settings.MatchFormat);
        }

        [TestCase("-matchFormat", "3v3", "match format")]
        [TestCase("-matchFormat", "OneVsOne", "match format")]
        [TestCase("-matchId", "has space", "match ID")]
        [TestCase("-matchId", "bad/slash", "match ID")]
        public void TryResolve_InvalidMatchIdentity_IsRejected(string flag, string value, string expected)
        {
            string reason = ResolveInvalid(new[] { flag, value }, Env(), out _);

            StringAssert.Contains(expected, reason);
        }

        [Test]
        public void TryResolve_CommandLineFlags_OverrideDefaults()
        {
            string[] args =
            {
                "-listen", "127.0.0.1", "-port", "7800", "-protocol", "SG-TEST",
                "-maxClients", "8", "-healthFile", "/tmp/health.json", "-autoShutdownSeconds", "5.5"
            };

            DedicatedServerSettings settings = ResolveValid(args, Env());

            Assert.AreEqual("127.0.0.1", settings.ListenAddress);
            Assert.AreEqual(7800, settings.Port);
            Assert.AreEqual("SG-TEST", settings.ProtocolVersion);
            Assert.AreEqual(MatchNetworkConfig.TickRate, settings.TickRate);
            Assert.AreEqual(8, settings.MaxClients);
            Assert.AreEqual("/tmp/health.json", settings.HealthFilePath);
            Assert.AreEqual(5.5f, settings.AutoShutdownSeconds);
            Assert.AreEqual("CommandLine", settings.ConfigSource);
        }

        [Test]
        public void TryResolve_CommandLineFlags_AreCaseInsensitive()
        {
            DedicatedServerSettings settings = ResolveValid(new[] { "-PORT", "7801", "-MAXCLIENTS", "2" }, Env());

            Assert.AreEqual(7801, settings.Port);
            Assert.AreEqual(2, settings.MaxClients);
        }

        [TestCase("-tickRate", "60")]
        [TestCase("-TICKRATE", "30")]
        public void TryResolve_TickRateFlag_IsRejectedBecauseClientsMustMatch(string flag, string value)
        {
            string reason = ResolveInvalid(new[] { flag, value }, Env(), out _);

            StringAssert.Contains("-tickRate is not supported", reason);
            StringAssert.Contains("fixed at 30 Hz", reason);
        }

        [Test]
        public void TryResolve_TickRateVariable_IsRejectedBecauseClientsMustMatch()
        {
            StringAssert.Contains("SG_SERVER_TICK_RATE is not supported", ResolveInvalid(NoArgs, Env(("SG_SERVER_TICK_RATE", "45")), out _));
        }

        [Test]
        public void TryResolve_ServerEnvironmentVariables_OverrideDefaults()
        {
            Func<string, string> env = Env(
                ("SG_SERVER_LISTEN", "127.0.0.1"),
                ("SG_SERVER_PORT", "7802"),
                ("SG_SERVER_PROTOCOL", "SG-ENV"),
                ("SG_SERVER_MAX_CLIENTS", "2"),
                ("SG_SERVER_HEALTH_FILE", " /srv/health.json "),
                ("SG_SERVER_AUTO_SHUTDOWN_SECONDS", "30"));

            DedicatedServerSettings settings = ResolveValid(NoArgs, env);

            Assert.AreEqual("127.0.0.1", settings.ListenAddress);
            Assert.AreEqual(7802, settings.Port);
            Assert.AreEqual("SG-ENV", settings.ProtocolVersion);
            Assert.AreEqual(2, settings.MaxClients);
            Assert.AreEqual("/srv/health.json", settings.HealthFilePath);
            Assert.AreEqual(30f, settings.AutoShutdownSeconds);
            Assert.AreEqual("Environment", settings.ConfigSource);
        }

        [Test]
        public void TryResolve_NetAliases_AreUsedWhenServerVariablesAreMissing()
        {
            Func<string, string> env = Env(
                ("SG_NET_LISTEN", "127.0.0.1"),
                ("SG_NET_PORT", "7803"));

            DedicatedServerSettings settings = ResolveValid(NoArgs, env);

            Assert.AreEqual("127.0.0.1", settings.ListenAddress);
            Assert.AreEqual(7803, settings.Port);
            Assert.AreEqual("Environment", settings.ConfigSource);
        }

        [Test]
        public void TryResolve_NetProtocolVariable_IsNotAnAlias()
        {
            // NET-001 clients never read SG_NET_PROTOCOL, so honoring it server-side would reject every client.
            DedicatedServerSettings settings = ResolveValid(NoArgs, Env(("SG_NET_PROTOCOL", "SG-OTHER")));

            Assert.AreEqual(DedicatedServerConfig.DefaultProtocol, settings.ProtocolVersion);
            Assert.AreEqual("Defaults", settings.ConfigSource);
        }

        [Test]
        public void TryResolve_ServerVariables_TakePrecedenceOverNetAliases()
        {
            Func<string, string> env = Env(
                ("SG_SERVER_LISTEN", "127.0.0.1"),
                ("SG_NET_LISTEN", "0.0.0.0"),
                ("SG_SERVER_PORT", "7804"),
                ("SG_NET_PORT", "7805"));

            DedicatedServerSettings settings = ResolveValid(NoArgs, env);

            Assert.AreEqual("127.0.0.1", settings.ListenAddress);
            Assert.AreEqual(7804, settings.Port);
        }

        [Test]
        public void TryResolve_WhitespaceServerVariable_FallsBackToNetAlias()
        {
            DedicatedServerSettings settings = ResolveValid(NoArgs, Env(("SG_SERVER_PORT", "  "), ("SG_NET_PORT", "7806")));

            Assert.AreEqual(7806, settings.Port);
        }

        [Test]
        public void TryResolve_CommandLine_TakesPrecedenceOverEnvironment()
        {
            Func<string, string> env = Env(("SG_SERVER_PORT", "7807"), ("SG_SERVER_MAX_CLIENTS", "3"));

            DedicatedServerSettings settings = ResolveValid(new[] { "-port", "7808" }, env);

            Assert.AreEqual(7808, settings.Port);
            Assert.AreEqual(3, settings.MaxClients);
            Assert.AreEqual("Environment+CommandLine", settings.ConfigSource);
        }

        [TestCase("99999")]
        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("abc")]
        public void TryResolve_InvalidCommandLinePort_IsRejected(string port)
        {
            string reason = ResolveInvalid(new[] { "-port", port }, Env(), out _);

            StringAssert.Contains("Invalid UDP port", reason);
            StringAssert.Contains("-port", reason);
        }

        [Test]
        public void TryResolve_InvalidAliasPort_ReportsAliasName()
        {
            string reason = ResolveInvalid(NoArgs, Env(("SG_NET_PORT", "70000")), out _);

            StringAssert.Contains("SG_NET_PORT", reason);
        }

        [Test]
        public void TryResolve_InvalidConfig_PreservesCommandLineHealthFile()
        {
            ResolveInvalid(new[] { "-healthFile", "/srv/health.json", "-port", "99999" }, Env(), out DedicatedServerSettings settings);

            Assert.AreEqual("/srv/health.json", settings.HealthFilePath);
        }

        [Test]
        public void TryResolve_InvalidConfig_PreservesEnvironmentHealthFile()
        {
            Func<string, string> env = Env(("SG_SERVER_HEALTH_FILE", "/srv/env-health.json"), ("SG_SERVER_MAX_CLIENTS", "500"));

            ResolveInvalid(NoArgs, env, out DedicatedServerSettings settings);

            Assert.AreEqual("/srv/env-health.json", settings.HealthFilePath);
        }

        [Test]
        public void TryResolve_InvalidConfig_CommandLineHealthFileWinsOverEnvironment()
        {
            ResolveInvalid(
                new[] { "-port", "0", "-healthFile", "/srv/cli-health.json" },
                Env(("SG_SERVER_HEALTH_FILE", "/srv/env-health.json")),
                out DedicatedServerSettings settings);

            Assert.AreEqual("/srv/cli-health.json", settings.HealthFilePath);
        }

        [Test]
        public void TryResolve_InvalidCommandLineHealthFile_KeepsEnvironmentHealthFile()
        {
            ResolveInvalid(
                new[] { "-healthFile", "-port", "7777" },
                Env(("SG_SERVER_HEALTH_FILE", "/srv/env-health.json")),
                out DedicatedServerSettings settings);

            Assert.AreEqual("/srv/env-health.json", settings.HealthFilePath);
        }

        [Test]
        public void TryResolve_InvalidConfig_ReportsEndpointResolvedBeforeTheError()
        {
            ResolveInvalid(new[] { "-listen", "127.0.0.1", "-port", "7900", "-maxClients", "99" }, Env(), out DedicatedServerSettings settings);

            Assert.AreEqual("127.0.0.1", settings.ListenAddress);
            Assert.AreEqual(7900, settings.Port);
        }

        [Test]
        public void TryResolve_InvalidValue_KeepsPreviousValidValueInsteadOfZero()
        {
            ResolveInvalid(new[] { "-port", "99999" }, Env(("SG_SERVER_PORT", "7901")), out DedicatedServerSettings settings);

            Assert.AreEqual(7901, settings.Port);
            Assert.AreEqual(DedicatedServerConfig.DefaultListenIpv4, settings.ListenAddress);
        }

        [Test]
        public void TryResolve_FlagWithoutValue_IsRejected()
        {
            StringAssert.Contains("Missing value", ResolveInvalid(new[] { "-port" }, Env(), out _));
        }

        [Test]
        public void TryResolve_FlagWithBlankValue_IsRejected()
        {
            StringAssert.Contains("Empty value", ResolveInvalid(new[] { "-port", " " }, Env(), out _));
        }

        [Test]
        public void TryResolve_HealthFileFollowedByFlag_IsRejected()
        {
            StringAssert.Contains("-healthFile", ResolveInvalid(new[] { "-healthFile", "-port", "7777" }, Env(), out _));
        }

        [Test]
        public void TryResolve_UnrecognizedFlags_AreIgnored()
        {
            DedicatedServerSettings settings = ResolveValid(new[] { "-batchmode", "-nographics", "-logFile", "-" }, Env());

            Assert.AreEqual("Defaults", settings.ConfigSource);
        }

        [TestCase("0.0.0.0", ExpectedResult = true)]
        [TestCase(" 127.0.0.1 ", ExpectedResult = true)]
        [TestCase("192.168.1.20", ExpectedResult = true)]
        [TestCase("localhost", ExpectedResult = false)]
        [TestCase("::1", ExpectedResult = false)]
        [TestCase("1.2.3", ExpectedResult = false)]
        [TestCase("256.0.0.1", ExpectedResult = false)]
        [TestCase("", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool TryValidateIpv4_AcceptsOnlyDottedIpv4(string raw)
        {
            return DedicatedServerConfig.TryValidateIpv4(raw, "test", out _, out _);
        }

        [TestCase("1", ExpectedResult = true)]
        [TestCase("65535", ExpectedResult = true)]
        [TestCase("0", ExpectedResult = false)]
        [TestCase("65536", ExpectedResult = false)]
        [TestCase(null, ExpectedResult = false)]
        public bool TryValidatePort_EnforcesUdpRange(string raw)
        {
            return DedicatedServerConfig.TryValidatePort(raw, "test", out _, out _);
        }

        [TestCase("0", ExpectedResult = false)]
        [TestCase("1", ExpectedResult = true)]
        [TestCase("16", ExpectedResult = true)]
        [TestCase("17", ExpectedResult = false)]
        public bool TryValidateMaxClients_EnforcesBounds(string raw)
        {
            return DedicatedServerConfig.TryValidateMaxClients(raw, "test", out _, out _);
        }

        [TestCase("0", ExpectedResult = true)]
        [TestCase("5.5", ExpectedResult = true)]
        [TestCase("86400", ExpectedResult = true)]
        [TestCase("86401", ExpectedResult = false)]
        [TestCase("-1", ExpectedResult = false)]
        [TestCase("NaN", ExpectedResult = false)]
        [TestCase("Infinity", ExpectedResult = false)]
        public bool TryValidateAutoShutdown_EnforcesFiniteRange(string raw)
        {
            return DedicatedServerConfig.TryValidateAutoShutdown(raw, "test", out _, out _);
        }

        [Test]
        public void TryValidateProtocol_EnforcesLength()
        {
            Assert.IsTrue(DedicatedServerConfig.TryValidateProtocol(new string('p', 64), "test", out _, out _));
            Assert.IsFalse(DedicatedServerConfig.TryValidateProtocol(new string('p', 65), "test", out _, out _));
            Assert.IsFalse(DedicatedServerConfig.TryValidateProtocol("   ", "test", out _, out _));
        }

        [Test]
        public void ShouldActivateDedicatedServer_DisableFlag_AlwaysWins()
        {
            string[] args = { "-dedicatedServer", "-disableDedicatedServerBootstrap" };

            Assert.IsFalse(DedicatedServerConfig.ShouldActivateDedicatedServer(args, Env(("SG_DEDICATED_SERVER", "1"))));
        }

#if !UNITY_SERVER
        [Test]
        public void ShouldActivateDedicatedServer_NoSignals_StaysInactive()
        {
            Assert.IsFalse(DedicatedServerConfig.ShouldActivateDedicatedServer(NoArgs, Env()));
        }

        [Test]
        public void ShouldActivateDedicatedServer_DedicatedServerFlag_Activates()
        {
            Assert.IsTrue(DedicatedServerConfig.ShouldActivateDedicatedServer(new[] { "-dedicatedServer" }, Env()));
        }

        [TestCase("server")]
        [TestCase("dedicated")]
        [TestCase("client")]
        public void ShouldActivateDedicatedServer_NetModeFlag_IsLeftToSandbox(string mode)
        {
            // NetworkSandboxController owns -netMode; activating here too would start two servers on one NetworkManager.
            Assert.IsFalse(DedicatedServerConfig.ShouldActivateDedicatedServer(new[] { "-netMode", mode }, Env()));
        }

        [TestCase("1", ExpectedResult = true)]
        [TestCase("TRUE", ExpectedResult = true)]
        [TestCase("yes", ExpectedResult = true)]
        [TestCase("0", ExpectedResult = false)]
        [TestCase("no", ExpectedResult = false)]
        public bool ShouldActivateDedicatedServer_DedicatedServerVariable_IsTruthy(string raw)
        {
            return DedicatedServerConfig.ShouldActivateDedicatedServer(NoArgs, Env(("SG_DEDICATED_SERVER", raw)));
        }

        [TestCase("server")]
        [TestCase("Dedicated")]
        [TestCase("host")]
        public void ShouldActivateDedicatedServer_NetModeVariable_IsLeftToSandbox(string raw)
        {
            Assert.IsFalse(DedicatedServerConfig.ShouldActivateDedicatedServer(NoArgs, Env(("SG_NET_MODE", raw))));
        }
#else
        [Test]
        public void ShouldActivateDedicatedServer_ServerBuild_ActivatesWithoutSignals()
        {
            Assert.IsTrue(DedicatedServerConfig.ShouldActivateDedicatedServer(NoArgs, Env()));
        }
#endif
    }
}
