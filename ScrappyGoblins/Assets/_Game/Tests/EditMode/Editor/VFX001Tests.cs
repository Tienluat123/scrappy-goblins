using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.VFX;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace ScrappyGoblins.Tests.EditMode.UI003
{
    public sealed class VFX001Tests
    {
        private static VfxLibrary Library() => Resources.Load<VfxLibrary>(VfxLibrary.ResourcePath);

        [Test]
        public void EveryEffectHasFramesAndEveryWeaponUsesExistingEffects()
        {
            VfxLibrary library = Library();
            foreach (VfxId id in Enum.GetValues(typeof(VfxId)))
            {
                if (id == VfxId.None) continue;
                VfxLibrary.Effect effect = library.Find(id);
                Assert.IsNotNull(effect, id.ToString());
                Assert.IsNotEmpty(effect.Frames, id.ToString());
                CollectionAssert.AllItemsAreNotNull(effect.Frames, id.ToString());
            }
            var listed = new HashSet<string>();
            foreach (VfxLibrary.WeaponEffects weapon in library.Weapons) listed.Add(weapon.WeaponId);
            foreach (RecipeDefinition recipe in RecipeCatalog.Prototype)
                Assert.IsTrue(listed.Contains(recipe.OutputWeaponId), recipe.OutputWeaponId);
        }

        [Test]
        public void DiggingShowsDebrisButTheCarveOfAnExplosionDoesNot()
        {
            var ports = new Ports();
            var cues = new List<FeedbackCue>();
            using (var feedback = new GameplayFeedbackPresenter(MatchResultTests.Context(ports), "match", 7))
            {
                feedback.CueRaised += cues.Add;
                var at = new Vector2Data(3, 1);
                ports.Raise(new ProjectileExplodedEvent("match", 1, 1, 1, 7, at));
                ports.Raise(new TerrainChangedEvent("match", 2, 1, "terrain", 2, new TerrainCarve(at, 0.8f)));
                ports.Raise(new TerrainChangedEvent("match", 3, 2, "terrain", 3, new TerrainCarve(new Vector2Data(9, 1), 0.5f)));
                Assert.AreEqual(2, cues.Count);
                Assert.AreEqual(FeedbackKind.Explosion, cues[0].Kind);
                Assert.AreEqual(FeedbackKind.Digging, cues[1].Kind);
                Assert.AreEqual(9, cues[1].Position.X);
            }
        }

        [Test]
        public void AnOpenedCrateBurstsForEveryoneAndOnlyItsTakerReadsWhatItGave()
        {
            var crate = new LootState(5, LootKind.SupplyCrate, new Vector2Data(3, 0), Array.Empty<MaterialStack>(), tilt: 10);
            var ports = new LootPorts(new[] { new MovementState(7, new Vector2Data(2, 1), default, true, Facing.Right),
                new MovementState(9, new Vector2Data(-2, 1), default, true, Facing.Left) }, new[] { crate });
            string Title(string id) => id == MaterialIds.MetalScrap ? "METAL SCRAP" : null;
            var cues = new List<FeedbackCue>();
            using (var feedback = new GameplayFeedbackPresenter(new PresentationContext(ports, ports, ports), "match", 7, Title))
            {
                feedback.CueRaised += cues.Add;
                feedback.Refresh(ports.Read().Value);
                ports.Raise(new LootCollectedEvent("match", 1, 1, 7, 5, "glue-bomb",
                    new[] { new MaterialStack(MaterialIds.MetalScrap, 2) }));
                Assert.AreEqual(2, cues.Count);
                Assert.AreEqual(FeedbackKind.Opened, cues[0].Kind);
                Assert.AreEqual(3, cues[0].Position.X);
                Assert.AreEqual(10, cues[0].Degrees);
                Assert.AreEqual(FeedbackKind.Reward, cues[1].Kind);
                Assert.AreEqual(2, cues[1].Position.X, "over the taker");
                Assert.AreEqual("+GLUE BOMB\n+2 METAL SCRAP", cues[1].Text, "a name without a title is tidied");

                cues.Clear();
                ports.Raise(new LootCollectedEvent("match", 2, 2, 9, 6, null, new[] { new MaterialStack(MaterialIds.MetalScrap, 1) }));
                Assert.IsEmpty(cues, "another player's pack shows nothing over their head");
            }

            using (var shared = new GameplayFeedbackPresenter(new PresentationContext(ports, ports, ports), "match", 0, Title))
            {
                cues.Clear();
                shared.CueRaised += cues.Add;
                ports.Raise(new LootCollectedEvent("match", 3, 3, 9, 6, null, new[] { new MaterialStack(MaterialIds.MetalScrap, 1) }));
                Assert.AreEqual("+1 METAL SCRAP", cues.Single().Text, "a shared screen shows everyone's");
            }
        }

        [Test]
        public void AnOpeningIsAOneShotParticleBurstFromAPool()
        {
            ParticleSystem prefab = Library().ChestOpening;
            Assert.IsNotNull(prefab, "the library names the opening burst");
            foreach (ParticleSystem system in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                Assert.IsFalse(system.main.loop, $"{system.name} ends by itself");
                Assert.IsFalse(system.main.playOnAwake, $"{system.name} waits for an opening");
                Assert.IsTrue(system.main.useUnscaledTime, $"{system.name} plays on during a pause, like the other feedback");
                Assert.AreEqual(GameplayFeedbackView.SortingLayer, system.GetComponent<ParticleSystemRenderer>().sortingLayerName);
            }

            var go = new GameObject("BurstTest");
            try
            {
                var view = go.AddComponent<GameplayFeedbackView>();
                view.Bind(Library());
                int created = go.transform.childCount;
                for (int i = 0; i < 10; i++)
                    view.Play(new FeedbackCue(FeedbackKind.Opened, (ulong)i, new Vector2Data(i, 2), 0, "", degrees: 15));
                Assert.AreEqual(created, go.transform.childCount, "bursts are reused, never created per opening");
                Assert.IsTrue(go.GetComponentsInChildren<ParticleSystem>().Any(p => p.isPlaying
                    && Vector3.Distance(p.transform.position, new Vector3(9, 2, 0)) < 0.5f), "the latest opening plays where it happened");
                view.Clear();
                Assert.AreEqual(0, view.BurstCount);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void PlayingEffectsReusesObjectsAndAllocatesNothing()
        {
            var go = new GameObject("EffectsTest");
            try
            {
                var view = go.AddComponent<GameplayFeedbackView>();
                view.Bind(Library());
                int created = go.transform.childCount;
                var boom = new FeedbackCue(FeedbackKind.Explosion, 1, new Vector2Data(0, 0), 0, "", "scrap-bomb");
                view.Play(boom); // Builds the lookup tables once.
                view.Advance(0.1f);
                Assert.That(() =>
                {
                    for (int i = 0; i < 100; i++)
                    {
                        view.Play(boom);
                        view.Advance(0.01f);
                    }
                }, Is.Not.AllocatingGCMemory());
                Assert.AreEqual(created, go.transform.childCount);
                view.Advance(10);
                Assert.AreEqual(0, view.ActiveCount, "Every effect ends by itself.");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void AnExplosionEventAllocatesNothingFromItsArrivalToItsEffect()
        {
            var ports = new LootPorts(Array.Empty<MovementState>(), Array.Empty<LootState>());
            var go = new GameObject("EffectsTest");
            try
            {
                var view = go.AddComponent<GameplayFeedbackView>();
                view.Bind(Library());
                using (var feedback = new GameplayFeedbackPresenter(new PresentationContext(ports, ports, ports), "match", 7))
                {
                    feedback.CueRaised += view.Play;
                    // A whole match's explosions, each its own event, made before the measure as gameplay makes them.
                    var booms = new ProjectileExplodedEvent[600];
                    for (int i = 0; i < booms.Length; i++)
                        booms[i] = new ProjectileExplodedEvent("match", (ulong)i + 1, (ulong)i + 1, (ulong)i + 1, 7, new Vector2Data(i % 20, 1));
                    ports.Raise(booms[0]); // Builds the lookup tables once.
                    view.Advance(0.1f);
                    Assert.That(() =>
                    {
                        for (int i = 1; i < booms.Length; i++)
                        {
                            ports.Raise(booms[i]);
                            view.Advance(0.01f);
                        }
                    }, Is.Not.AllocatingGCMemory());
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        private sealed class LootPorts : IActionRequestSender, IGameStateReader, IGameplayEventSource
        {
            private readonly MovementState[] _movement;
            private readonly LootState[] _loot;
            public LootPorts(MovementState[] movement, LootState[] loot) { _movement = movement; _loot = loot; }
            public event Action StateChanged { add { } remove { } }
            public event Action<CommandResult> ResultReceived { add { } remove { } }
            public event Action<ConfirmedGameplayEvent> EventReceived;
            public void Raise(ConfirmedGameplayEvent value) => EventReceived?.Invoke(value);
            public SubmissionReceipt Submit(GameplayCommand command) => throw new AssertionException("Feedback never sends commands.");
            public bool TrySubmitMoveInput(MoveInput input) => false;
            public bool TrySubmitChargeAim(ChargeAimInput input) => false;
            public OperationResult<MatchReadModel> ReadHud() => OperationResult<MatchReadModel>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                null, Array.Empty<PlayerState>(), Array.Empty<CharacterState>(), _movement, Array.Empty<EnergyState>(),
                Array.Empty<InventoryState>(), Array.Empty<ProjectileState>(), Array.Empty<TerrainState>(), default, null, null, _loot));
        }
    }
}
