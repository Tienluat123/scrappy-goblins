using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode.UI005
{
    public sealed class ItemsPresenterTests
    {
        private static readonly RecipeDefinition Grenade = RecipeCatalog.Prototype.Single(r => r.RecipeId == "bouncy-grenade");
        private FakeMatch _match;
        private GameplayInputController _input;
        private ItemsPresenter _items;

        [SetUp]
        public void SetUp()
        {
            _match = new FakeMatch();
            _match.Materials[MaterialIds.Rubber] = 2;
            _match.Materials[MaterialIds.Gunpowder] = 1;
            var context = new PresentationContext(_match, _match, _match);
            var identity = new ClientInputIdentity("match", 7, 1);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            _input = new GameplayInputController(context, data, identity, 1);
            _input.SetBlocked(true); // The open window keeps gameplay keys off.
            _items = new ItemsPresenter(context, data, identity, _input);
        }

        [TearDown]
        public void TearDown() { _items.Dispose(); _input.Dispose(); }

        [Test]
        public void CraftingSendsOnlyTheRecipeAndWaitsForTheConfirmedInventory()
        {
            _match.HoldAnswers = true;
            Assert.AreEqual(RecipeStatus.Ready, _items.StatusOf(Grenade));
            _items.Craft(Grenade.RecipeId);
            _items.Craft(Grenade.RecipeId);
            Assert.AreEqual(1, _match.Commands.Count, "A repeated click sends nothing.");
            Assert.AreEqual(Grenade.RecipeId, ((CraftCommand)_match.Commands[0]).RecipeId);
            Assert.AreEqual(RecipeStatus.Waiting, _items.StatusOf(Grenade));
            Assert.AreEqual(2, _items.Quantity(MaterialIds.Rubber), "Nothing is spent before the authority confirms it.");

            _match.Answer(_match.Commands[0]);
            Assert.AreEqual(2, _items.Quantity(MaterialIds.Rubber));
            _match.Materials[MaterialIds.Rubber] = 1;
            _match.Weapons.Add(Grenade.OutputWeaponId);
            _match.Notify();
            Assert.AreEqual(1, _items.Quantity(MaterialIds.Rubber));
            Assert.AreEqual(RecipeStatus.Owned, _items.StatusOf(Grenade));
        }

        [Test]
        public void ACraftedWeaponIsSelectedAtOnce()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var recipe = new RecipeDefinition("test", new[] { new MaterialStack(MaterialIds.Rubber, 1) }, new EnergyAmount(10), FirstPlayableIds.ScrapBomb);
            var withRecipe = new FirstPlayableGameData(data.Match, data.Energy, data.Physics, data.Characters, data.Weapons, data.Projectiles, new[] { recipe });
            _match.Weapons.Remove(FirstPlayableIds.ScrapBomb);
            _match.Notify();
            var context = new PresentationContext(_match, _match, _match);
            using (var items = new ItemsPresenter(context, withRecipe, new ClientInputIdentity("match", 7, 1), _input))
            {
                items.Craft("test");
                Assert.AreEqual(2, _match.Commands.Count);
                Assert.AreEqual(FirstPlayableIds.ScrapBomb, ((SelectWeaponCommand)_match.Commands[1]).WeaponId);
            }
        }

        [Test]
        public void ARejectedCraftExplainsItselfAndCanBeTriedAgain()
        {
            _match.Error = ActionError.InsufficientMaterials;
            _items.Craft(Grenade.RecipeId);
            Assert.IsTrue(_items.IsError);
            StringAssert.Contains("Nothing was spent", _items.Message);
            Assert.AreEqual(RecipeStatus.Ready, _items.StatusOf(Grenade));
        }

        [Test]
        public void ATurnChangeEndsTheWaitWithoutClaimingAResult()
        {
            _match.HoldAnswers = true;
            _items.Craft(Grenade.RecipeId);
            _match.TurnId++;
            _match.Notify();
            Assert.AreEqual(RecipeStatus.Ready, _items.StatusOf(Grenade));
            StringAssert.Contains("turn ended", _items.Message);
            _match.Answer(_match.Commands[0]);
            StringAssert.Contains("turn ended", _items.Message, "A late answer belongs to the old turn.");
        }

        [Test]
        public void MissingMaterialsLowEnergyAndForeignInventoriesCannotCraft()
        {
            _match.Energy = 5; _match.Notify();
            Assert.AreEqual(RecipeStatus.NotEnoughEnergy, _items.StatusOf(Grenade));
            _match.InventoryOwner = 9; _match.Notify();
            Assert.AreEqual(0, _items.Quantity(MaterialIds.Rubber), "Another goblin's items are never shown.");
            Assert.AreEqual(RecipeStatus.MissingMaterials, _items.StatusOf(Grenade));
            _items.Craft(Grenade.RecipeId);
            Assert.IsEmpty(_match.Commands);
        }

        [Test]
        public void EveryMaterialAndWeaponHasANameAndPicture()
        {
            var screen = new SerializedObject(Resources.Load<GameObject>(ItemsScreen.ResourcePath).GetComponent<ItemsScreen>());
            SerializedProperty looks = screen.FindProperty("_looks");
            var pictured = new List<string>();
            for (int i = 0; i < looks.arraySize; i++)
                if (looks.GetArrayElementAtIndex(i).FindPropertyRelative("Picture").objectReferenceValue != null)
                    pictured.Add(looks.GetArrayElementAtIndex(i).FindPropertyRelative("ItemId").stringValue);
            CollectionAssert.IsSubsetOf(MaterialIds.All.Concat(RecipeCatalog.Prototype.Select(r => r.OutputWeaponId))
                .Concat(new[] { FirstPlayableIds.Slingshot, FirstPlayableIds.GrappleHook, FirstPlayableIds.Shovel }), pictured);
        }

        [Test]
        public void TheCraftRequestKeepsItsRecipeOnTheWire()
        {
            byte[] bytes = CommandCodec.EncodeCommand(new CraftCommand("match", 7, 2, 5, "glue-bomb"));
            Assert.IsTrue(CommandCodec.TryDecodeCommand(bytes, out GameplayCommand command, out _, out string error), error);
            Assert.AreEqual("glue-bomb", ((CraftCommand)command).RecipeId);
        }

        private sealed class FakeMatch : IActionRequestSender, IGameStateReader, IGameplayEventSource
        {
            public uint TurnId = 1;
            public ulong Revision = 1;
            public double Energy = 50;
            public ulong InventoryOwner = 7;
            public bool HoldAnswers;
            public ActionError? Error;
            public Dictionary<string, int> Materials = new Dictionary<string, int>();
            public List<string> Weapons = new List<string> { FirstPlayableIds.Slingshot, FirstPlayableIds.ScrapBomb, FirstPlayableIds.Shovel };
            public string Selected = FirstPlayableIds.Slingshot;
            public List<GameplayCommand> Commands = new List<GameplayCommand>();
            public event Action<CommandResult> ResultReceived;
            public event Action StateChanged;
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }

            public void Notify() { Revision++; StateChanged?.Invoke(); }

            public SubmissionReceipt Submit(GameplayCommand command)
            {
                Commands.Add(command);
                if (!HoldAnswers) Answer(command);
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
            }

            public void Answer(GameplayCommand command) => ResultReceived?.Invoke(new CommandResult("match", command.ActorId,
                command.RequestId, Error.HasValue ? ActionStatus.Rejected : ActionStatus.Accepted, Error, Revision));

            public bool TrySubmitMoveInput(MoveInput input) => true;
            public bool TrySubmitChargeAim(ChargeAimInput input) => true;
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Rejected(ActionError.ActionNotAllowed);

            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Success(new MatchReadModel(Revision, 0, true,
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                new TurnState(TurnId, 1, TeamId.TeamA, TurnPhase.ActTogether, 24000, 50000, new[] { new ActorActionState(7, ActorActionStatus.Acting) }),
                new[] { new PlayerState(1, null, TeamId.TeamA, 7), new PlayerState(2, null, TeamId.TeamB, 9) },
                new[] { new CharacterState(7, "sneak", 90, 90, 90, CharacterStatus.Alive) },
                new[] { new EnergyState(7, new EnergyAmount(Energy), new EnergyAmount(100), 1) },
                new InventoryState(InventoryOwner, Revision, Materials.Select(m => new MaterialStack(m.Key, m.Value)), Weapons.Select(w => new WeaponState(w))),
                new WeaponSelectionState(7, Selected, 20), null, new WindState(1, new Vector2Data(0, 0)), null, null));
        }
    }
}
