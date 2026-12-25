using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Audio;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode.AUD001
{
    public sealed class MatchAudioPresenterTests
    {
        private Match _match;
        private Recorder _out;
        private AudioLibrary _library;
        private MatchAudioPresenter _audio;

        [SetUp]
        public void SetUp()
        {
            _match = new Match();
            _out = new Recorder();
            _library = Resources.Load<AudioLibrary>(AudioLibrary.ResourcePath);
            _audio = new MatchAudioPresenter(new PresentationContext(_match, _match, _match), "match", 7, _library, _out);
        }

        [TearDown]
        public void TearDown() => _audio.Dispose();

        [Test]
        public void CraftSoundWaitsForAcceptanceAndIgnoresRejectionsAndDuplicateReplies()
        {
            var sender = new CraftSender();
            using var input = CraftInput(sender);
            _audio.BindInput(input);
            Assert.IsTrue(input.CraftFromUi("bouncy-grenade"));
            Assert.IsEmpty(_out.Sounds);
            sender.Answer(ActionError.InsufficientMaterials);
            Assert.IsEmpty(_out.Sounds);
            Assert.IsTrue(input.CraftFromUi("bouncy-grenade"));
            sender.Answer();
            sender.Answer();
            CollectionAssert.AreEqual(new[] { SoundId.Crafting }, _out.Sounds);
        }

        [Test]
        public void CraftSoundFollowsTheNewHotseatInputAndUnsubscribesWhenDisposed()
        {
            var first = new CraftSender();
            var second = new CraftSender();
            using var oldInput = CraftInput(first);
            using var nextInput = CraftInput(second);
            _audio.BindInput(oldInput);
            Assert.IsTrue(oldInput.CraftFromUi("bouncy-grenade"));
            _audio.BindInput(nextInput);
            first.Answer();
            Assert.IsEmpty(_out.Sounds);
            Assert.IsTrue(nextInput.CraftFromUi("bouncy-grenade"));
            second.Answer();
            CollectionAssert.AreEqual(new[] { SoundId.Crafting }, _out.Sounds);
            Assert.IsTrue(nextInput.CraftFromUi("bouncy-grenade"));
            _audio.Dispose();
            second.Answer();
            Assert.AreEqual(1, _out.Sounds.Count);
        }

        [Test]
        public void LateCraftAnswerAfterMatchEndDoesNotPlay()
        {
            var sender = new CraftSender();
            using var input = CraftInput(sender);
            _audio.BindInput(input);
            Assert.IsTrue(input.CraftFromUi("bouncy-grenade"));
            _match.Raise(new MatchEndedEvent("match", 1, 1, UI003.Ports.Winner(TeamId.TeamA)));
            _out.Sounds.Clear();
            sender.Answer();
            Assert.IsEmpty(_out.Sounds);
        }

        private GameplayInputController CraftInput(CraftSender sender) => new GameplayInputController(
            new PresentationContext(sender, new UI003.Ports(), _match),
            FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne),
            new ClientInputIdentity("match", 7, 1), 1);

        private sealed class CraftSender : IActionRequestSender
        {
            private GameplayCommand _last;
            public event Action<CommandResult> ResultReceived;
            public SubmissionReceipt Submit(GameplayCommand command)
            {
                _last = command;
                return new SubmissionReceipt(command.RequestId, SubmissionStatus.Queued);
            }
            public void Answer(ActionError? error = null) => ResultReceived?.Invoke(new CommandResult(
                _last.MatchId, _last.ActorId, _last.RequestId,
                error.HasValue ? ActionStatus.Rejected : ActionStatus.Accepted, error, 1));
            public bool TrySubmitMoveInput(MoveInput input) => false;
            public bool TrySubmitChargeAim(ChargeAimInput input) => false;
        }

        [Test]
        public void OneEventIsHeardOnceAndOtherMatchesAreIgnored()
        {
            var hit = new HealthChangedEvent("match", 5, 1, 7, 100, 90);
            _match.Raise(hit);
            _match.Raise(hit);
            _match.Raise(new HealthChangedEvent("other", 6, 1, 7, 100, 90));
            CollectionAssert.AreEqual(new[] { SoundId.CharacterHit, SoundId.VoiceHurt }, _out.Sounds);
            Assert.AreEqual(_library.VoicePitch("sneak"), _out.LastPitch, "The hurt goblin speaks in its own voice.");
        }

        [Test]
        public void AShotIsHeardAsOneHitAndHealingIsSilent()
        {
            _match.Raise(new HealthChangedEvent("match", 1, 1, 7, 100, 90));
            _match.Raise(new DamageAppliedEvent("match", 2, 1, 7, 10, At(0, 0), 9));
            _match.Raise(new HealthChangedEvent("match", 3, 1, 7, 90, 100));
            CollectionAssert.AreEqual(new[] { SoundId.CharacterHit, SoundId.VoiceHurt }, _out.Sounds);
        }

        [Test]
        public void TheCarveOfAnExplosionIsNotHeardAsDigging()
        {
            _match.Raise(new ProjectileExplodedEvent("match", 1, 1, 3, 7, At(4, 2)));
            _match.Raise(Carve(2, 4, 2));
            CollectionAssert.AreEqual(new[] { SoundId.ExplosionSmall }, _out.Sounds);
            _match.Raise(Carve(3, 4, 2));
            Assert.AreEqual(SoundId.Digging, _out.Sounds.Last());
        }

        [Test]
        public void AWalkingBombSoundsLikeAScrapBombAndItsCarveIsNotHeardAsDigging()
        {
            _match.Raise(new EnvironmentStrikeEvent("match", 1, 1, EnvironmentStrikeKind.BossSelfDestruct, At(4, 2)));
            _match.Raise(Carve(2, 4, 2));
            CollectionAssert.AreEqual(new[] { SoundId.ExplosionSmall }, _out.Sounds);
        }

        [Test]
        public void EveryoneHearsACrateOpenButOnlyTheirOwnPickups()
        {
            var none = Array.Empty<MaterialStack>();
            _match.Loot = new[]
            {
                new LootState(1, LootKind.SupplyCrate, At(0, 0), none),
                new LootState(2, LootKind.GoldChest, At(3, 0), none),
                new LootState(3, LootKind.MaterialPack, At(6, 0), new[] { new MaterialStack(MaterialIds.MetalScrap, 1) }),
                new LootState(4, LootKind.MaterialPack, At(8, 0), new[] { new MaterialStack(MaterialIds.MetalScrap, 1) })
            };
            Frame();
            _match.Raise(new LootCollectedEvent("match", 1, 1, 9, 1));
            _match.Raise(new LootCollectedEvent("match", 2, 2, 7, 2));
            _match.Raise(new LootCollectedEvent("match", 3, 3, 9, 3));
            _match.Raise(new LootCollectedEvent("match", 4, 4, 7, 4));
            CollectionAssert.AreEqual(new[] { SoundId.ChestOpening, SoundId.ChestOpening, SoundId.ItemPickup }, _out.Sounds,
                "an opponent's crate is heard, their scrap is not");
        }

        [Test]
        public void AWeaponChoosesItsFireSound()
        {
            _match.Projectiles = new[] { Shot(1, "slingshot"), Shot(2, "scrap-bomb") };
            _match.Raise(new ProjectileSpawnedEvent("match", 1, 1, 1, 7, At(0, 0)));
            _match.Raise(new ProjectileSpawnedEvent("match", 2, 1, 2, 7, At(0, 0)));
            CollectionAssert.AreEqual(new[] { SoundId.WeaponFireSmall, SoundId.VoiceAttack, SoundId.WeaponFireHeavy, SoundId.VoiceAttack },
                _out.Sounds);
        }

        [Test]
        public void OnlyAProjectileWithoutExplosionMakesAnImpactSound()
        {
            _match.Projectiles = new[] { Shot(1, "slingshot"), Shot(2, "scrap-bomb") };
            Frame();
            _match.Raise(new ProjectileExplodedEvent("match", 1, 1, 2, 7, At(0, 0)));
            _match.Projectiles = Array.Empty<ProjectileState>();
            Frame();
            Frame();
            CollectionAssert.AreEqual(new[] { SoundId.ExplosionSmall, SoundId.ImpactSolid }, _out.Sounds);
        }

        [Test]
        public void JumpStepsAndLandingFollowTheDrawnMovement()
        {
            Walk(0, 0, true); Walk(0.5f, 0, true);
            Assert.IsEmpty(_out.Sounds);
            Walk(1, 0, true);
            Walk(1, 6, false); Walk(1, -6, false); Walk(1, 0, true);
            CollectionAssert.AreEqual(new[] { SoundId.Footstep, SoundId.Jump, SoundId.Landing }, _out.Sounds);
        }

        [Test]
        public void KnockbackIsNotHeardAsAJump()
        {
            Walk(0, 0, true);
            _match.Raise(new DamageAppliedEvent("match", 1, 1, 7, 10, At(0, 0), 9));
            Walk(0, 6, false);
            CollectionAssert.DoesNotContain(_out.Sounds, SoundId.Jump);
        }

        [Test]
        public void MusicStartsOnceAndIntensifiesInTheLateRounds()
        {
            Frame(); Frame();
            CollectionAssert.AreEqual(new[] { "arena" }, _out.Arenas);
            Assert.IsFalse(_out.Intense);
            _match.Raise(new TurnStartedEvent("match", 1, 1, 14, TeamId.TeamB, 7));
            Assert.IsFalse(_out.Intense);
            _match.Raise(new TurnStartedEvent("match", 2, 1, 15, TeamId.TeamA, 8));
            Assert.IsTrue(_out.Intense);
        }

        [Test]
        public void JoiningLateStartsWithTheIntenseLayer()
        {
            _match.Round = 9;
            Frame();
            Assert.IsTrue(_out.Intense);
        }

        [TestCase(TeamId.TeamA, true)]
        [TestCase(TeamId.TeamB, false)]
        public void TheResultPlaysTheViewersJingleAndEndsMatchSounds(TeamId winner, bool won)
        {
            _match.Raise(new MatchEndedEvent("match", 1, 1, UI003.Ports.Winner(winner)));
            _match.Raise(new HealthChangedEvent("match", 2, 1, 7, 100, 90));
            CollectionAssert.AreEqual(new[] { won ? _library.Victory : _library.Defeat }, _out.Jingles);
            CollectionAssert.AreEqual(won ? new[] { SoundId.VoiceCheer } : Array.Empty<SoundId>(), _out.Sounds);
        }

        [Test]
        public void ADisposedPresenterIsSilent()
        {
            _audio.Dispose();
            _match.Raise(new TurnStartedEvent("match", 1, 1, 1, TeamId.TeamA, 1));
            Frame();
            Assert.IsEmpty(_out.Sounds); Assert.IsEmpty(_out.Arenas);
        }

        private void Frame() => _audio.Refresh(_match.Read().Value);
        private void Walk(float x, float speedY, bool grounded)
        {
            _match.Movement = new MovementState(7, At(x, 0), At(0, speedY), grounded, Facing.Right);
            Frame();
        }
        private static Vector2Data At(float x, float y) => new Vector2Data(x, y);
        private static TerrainChangedEvent Carve(ulong id, float x, float y)
            => new TerrainChangedEvent("match", id, 1, "terrain", id, new TerrainCarve(At(x, y), 1));
        private static ProjectileState Shot(ulong id, string weapon)
            => new ProjectileState(id, 7, weapon, weapon, At(0, 0), At(1, 0), null);

        private sealed class Recorder : IAudioOutput
        {
            public readonly List<SoundId> Sounds = new List<SoundId>();
            public readonly List<string> Arenas = new List<string>();
            public readonly List<AudioClip> Jingles = new List<AudioClip>();
            public float LastPitch;
            public bool Intense;
            public void Play(SoundId id, float pitch = 1) { Sounds.Add(id); LastPitch = pitch; }
            public void PlayArenaMusic(string arenaId) => Arenas.Add(arenaId);
            public void SetIntense(bool intense) => Intense = intense;
            public void PlayJingle(AudioClip clip) => Jingles.Add(clip);
        }

        private sealed class Match : IActionRequestSender, IGameStateReader, IGameplayEventSource
        {
            public MovementState Movement = new MovementState(7, new Vector2Data(0, 0), new Vector2Data(0, 0), true, Facing.Right);
            public ProjectileState[] Projectiles = Array.Empty<ProjectileState>();
            public LootState[] Loot = Array.Empty<LootState>();
            public int Round = 1;
            public event Action StateChanged { add { } remove { } }
            public event Action<CommandResult> ResultReceived { add { } remove { } }
            public event Action<ConfirmedGameplayEvent> EventReceived;
            public void Raise(ConfirmedGameplayEvent value) => EventReceived?.Invoke(value);
            public SubmissionReceipt Submit(GameplayCommand command) => throw new AssertionException("Audio never sends commands.");
            public bool TrySubmitMoveInput(MoveInput input) => false;
            public bool TrySubmitChargeAim(ChargeAimInput input) => false;
            public OperationResult<MatchReadModel> ReadHud() => throw new NotSupportedException();
            public OperationResult<GameStateSnapshot> Read() => OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                new TurnState(1, Round, TeamId.TeamA, TurnPhase.ActTogether, 24000, null,
                    new[] { new ActorActionState(7, ActorActionStatus.Acting) }),
                new[] { new PlayerState(1, null, TeamId.TeamA, 7), new PlayerState(2, null, TeamId.TeamB, 9) },
                new[] { new CharacterState(7, "sneak", 90, 90, 90, CharacterStatus.Alive) }, new[] { Movement },
                Array.Empty<EnergyState>(), Array.Empty<InventoryState>(), Projectiles, Array.Empty<TerrainState>(),
                default, null, null, Loot));
        }
    }

    public sealed class AudioLibraryTests
    {
        [Test]
        public void EverySoundHasOneClipAndMusicLayersHaveTheSameLength()
        {
            var library = Resources.Load<AudioLibrary>(AudioLibrary.ResourcePath);
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
                if (id != SoundId.None)
                    Assert.AreEqual(1, library.Sounds.Count(sound => sound.Id == id && sound.Clip != null && sound.Volume > 0), id.ToString());
            Assert.IsNotNull(library.MenuMusic); Assert.IsNotNull(library.Victory); Assert.IsNotNull(library.Defeat);
            Assert.AreEqual("Arena_Prototype", library.Arenas[0].ArenaId);
            foreach (AudioLibrary.ArenaMusic arena in library.Arenas)
                Assert.AreEqual(arena.Base.samples, arena.Intense.samples, arena.ArenaId);
            foreach (string scene in MenuSessionController.ArenaScenes)
                Assert.AreEqual(1, library.Arenas.Count(arena => arena.ArenaId == scene), scene);
            Assert.AreEqual(MenuSessionController.ArenaScenes.Length, MenuSessionController.ArenaScenes.Select(scene => library.Arena(scene).Base).Distinct().Count(), "Every level has its own music.");
        }
    }

    public sealed class AudioVolumesTests
    {
        private readonly float[] _before = new float[4];
        [SetUp] public void Keep() { for (int i = 0; i < 4; i++) _before[i] = AudioVolumes.Get((VolumeKind)i); }
        [TearDown] public void Restore() { for (int i = 0; i < 4; i++) AudioVolumes.Set((VolumeKind)i, _before[i]); }

        [Test]
        public void MasterScalesEveryChannelAndValuesStayInRange()
        {
            AudioVolumes.Set(VolumeKind.Master, 0.5f);
            AudioVolumes.Set(VolumeKind.Music, 3f);
            AudioVolumes.Set(VolumeKind.Sfx, -1f);
            Assert.AreEqual(1f, AudioVolumes.Get(VolumeKind.Music));
            Assert.AreEqual(0.25f, AudioVolumes.Gain(VolumeKind.Music), 1e-4f);
            Assert.AreEqual(0f, AudioVolumes.Gain(VolumeKind.Sfx));
        }
    }
}
