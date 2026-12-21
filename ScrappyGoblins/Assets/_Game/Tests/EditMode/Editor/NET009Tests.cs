using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>EditMode coverage for NET-009 (#160): authoritative equipped cosmetics synced once in the state baseline.</summary>
    public sealed class NET009Tests
    {
        private const string MatchId = "net009-match";
        private const string GoblinPrefabPath = "Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab";
        private readonly List<GameObject> _objects = new List<GameObject>();
        private SimulationMode2D _previousMode;

        [SetUp]
        public void SetUp()
        {
            _previousMode = Physics2D.simulationMode;
            Physics2D.simulationMode = SimulationMode2D.Script;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null) Object.DestroyImmediate(go);
            }
            _objects.Clear();
            Physics2D.simulationMode = _previousMode;
        }

        [Test]
        public void AdmissionTicketCodec_SignAndVerify_RoundTripsEquippedCosmetics()
        {
            var cosmetics = new EquippedCosmetics("skin-gold", "hat-crown", "grave-stone");
            var ticket = new AdmissionTicketPayload(MatchId, "alice", FirstPlayableIds.Bruiser, TeamId.TeamA,
                MatchFormat.OneVsOne, 2000000000, "nonce-1", "arena-desert", cosmetics);
            string signed = AdmissionTicketCodec.SignTicket(ticket, "secret-key");

            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(signed, "secret-key", 1000, MatchId,
                new HashSet<string>(), out AdmissionTicketPayload verified, out string error), error);
            Assert.AreEqual("skin-gold", verified.Cosmetics.SkinId);
            Assert.AreEqual("hat-crown", verified.Cosmetics.HatId);
            Assert.AreEqual("grave-stone", verified.Cosmetics.GravestoneId);

            // Empty cosmetics default cleanly without error.
            var plain = new AdmissionTicketPayload(MatchId, "bob", FirstPlayableIds.Tinkerer, TeamId.TeamB,
                MatchFormat.OneVsOne, 2000000000, "nonce-2", "arena-desert");
            string signedPlain = AdmissionTicketCodec.SignTicket(plain, "secret-key");
            Assert.IsTrue(AdmissionTicketCodec.TryVerifyTicket(signedPlain, "secret-key", 1000, MatchId,
                new HashSet<string>(), out AdmissionTicketPayload verifiedPlain, out error), error);
            Assert.IsTrue(verifiedPlain.Cosmetics.IsEmpty);
        }

        [Test]
        public void StateSyncCodec_BaselineRoundTripsActorCosmetics()
        {
            var match = new MatchState(MatchId, GameMode.Online, MatchFormat.OneVsOne, "arena-desert", MatchStatus.Running);
            var list = new[]
            {
                new ActorCosmeticsState(1, new EquippedCosmetics("skin-gold", "hat-crown", "grave-stone")),
                new ActorCosmeticsState(2, new EquippedCosmetics("skin-moss", "hat-goggles", "grave-cross"))
            };
            var baseline = new StateBaselineMessage(MatchId, 1, 1, true, match, null, null, null, null, null,
                null, null, null, null, null, default, null, null, actorCosmetics: list);

            byte[] encoded = StateSyncCodec.EncodeStateBaseline(baseline);
            Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(encoded, out StateBaselineMessage decoded, out string error), error);
            Assert.AreEqual(2, decoded.ActorCosmetics.Count);
            Assert.AreEqual(1UL, decoded.ActorCosmetics[0].ActorId);
            Assert.AreEqual("skin-gold", decoded.ActorCosmetics[0].Cosmetics.SkinId);
            Assert.AreEqual("hat-crown", decoded.ActorCosmetics[0].Cosmetics.HatId);
            Assert.AreEqual("grave-stone", decoded.ActorCosmetics[0].Cosmetics.GravestoneId);
            Assert.AreEqual(2UL, decoded.ActorCosmetics[1].ActorId);
            Assert.AreEqual("skin-moss", decoded.ActorCosmetics[1].Cosmetics.SkinId);
            Assert.AreEqual("hat-goggles", decoded.ActorCosmetics[1].Cosmetics.HatId);
            Assert.AreEqual("grave-cross", decoded.ActorCosmetics[1].Cosmetics.GravestoneId);
        }

        [Test]
        public void TwoOnlineClients_SeeEachOthersSkinHat_AndGravestoneAfterElimination()
        {
            var clock = new FixedClock(1000);
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            var roster = new MatchRoster(MatchId, MatchFormat.OneVsOne);
            var aliceWorn = new EquippedCosmetics("skin-gold", "hat-crown", "grave-stone");
            var bobWorn = new EquippedCosmetics("skin-moss", "hat-goggles", "grave-gold");
            Assert.IsTrue(roster.TryAdmit(101, out SessionAssignment aliceSeat, out _, "alice", TeamId.TeamA,
                FirstPlayableIds.Bruiser, cosmetics: aliceWorn));
            Assert.IsTrue(roster.TryAdmit(102, out SessionAssignment bobSeat, out _, "bob", TeamId.TeamB,
                FirstPlayableIds.Tinkerer, cosmetics: bobWorn));

            var setup = roster.CreateSetup(data.Match, "arena-desert",
                new[] { new Vector2Data(-4, 1), new Vector2Data(4, 1) });
            using DedicatedServerMatchAuthority authority = CreateAuthority(setup, data, clock,
                roster.GetCharacterAssignments(), roster.GetCosmeticAssignments());
            Assert.IsTrue(authority.Start().IsSuccess);

            using var replicaA = new ClientStateReplica(MatchId, aliceSeat.ActorId);
            using var replicaB = new ClientStateReplica(MatchId, bobSeat.ActorId);

            using var sync = new ServerStateSync(authority.SyncSource, (clientId, msgName, payload, _) =>
            {
                ClientStateReplica target = clientId == 101 ? replicaA : replicaB;
                if (msgName == StateSyncCodec.StateBaselineMessageName)
                {
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateBaseline(payload, out StateBaselineMessage b, out string err), err);
                    target.ApplyBaseline(b);
                }
                else if (msgName == StateSyncCodec.StateDeltaMessageName)
                {
                    Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(payload, out StateDeltaMessage d, out string err), err);
                    target.ApplyDelta(d);
                }
            }, () => 1.0);

            sync.AddRecipient(101, aliceSeat.ActorId);
            sync.AddRecipient(102, bobSeat.ActorId);
            sync.Tick(2.0);

            Assert.IsTrue(replicaA.HasBaseline);
            Assert.IsTrue(replicaB.HasBaseline);

            var looks = Resources.Load<CharacterLookLibrary>(CharacterLookLibrary.ResourcePath);
            Assert.IsNotNull(looks);

            GoblinView aViewForA = SpawnGoblinView(aliceSeat.ActorId);
            GoblinView bViewForA = SpawnGoblinView(bobSeat.ActorId);
            GoblinView aViewForB = SpawnGoblinView(aliceSeat.ActorId);
            GoblinView bViewForB = SpawnGoblinView(bobSeat.ActorId);

            using var presenterA = new GoblinViewPresenter(new[] { aViewForA, bViewForA }, looks, null, MatchId, 2,
                ToCosmeticMap(replicaA.ActorCosmetics));
            using var presenterB = new GoblinViewPresenter(new[] { aViewForB, bViewForB }, looks, null, MatchId, 2,
                ToCosmeticMap(replicaB.ActorCosmetics));

            presenterA.Refresh(replicaA.Read().Value, aliceSeat.ActorId, null);
            presenterB.Refresh(replicaB.Read().Value, bobSeat.ActorId, null);

            // Client A sees Bob's Moss skin and Goggles hat.
            Assert.AreEqual("Hat_Goggles", bViewForA.Look.Hat.sprite.name);
            Assert.AreSame(SkinArt.Load(FirstPlayableIds.Tinkerer, "skin-moss").Body,
                bViewForA.Look.Layer(HeroLookView.BodyPath).sprite.texture);

            // Client B sees Alice's Gold skin and Crown hat.
            Assert.AreEqual("Hat_Crown", aViewForB.Look.Hat.sprite.name);
            Assert.AreSame(SkinArt.Load(FirstPlayableIds.Bruiser, "skin-gold").Body,
                aViewForB.Look.Layer(HeroLookView.BodyPath).sprite.texture);

            // Eliminate Bob via a StateDeltaMessage and confirm Client A sees Bob's gravestone.
            GameStateSnapshot snap = authority.SyncSource.ReadSnapshot().Value;
            var chars = new List<CharacterState>(snap.Characters);
            for (int i = 0; i < chars.Count; i++)
            {
                if (chars[i].ActorId == bobSeat.ActorId)
                {
                    CharacterState c = chars[i];
                    chars[i] = new CharacterState(c.ActorId, c.CharacterId, 0, c.MaxHealth, c.InitialMaxHealth, CharacterStatus.Eliminated);
                }
            }
            var elimDelta = new StateDeltaMessage(MatchId, snap.Match.MatchId == MatchId ? replicaA.MatchRevision + 1 : 2,
                replicaA.LastServerTick + 1, true, snap.Match, snap.Turn, snap.Players, chars, snap.Movement,
                Array.Empty<EnergyState>(), null, null, null, snap.Projectiles, snap.Terrain, snap.Wind,
                snap.Resolution, snap.Result, Array.Empty<ConfirmedGameplayEvent>(), snap.Loot, snap.Effects);
            byte[] encodedDelta = StateSyncCodec.EncodeStateDelta(elimDelta);
            Assert.IsTrue(StateSyncCodec.TryDecodeStateDelta(encodedDelta, out StateDeltaMessage decodedDelta, out string dErr), dErr);
            replicaA.ApplyDelta(decodedDelta);

            presenterA.Refresh(replicaA.Read().Value, aliceSeat.ActorId, null);
            Assert.IsFalse(bViewForA.Look.Hero.gameObject.activeSelf);
            Assert.IsTrue(bViewForA.Look.Gravestone.gameObject.activeSelf);
            Assert.AreEqual("Grave_Gold", bViewForA.Look.Gravestone.sprite.name);

            // Unknown cosmetic IDs draw as nothing without throwing.
            GoblinView unknownView = SpawnGoblinView(99);
            Assert.DoesNotThrow(() => unknownView.SetLook(FirstPlayableIds.Bruiser,
                new GoblinCosmetics("skin-unknown", "hat-unknown", "grave-unknown")));
            Assert.IsNull(unknownView.Look.Hat);
            Assert.IsNull(unknownView.Look.Gravestone);
        }

        private static Dictionary<ulong, GoblinCosmetics> ToCosmeticMap(IReadOnlyDictionary<ulong, EquippedCosmetics> source)
        {
            var map = new Dictionary<ulong, GoblinCosmetics>(source.Count);
            foreach (KeyValuePair<ulong, EquippedCosmetics> pair in source)
            {
                EquippedCosmetics c = pair.Value;
                map[pair.Key] = c.IsEmpty ? GoblinCosmetics.None : new GoblinCosmetics(c.SkinId, c.HatId, c.GravestoneId);
            }
            return map;
        }

        private GoblinView SpawnGoblinView(ulong actorId)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GoblinPrefabPath);
            GameObject go = Object.Instantiate(prefab);
            _objects.Add(go);
            var view = go.GetComponent<GoblinView>();
            view.Bind(actorId);
            return view;
        }

        private DedicatedServerMatchAuthority CreateAuthority(
            MatchSetup setup,
            FirstPlayableGameData data,
            ISimulationClock clock,
            IReadOnlyDictionary<ulong, string> actorCharacterIds,
            IReadOnlyDictionary<ulong, EquippedCosmetics> actorCosmetics)
        {
            var cells = new TerrainCell[64 * 8];
            for (int x = 0; x < 64; x++) cells[x] = TerrainCell.Destructible;
            var mask = new TerrainMask(64, 8, 0.5f, new Vector2Data(-16, -2), cells);

            var projGo = new GameObject("NET009_Projectile") { layer = LayerMask.NameToLayer("Projectile") };
            _objects.Add(projGo);
            projGo.AddComponent<Rigidbody2D>();
            var proj = projGo.AddComponent<ProjectileBody>();

            return new DedicatedServerMatchAuthority(
                setup,
                data,
                mask,
                "terrain",
                (player, pos) =>
                {
                    var go = new GameObject($"Goblin_{player.ActorId}") { layer = LayerMask.NameToLayer("Player") };
                    _objects.Add(go);
                    go.transform.position = new Vector3(pos.X, pos.Y, 0);
                    var rb = go.AddComponent<Rigidbody2D>();
                    rb.freezeRotation = true;
                    go.AddComponent<CapsuleCollider2D>().size = new Vector2(0.8f, 1.2f);
                    return go.AddComponent<GoblinMotor>();
                },
                proj,
                new Rect(-16, -4, 32, 16),
                clock,
                actorCharacterIds: actorCharacterIds,
                actorCosmetics: actorCosmetics);
        }

        private sealed class FixedClock : ISimulationClock
        {
            public long NowMs { get; }
            public FixedClock(long nowMs) { NowMs = nowMs; }
        }
    }
}
