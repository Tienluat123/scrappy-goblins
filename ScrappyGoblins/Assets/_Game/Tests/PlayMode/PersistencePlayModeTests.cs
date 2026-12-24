#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Online.Persistence;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Camera;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.BE004
{
    public sealed class PersistencePlayModeTests
    {
        private string _tempDir;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sg-be004-play-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            PersistentDataHost.SetForTests(new PersistentDataService(_tempDir));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var root in Object.FindObjectsByType<ClientPresentationRoot>(FindObjectsSortMode.None))
            {
                root.Release();
                Object.Destroy(root.gameObject);
            }
            foreach (var installer in Object.FindObjectsByType<OfflineArenaInstaller>(FindObjectsSortMode.None))
                installer.Release();
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None))
                Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None))
                Object.Destroy(session.gameObject);
            PlayModePersistenceFixture.ResetToFreshTempDir();
            yield return null;

            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator OfflinePractice_SaveCheckpointAndResume_RestoresTerrainHealthPositionsRoundAndWind()
        {
            MatchSessionManager session = MatchSessionManager.EnsureInstance();
            string[] heroes = { FirstPlayableIds.Bruiser, FirstPlayableIds.Sneak };
            Assert.IsTrue(session.StartOfflinePractice(MatchFormat.OneVsOne, heroes));

            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Game/Scenes/Arenas/Arena_Prototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match);
            Assert.IsTrue(PersistentDataHost.Current.HasOfflineCheckpoint(), "Round 1 turn 1 must auto-save a checkpoint.");
            LocalHotseatMatch match = installer.Match;
            for (int i = 0; i < heroes.Length; i++)
                Assert.AreEqual(heroes[i], match.Characters.Read(match.Seats[i].Player.ActorId).CharacterId, $"Seat {i + 1} plays its own hero.");
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();

            LocalSeat activeSeat = installer.Client.Controlled;
            LocalSeat enemySeat = match.Seats.First(s => s != activeSeat);
            ulong activeActor = activeSeat.Player.ActorId;
            ulong enemyActor = enemySeat.Player.ActorId;

            // Carve terrain, damage enemy, select the hook, and record state.
            match.Gameplay.Events.BeginOperation();
            Vector3 activePos = activeSeat.Goblin.transform.position;
            Assert.IsTrue(match.Terrain.Destroy(
                new AuthorityContext(match.MatchId, "test-carve"),
                new TerrainCarve(new Vector2Data(activePos.x, activePos.y - 0.5f), 0.75f)).IsSuccess);
            Assert.IsTrue(match.Characters.ApplyDamage(
                new AuthorityContext(match.MatchId, "test-dmg"),
                new DamageRequest(enemyActor, 25, activeActor)).IsSuccess);
            match.Gameplay.Events.Commit();

            var caller = new CommandContext(match.MatchId, activeSeat.Player.PlayerId, activeActor, activeSeat.Identity.ControlRevision);
            Assert.IsTrue(match.Weapons.Select(
                new AuthorityContext(match.MatchId, "test-sel", caller),
                new SelectWeaponCommand(match.MatchId, activeActor, match.Turn.TurnId, 1, FirstPlayableIds.GrappleHook)).IsSuccess);

            Assert.IsTrue(installer.SaveCheckpointNow());

            ulong expectedTerrainRev = match.Terrain.Revision;
            int expectedEnemyHealth = match.Characters.Read(enemyActor).CurrentHealth;
            Vector2Data expectedActivePos = match.Movement.Read(activeActor).Position;
            uint expectedTurnId = match.Turn.TurnId;
            int expectedRound = match.Turn.RoundNumber;
            TeamId expectedTeam = match.Turn.ActiveTeam;
            float expectedWindX = match.Match.Wind.Acceleration.X;
            string expectedMatchId = match.MatchId;

            // Simulate full game restart: stop session, unload arena, create fresh PersistentDataService.
            session.StopSession("simulate restart");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var restartedService = new PersistentDataService(_tempDir);
            PersistentDataHost.SetForTests(restartedService);
            PersistenceLoadResult<MatchCheckpointData> loaded = restartedService.LoadOfflineCheckpoint();
            Assert.AreEqual(SaveLoadStatus.Loaded, loaded.Status);
            Assert.IsNotNull(loaded.Value);

            Assert.IsTrue(session.StartOfflinePracticeFromCheckpoint(loaded.Value));
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Game/Scenes/Arenas/Arena_Prototype.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var resumedInstaller = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(resumedInstaller?.Match);
            LocalHotseatMatch resumed = resumedInstaller.Match;

            Assert.AreEqual(expectedMatchId, resumed.MatchId);
            Assert.AreEqual(expectedTerrainRev, resumed.Terrain.Revision);
            Assert.AreEqual(expectedEnemyHealth, resumed.Characters.Read(enemyActor).CurrentHealth);
            Assert.AreEqual(expectedActivePos.X, resumed.Movement.Read(activeActor).Position.X, 0.01f);
            Assert.AreEqual(expectedActivePos.Y, resumed.Movement.Read(activeActor).Position.Y, 0.01f);
            Assert.AreEqual(expectedTurnId, resumed.Turn.TurnId);
            Assert.AreEqual(expectedRound, resumed.Turn.RoundNumber);
            Assert.AreEqual(expectedTeam, resumed.Turn.ActiveTeam);
            Assert.AreEqual(expectedWindX, resumed.Match.Wind.Acceleration.X, 0.0001f);
            Assert.AreEqual(FirstPlayableIds.GrappleHook, resumed.Weapons.ReadSelection(activeActor).SelectedWeaponId);
            for (int i = 0; i < heroes.Length; i++)
                Assert.AreEqual(heroes[i], resumed.Characters.Read(resumed.Seats[i].Player.ActorId).CharacterId, $"Seat {i + 1} keeps its hero after a restart.");
        }

        [UnityTest]
        public IEnumerator KeyBindingOverrides_PersistAcrossRestartAndApplyToInputDriver()
        {
            var prefab = Resources.Load<GameObject>(ClientPresentationRoot.ResourcePath);
            Assert.IsNotNull(prefab, "Missing UI_InputCameraClient prefab.");

            var go1 = Object.Instantiate(prefab);
            var driver1 = go1.GetComponent<GameplayInputDriver>();
            var cameraRig1 = go1.GetComponent<GameplayCameraRig>();
            var camGo = new GameObject("TestCam");
            var cam = camGo.AddComponent<Camera>();
            cameraRig1.Bind(cam, new Rect(-16, -9, 32, 18));

            var data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var identity = new ClientInputIdentity("m-bind", 1, 1);
            var dummyContext = CreateDummyPresentationContext("m-bind");

            driver1.Bind(dummyContext, data, identity, 1, cameraRig1);
            var actionsField = typeof(GameplayInputDriver).GetField("_actions",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var actions1 = (InputActionAsset)actionsField.GetValue(driver1);
            InputAction jump1 = actions1.FindAction("Gameplay/Jump", true);
            jump1.ApplyBindingOverride(0, "<Keyboard>/j");

            string overridesJson = driver1.ExportBindingOverridesJson();
            Assert.IsFalse(string.IsNullOrEmpty(overridesJson));
            PersistentDataHost.Current.SaveInputBindingOverrides(overridesJson);

            driver1.Unbind();
            Object.Destroy(go1);
            yield return null;

            // Simulate restart with fresh PersistentDataService.
            var restarted = new PersistentDataService(_tempDir);
            string loadedOverrides = restarted.LoadSettings().Value.InputBindingOverridesJson;
            Assert.AreEqual(overridesJson, loadedOverrides);

            var go2 = Object.Instantiate(prefab);
            var driver2 = go2.GetComponent<GameplayInputDriver>();
            var cameraRig2 = go2.GetComponent<GameplayCameraRig>();
            cameraRig2.Bind(cam, new Rect(-16, -9, 32, 18));
            driver2.Bind(dummyContext, data, identity, 1, cameraRig2, loadedOverrides);

            var actions2 = (InputActionAsset)actionsField.GetValue(driver2);
            InputAction jump2 = actions2.FindAction("Gameplay/Jump", true);
            Assert.AreEqual("<Keyboard>/j", jump2.bindings[0].effectivePath);

            driver2.Unbind();
            Object.Destroy(go2);
            Object.Destroy(camGo);
            yield return null;
        }

        private static PresentationContext CreateDummyPresentationContext(string matchId)
        {
            return new PresentationContext(
                new DummySender(),
                new DummyStateReader(matchId),
                new DummyEventSource());
        }

        private sealed class DummySender : IActionRequestSender
        {
            public event Action<CommandResult> ResultReceived { add { } remove { } }
            public SubmissionReceipt Submit(GameplayCommand command) => default;
            public bool TrySubmitMoveInput(MoveInput input) => false;
            public bool TrySubmitChargeAim(ChargeAimInput input) => false;
        }

        private sealed class DummyStateReader : IGameStateReader
        {
            private readonly string _matchId;
            public DummyStateReader(string matchId) { _matchId = matchId; }
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Rejected(ActionError.ActionNotAllowed);
        }

        private sealed class DummyEventSource : IGameplayEventSource
        {
            public event Action StateChanged { add { } remove { } }
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }
        }
    }
}
#endif
