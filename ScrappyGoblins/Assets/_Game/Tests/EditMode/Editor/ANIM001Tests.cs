using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>ANIM-001: hero rigs replace the placeholder, and clips follow the state every client receives.</summary>
    public sealed class ANIM001Tests
    {
        private const string PrefabPath = "Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab";
        private readonly List<GameObject> _objects = new List<GameObject>();
        private CharacterLookLibrary _looks;

        [SetUp]
        public void SetUp()
        {
            _looks = Resources.Load<CharacterLookLibrary>(CharacterLookLibrary.ResourcePath);
            Assert.IsNotNull(_looks, CharacterLookLibrary.ResourcePath);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
        }

        [Test]
        public void EveryHeroHasARigWithEveryClipAndEveryItemAPictureInTheHand()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo);
            foreach (CharacterGameData hero in data.Characters)
            {
                GoblinRig rig = _looks.RigOf(hero.Definition.CharacterId);
                Assert.IsNotNull(rig, hero.Definition.CharacterId);
                var controller = (AnimatorController)rig.GetComponent<Animator>().runtimeAnimatorController;
                var states = controller.layers[0].stateMachine.states.Select(s => s.state.name).ToList();
                foreach (GoblinClip clip in Enum.GetValues(typeof(GoblinClip)))
                    CollectionAssert.Contains(states, clip.ToString(), $"{hero.Definition.CharacterId} {clip}");
                Assert.AreEqual(Vector3.one, rig.transform.localScale, "the art is drawn at scale 1");
                Assert.IsNotNull(rig.WeaponGrip, "items go under WeaponGrip");
            }
            foreach (WeaponDefinition weapon in data.Weapons)
                Assert.IsNotNull(_looks.PictureOf(weapon.WeaponId), weapon.WeaponId);
            Assert.AreEqual(GoblinClip.Dig, _looks.UseOf(FirstPlayableIds.Shovel));
            Assert.AreEqual(GoblinClip.Throw, _looks.UseOf(FirstPlayableIds.ScrapBomb));
            Assert.AreEqual(GoblinClip.Fire, _looks.UseOf(FirstPlayableIds.Slingshot));
        }

        [Test]
        public void EachHerosColliderReachesTheTopOfItsHeadWithTheFeetKept()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo);
            foreach (CharacterGameData hero in data.Characters)
            {
                string name = char.ToUpperInvariant(hero.Definition.CharacterId[0]) + hero.Definition.CharacterId.Substring(1);
                float top = 0;
                foreach (string clip in new[] { "Idle", "Walk", "Aim" })
                {
                    var anim = AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/_Game/Content/Characters/{name}/{name}_{clip}.anim");
                    AnimationCurve y = AnimationUtility.GetEditorCurve(anim,
                        EditorCurveBinding.FloatCurve("HatAnchor", typeof(Transform), "m_LocalPosition.y"));
                    foreach (Keyframe key in y.keys) top = Mathf.Max(top, key.value);
                }
                Assert.GreaterOrEqual(hero.Movement.ColliderSize.Y, top - 0.01f, $"{name}'s head is inside its collider");
            }

            GameObject goblin = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _objects.Add(goblin);
            var capsule = goblin.GetComponent<CapsuleCollider2D>();
            float feet = capsule.offset.y - capsule.size.y / 2;
            goblin.GetComponent<ScrappyGoblins.Gameplay.Movement.GoblinMotor>().FitCollider(new Vector2(0.8f, 1.44f));
            Assert.AreEqual(1.44f, capsule.size.y, 1e-5f);
            Assert.AreEqual(feet, capsule.offset.y - capsule.size.y / 2, 1e-5f, "the feet stay where they were");
        }

        [TestCase(true, null, true, 0f, 0f, false, GoblinClip.Death)]
        [TestCase(false, true, true, 0f, 0f, false, GoblinClip.Victory)]
        [TestCase(false, false, true, 0f, 0f, false, GoblinClip.Defeat)]
        [TestCase(false, null, false, 0f, 3f, false, GoblinClip.Jump)]
        [TestCase(false, null, false, 0f, -3f, false, GoblinClip.Fall)]
        [TestCase(false, null, false, 1f, 0.1f, false, GoblinClip.Walk)]
        [TestCase(false, null, false, 20f, 0f, false, GoblinClip.Jump)]
        [TestCase(false, null, true, -1f, 0f, true, GoblinClip.Walk)]
        [TestCase(false, null, true, 0f, 0f, true, GoblinClip.Aim)]
        [TestCase(false, null, true, 0f, 0f, false, GoblinClip.Idle)]
        public void BaseClipFollowsStatusResultAndMovement(bool eliminated, bool? won, bool grounded, float vx, float vy,
            bool aiming, GoblinClip expected)
        {
            Assert.AreEqual(expected, GoblinViewPresenter.BaseClip(eliminated, won, grounded, new Vector2Data(vx, vy), aiming));
        }

        [Test]
        public void TheHeroRigAnimatesShotsHitsAbilitiesAndOnlyTheControlledGoblinHoldsItsItem()
        {
            GoblinView a = Spawn(1), b = Spawn(2);
            using var presenter = new GoblinViewPresenter(new[] { a, b }, _looks, null, "match", 2);

            presenter.Refresh(Snapshot(100, Facing.Right, CharacterStatus.Alive), 1, 30, FirstPlayableIds.Slingshot);
            Assert.IsNotNull(a.Rig, "the hero's rig replaces the placeholder");
            Assert.IsFalse(a.transform.Find("Visual").gameObject.activeSelf);
            Assert.IsFalse(a.transform.Find("AimPivot").gameObject.activeSelf);
            Assert.AreEqual(-0.6f, a.Rig.transform.localPosition.y, 1e-4f, "the rig stands at the collider's feet");
            Assert.AreEqual(GoblinClip.Aim, a.Rig.Current, "the controlled goblin aims");
            Assert.AreEqual(GoblinClip.Idle, b.Rig.Current);
            Assert.IsTrue(a.Rig.Item.gameObject.activeSelf);
            Assert.AreEqual(_looks.PictureOf(FirstPlayableIds.Slingshot), a.Rig.Item.sprite);
            Assert.AreEqual(30, a.Rig.WeaponGrip.localEulerAngles.z, 0.01f, "the hand points the item along the aim");
            Assert.AreEqual(0, a.Rig.Item.transform.localEulerAngles.z, 0.01f, "the item stays in the hand");
            Transform arm = a.Rig.transform.Find("FrontArm");
            Assert.AreEqual(30, arm.localEulerAngles.z, 0.01f, "the arm turns with the hand");
            Vector3 shoulder = new Vector3(-0.321f, 0.733f, 0); // Bruiser's
            Assert.Less((arm.localPosition + arm.localRotation * shoulder - shoulder).magnitude, 1e-4f, "about the shoulder");
            Assert.IsTrue(b.Rig.Item == null || !b.Rig.Item.gameObject.activeSelf, "another goblin's item is private");

            presenter.Refresh(Snapshot(80, Facing.Left, CharacterStatus.Alive), 1, 150, FirstPlayableIds.Slingshot);
            Assert.AreEqual(GoblinClip.Hit, b.Rig.Current, "lost Health plays Hit");
            Assert.IsTrue(FlashesRed(b), "lost Health flashes the whole goblin red");
            Assert.IsFalse(FlashesRed(a), "only the goblin that was hurt flashes");
            Assert.Less(b.Rig.transform.localScale.x, 0, "a goblin facing left is mirrored");
            Assert.AreEqual(30, a.Rig.WeaponGrip.localEulerAngles.z, 0.01f, "a left aim is taken in the mirrored rig");

            presenter.Refresh(Snapshot(80, Facing.Left, CharacterStatus.Alive,
                projectiles: new[] { new ProjectileState(7, 2, FirstPlayableIds.ScrapBomb, "scrap-bomb", new Vector2Data(3.3f, 0.2f), default, null) },
                effects: new[] { new EffectState(9, EffectKind.Wall, AbilityIds.ShieldWall, 1, new Vector2Data(0.8f, 0), true, 5, 45) }),
                1, 150, FirstPlayableIds.Slingshot);
            Assert.AreEqual(GoblinClip.Throw, b.Rig.Current, "a bomb leaving its owner's hand plays Throw");
            Assert.AreEqual(GoblinClip.Ability, a.Rig.Current, "a wall set up beside its owner plays Ability");
            Assert.IsFalse(a.Rig.transform.Find("Back").gameObject.activeSelf, "the wall's gear has left the back");
            Assert.IsFalse(a.Rig.Item.gameObject.activeSelf, "Ability frees the hand");
            Assert.AreEqual(0, a.Rig.transform.Find("FrontArm").localEulerAngles.z, 0.01f, "the arm is back in its drawn pose");

            presenter.Refresh(Snapshot(0, Facing.Left, CharacterStatus.Eliminated), 1, null, null);
            Assert.AreEqual(GoblinClip.Death, b.Rig.Current, "elimination cuts any clip short");
            Assert.IsTrue(a.Rig.transform.Find("Back").gameObject.activeSelf, "the gear is back once the wall is gone");
        }

        [Test]
        public void TheWinnersCheerAndTheLosersSulk()
        {
            GoblinView a = Spawn(1), b = Spawn(2);
            using var presenter = new GoblinViewPresenter(new[] { a, b }, _looks, null, "match", 2);
            var result = new MatchResult("match", MatchOutcome.Winner, TeamId.TeamA, MatchTerminationReason.FinalHealthScore,
                new[] { new PlayerState(1, null, TeamId.TeamA, 1), new PlayerState(2, null, TeamId.TeamB, 2) }, new TeamHealthScore[0]);

            presenter.Refresh(Snapshot(100, Facing.Right, CharacterStatus.Alive, result: result), 1, null);

            Assert.AreEqual(GoblinClip.Victory, a.Rig.Current);
            Assert.AreEqual(GoblinClip.Defeat, b.Rig.Current);
        }

        private static bool FlashesRed(GoblinView view)
        {
            foreach (SpriteRenderer part in view.Rig.GetComponentsInChildren<SpriteRenderer>(true))
                if (part.sharedMaterial == null || part.sharedMaterial.shader.name != "Scrappy Goblins/Goblin Hurt") return false;
            return true;
        }

        private GoblinView Spawn(ulong actorId)
        {
            GameObject instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            _objects.Add(instance);
            var view = instance.GetComponent<GoblinView>();
            view.Bind(actorId);
            return view;
        }

        /// <summary>Actor 1 is a Team A Bruiser at x 0, actor 2 a Team B Sneak at x 3; both face <paramref name="second"/>; only actor 2's Health and status change.</summary>
        private static GameStateSnapshot Snapshot(int secondHealth, Facing second, CharacterStatus secondStatus,
            ProjectileState[] projectiles = null, EffectState[] effects = null, MatchResult result = null)
        {
            var players = new[] { new PlayerState(1, null, TeamId.TeamA, 1), new PlayerState(2, null, TeamId.TeamB, 2) };
            var characters = new[]
            {
                new CharacterState(1, FirstPlayableIds.Bruiser, 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(2, FirstPlayableIds.Sneak, secondHealth, 100, 100, secondStatus)
            };
            var movement = new[]
            {
                new MovementState(1, new Vector2Data(0, 0), default, true, second),
                new MovementState(2, new Vector2Data(3, 0), default, true, second)
            };
            var turn = new TurnState(1, 1, TeamId.TeamA, TurnPhase.ActTogether, 50000, null,
                new[] { new ActorActionState(1, ActorActionStatus.Acting) });
            return new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                turn, players, characters, movement, new EnergyState[0], new InventoryState[0],
                projectiles ?? new ProjectileState[0], new TerrainState[0], default, default, result, effects: effects);
        }
    }
}
