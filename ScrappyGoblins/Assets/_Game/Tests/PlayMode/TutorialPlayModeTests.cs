#if UNITY_EDITOR && !UNITY_SERVER
using System;
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.Tutorial;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.UI006
{
    /// <summary>UI-006: a new player finishes the tutorial, and leaving half-way continues at the last checkpoint.</summary>
    public sealed class TutorialPlayModeTests
    {
        private LocalHotseatMatch _match;
        private LocalSeat _player;
        private TutorialDirector _director;
        private ClientPresentationRoot _root;

        [SetUp]
        public void FreshSave() => PlayModePersistenceFixture.ResetToFreshTempDir();

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            yield return null;
            PlayModePersistenceFixture.ResetToFreshTempDir();
        }

        [UnityTest]
        public IEnumerator ANewPlayerLearnsLeavesContinuesAndWins()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return StartFromMenu("TUTORIAL");
            Assert.AreEqual(0, _director.Lesson.Stage);
            StringAssert.Contains(">W<", _director.View.Instruction, "The card names the key that jumps now.");
            RebindJump("<Keyboard>/k");
            yield return null;
            yield return null;
            StringAssert.Contains(">K<", _director.View.Instruction, "The card follows a changed key.");
            yield return TakeTurn();
            yield return ClimbTheSteps();
            Assert.AreEqual(1, _director.Lesson.Stage, "Reaching the arrow ends the first lesson.");
            Assert.AreEqual(1, Saved().CurrentStage);

            _root.Hud.TogglePause();
            yield return null;
            yield return BackToMenu();
            yield return StartFromMenu("CONTINUE TUTORIAL");
            Assert.AreEqual(1, _director.Lesson.Stage, "The tutorial continues at the checkpoint.");
            yield return TakeTurn();
            Assert.AreEqual(-6, X(_player), 1f, "The player starts where that lesson takes place.");
            yield return ShootUntil(() => _director.Lesson.Stage == 2);
            Assert.AreEqual(2, Saved().CurrentStage);

            yield return DigThrough();
            Assert.AreEqual(3, _director.Lesson.Stage, $"Digging through leads to the pick-up lesson (x {X(_player)}, "
                + $"Energy {_match.Energy.Read(_player.Player.ActorId).CurrentEnergy.Value}, turn {_match.ReadTurn().TurnId}).");
            Assert.AreEqual(3, Saved().CurrentStage);
            StringAssert.Contains(">E<", _director.View.Instruction, "The card names the key that opens crates.");
            yield return OpenTheCrate();
            Assert.AreEqual(4, _director.Lesson.Stage, "Opening the crate ends the pick-up lesson.");
            Assert.AreEqual(4, Saved().CurrentStage);
            InventoryState pack = _match.Inventory.Read(_player.Player.ActorId);
            Assert.AreEqual(1, Count(pack, MaterialIds.Wood), "The crate held the Wood for the recipe.");
            Assert.AreEqual(1, Count(pack, MaterialIds.Rubber), "The crate held the Rubber for the recipe.");

            yield return Craft("glue-bomb");
            Assert.AreEqual(5, _director.Lesson.Stage, "Crafting the Glue Bomb ends the crafting lesson.");
            Assert.AreEqual(5, Saved().CurrentStage);
            Assert.IsFalse(Saved().Completed);

            yield return ShootUntil(() => _match.Status == MatchStatus.Finished);
            yield return null;
            Assert.AreEqual("VICTORY", _root.Hud.ShownResult.Title);
            Assert.IsFalse(_director.View.IsShown, "The result screen replaces the card.");
            Assert.IsTrue(Saved().Completed);
            yield return BackToMenu();
            Assert.AreEqual("TUTORIAL", TutorialButton().GetComponentInChildren<Text>().text, "A finished tutorial starts over.");
        }

        [UnityTest]
        public IEnumerator ContinuingAtTheCraftingLessonHandsOverItsMaterials()
        {
            PersistentDataHost.Current.SaveTutorialProgress(new TutorialProgressData { CurrentStage = 4 });
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return StartFromMenu("CONTINUE TUTORIAL");
            Assert.AreEqual(4, _director.Lesson.Stage);
            yield return TakeTurn();
            yield return Craft("glue-bomb");
            Assert.AreEqual(5, _director.Lesson.Stage, "The materials are there even without the crate of the lesson before.");
        }

        [UnityTest]
        public IEnumerator LosingKeepsTheCheckpointAndDoesNotComplete()
        {
            PersistentDataHost.Current.SaveTutorialProgress(new TutorialProgressData { CurrentStage = 2 });
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return StartFromMenu("CONTINUE TUTORIAL");
            yield return TakeTurn();
            _match.Characters.Restore(_player.Player.ActorId, 0, CharacterStatus.Eliminated);
            for (int i = 0; i < 600 && _match.Status != MatchStatus.Finished; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(MatchStatus.Finished, _match.Status);
            Assert.IsFalse(Saved().Completed, "Only a win completes the tutorial.");
            Assert.AreEqual(2, Saved().CurrentStage);
        }

        private static void RebindJump(string path)
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/_Game/Settings/Input/GameInputActions.inputactions");
            using var keys = new KeyBindings(actions, null);
            foreach (KeyBindings.Row row in keys.Rows)
                if (row.Label == "JUMP") Assert.IsNull(keys.Assign(row, path));
            string json = keys.Export();
            GameSettings.Change(settings => settings.InputBindingOverridesJson = json);
        }

        private IEnumerator StartFromMenu(string label)
        {
            Button button = TutorialButton();
            Assert.AreEqual(label, button.GetComponentInChildren<Text>().text);
            button.onClick.Invoke();
            yield return MenuSteps.WaitForScene("Arena_Tutorial");
            yield return null;
            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match, "TUTORIAL must build the local match.");
            _match = installer.Match;
            _player = installer.Client.Controlled;
            _root = installer.Client.Root;
            _director = installer.GetComponent<TutorialDirector>();
            Assert.AreEqual(1, _player.Player.PlayerId);
        }

        private IEnumerator BackToMenu()
        {
            foreach (Button button in _root.Hud.GetComponentsInChildren<Button>(true))
                if (button.name == "ReturnToMenuButton") { button.onClick.Invoke(); break; }
            yield return MenuSteps.WaitForScene("MainMenu");
            yield return null;
            Assert.AreEqual("MainMenu", SceneManager.GetActiveScene().name);
        }

        /// <summary>Waits until the player may act; the training goblin gives its own turns back.</summary>
        private IEnumerator TakeTurn()
        {
            for (int i = 0; i < 600 && !CanAct(); i++) yield return new WaitForFixedUpdate();
            Assert.IsTrue(CanAct(), "The player's turn comes back without anybody playing the other side.");
        }

        private bool CanAct()
        {
            TurnState turn = _match.ReadTurn();
            return turn != null && turn.ActiveTeam == _player.Player.TeamId && turn.Phase == TurnPhase.ActTogether;
        }

        private IEnumerator ClimbTheSteps()
        {
            float nextJump = 0;
            for (int i = 0; i < 900 && _director.Lesson.Stage == 0; i++)
            {
                Walk(1);
                if (X(_player) > -20.5f && Time.time > nextJump && _match.Movement.Read(_player.Player.ActorId).IsGrounded)
                {
                    nextJump = Time.time + 0.4f;
                    Submit(id => new JumpCommand(_match.MatchId, _player.Player.ActorId, _match.ReadTurn().TurnId, id));
                }
                yield return new WaitForFixedUpdate();
            }
            Walk(0);
        }

        private IEnumerator ShootUntil(Func<bool> done)
        {
            for (int shot = 0; shot < 40 && !done(); shot++)
            {
                yield return RestWhenTired(15);
                uint turn = _match.ReadTurn().TurnId;
                string charge = $"shot-{turn}-{shot}";
                ulong actor = _player.Player.ActorId;
                int held = 15 + 6 * (shot % 14); // The match takes the power from how long the shot was held.
                Submit(id => new SelectWeaponCommand(_match.MatchId, actor, turn, id, FirstPlayableIds.Slingshot));
                Submit(id => new StartChargeCommand(_match.MatchId, actor, turn, id, charge, FirstPlayableIds.Slingshot, 25, Facing.Right));
                for (int i = 0; i < held; i++) yield return new WaitForFixedUpdate();
                Submit(id => new FireCommand(_match.MatchId, actor, turn, id, charge, FirstPlayableIds.Slingshot, 25, Facing.Right, 1));
                for (int i = 0; i < 100 && !done(); i++) yield return new WaitForFixedUpdate();
            }
            Assert.IsTrue(done(), "Shooting at the training goblin ends the lesson.");
        }

        private IEnumerator DigThrough()
        {
            // A level swing reaches past the earth right at the feet and head, which can then wedge the goblin in its
            // own tunnel; like a player, aim down and up as well to clear it.
            float[] aims = { 0, -25, 25 };
            for (int swing = 0; swing < 40 && _director.Lesson.Stage == 2; swing++)
            {
                yield return RestWhenTired(10);
                ulong actor = _player.Player.ActorId;
                uint turn = _match.ReadTurn().TurnId;
                string hold = $"dig-{turn}-{swing}";
                float aim = aims[swing % aims.Length];
                Submit(id => new SelectWeaponCommand(_match.MatchId, actor, turn, id, FirstPlayableIds.Shovel));
                Submit(id => new StartChargeCommand(_match.MatchId, actor, turn, id, hold, FirstPlayableIds.Shovel, aim, Facing.Right));
                for (int i = 0; i < 50 && _director.Lesson.Stage == 2; i++)
                {
                    Walk(1);
                    yield return new WaitForFixedUpdate();
                }
                Submit(id => new CancelChargeCommand(_match.MatchId, actor, turn, id, hold));
            }
            Walk(0);
        }

        /// <summary>Walks right to the crate and presses E until it opens; the crate settled on the ground first.</summary>
        private IEnumerator OpenTheCrate()
        {
            LootState crate = null;
            foreach (LootState piece in _match.Loot.Read())
                if (piece.Kind == LootKind.SupplyCrate) crate = piece;
            Assert.IsNotNull(crate, "The pick-up lesson places a crate.");
            Assert.Less(crate.Position.Y, 0.4f, "The crate rests on the ground, not where it was placed in the air.");
            yield return TakeTurn();
            for (int i = 0; i < 600 && _director.Lesson.Stage == 3; i++)
            {
                Walk(X(_player) < crate.Position.X - 0.6f ? 1 : 0);
                if (i % 10 == 0 && CanAct())
                    Submit(id => new InteractCommand(_match.MatchId, _player.Player.ActorId, _match.ReadTurn().TurnId, id));
                yield return new WaitForFixedUpdate();
            }
            Walk(0);
        }

        private IEnumerator Craft(string recipe)
        {
            yield return RestWhenTired(10);
            Submit(id => new CraftCommand(_match.MatchId, _player.Player.ActorId, _match.ReadTurn().TurnId, id, recipe));
            for (int i = 0; i < 30 && _director.Lesson.Stage == 4; i++) yield return new WaitForFixedUpdate();
        }

        private static int Count(InventoryState pack, string materialId)
        {
            foreach (MaterialStack stack in pack.Materials)
                if (stack.MaterialId == materialId) return stack.Quantity;
            return 0;
        }

        private IEnumerator RestWhenTired(double cost)
        {
            if (CanAct() && _match.Energy.Read(_player.Player.ActorId).CurrentEnergy.Value < cost)
            {
                uint turn = _match.ReadTurn().TurnId;
                Submit(id => new EndTurnCommand(_match.MatchId, _player.Player.ActorId, turn, id));
            }
            yield return TakeTurn();
        }

        private void Walk(float axis)
        {
            if (CanAct())
                _player.Composition.Presentation.Actions.TrySubmitMoveInput(new MoveInput(_match.MatchId, _player.Player.ActorId,
                    _match.ReadTurn().TurnId, _player.Identity.NextInputSequence(), axis, Facing.Right));
        }

        private void Submit(Func<uint, GameplayCommand> command)
            => _player.Composition.Presentation.Actions.Submit(command(_player.Identity.NextRequestId()));

        private float X(LocalSeat seat) => _match.Movement.Read(seat.Player.ActorId).Position.X;
        private static TutorialProgressData Saved() => PersistentDataHost.Current.LoadTutorialProgress().Value;

        private static Button TutorialButton()
        {
            foreach (Button button in Object.FindFirstObjectByType<MainMenuView>().GetComponentsInChildren<Button>(true))
                if (button.name == "TutorialButton") return button;
            throw new AssertionException("The menu has no tutorial button.");
        }
    }
}
#endif
