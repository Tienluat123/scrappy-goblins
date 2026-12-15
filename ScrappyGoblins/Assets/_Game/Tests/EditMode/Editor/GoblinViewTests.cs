using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class GoblinViewTests
    {
        private const string PrefabPath = "Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab";
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject value in _objects) if (value != null) Object.DestroyImmediate(value);
            _objects.Clear();
        }

        [Test]
        public void ShowsTeamFacingAndOnlyTheControlledAim()
        {
            GoblinView a = Spawn(1), b = Spawn(2);
            var presenter = new GoblinViewPresenter(new[] { a, b });

            presenter.Refresh(Snapshot(Facing.Right, Facing.Left, CharacterStatus.Alive), 1, 30);

            Assert.AreNotEqual(Body(a).color, Body(b).color, "teams are told apart by colour");
            Assert.Greater(Visual(a).localScale.x, 0);
            Assert.Less(Visual(b).localScale.x, 0, "a goblin facing left is mirrored");
            Transform aim = Aim(a);
            Assert.IsTrue(aim.gameObject.activeSelf);
            Assert.AreEqual(30, aim.localEulerAngles.z, 0.01f);
            Assert.IsFalse(Aim(b).gameObject.activeSelf, "only the controlled goblin shows its aim");

            presenter.Refresh(Snapshot(Facing.Left, Facing.Left, CharacterStatus.Alive), 1, 150);
            Assert.AreEqual(150, aim.localEulerAngles.z, 0.01f, "the arm points along the local world aim");
            presenter.Refresh(Snapshot(Facing.Left, Facing.Left, CharacterStatus.Eliminated), 1, 30);
            presenter.Refresh(Snapshot(Facing.Left, Facing.Left, CharacterStatus.Eliminated), 2, 10);
            Assert.Less(Body(b).color.a, 1, "an eliminated goblin is dimmed");
            Assert.IsFalse(Aim(b).gameObject.activeSelf, "an eliminated goblin shows no aim");
            presenter.Refresh(Snapshot(Facing.Left, Facing.Left, CharacterStatus.Alive), 1, null);
            Assert.IsFalse(aim.gameObject.activeSelf, "no aim outside the action window");
        }

        private GoblinView Spawn(ulong actorId)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, PrefabPath);
            GameObject instance = Object.Instantiate(prefab);
            _objects.Add(instance);
            var view = instance.GetComponent<GoblinView>();
            Assert.IsNotNull(view, "the goblin prefab carries its view");
            view.Bind(actorId);
            return view;
        }

        private static SpriteRenderer Body(GoblinView view) => view.transform.Find("Visual").GetComponent<SpriteRenderer>();
        private static Transform Visual(GoblinView view) => view.transform.Find("Visual");
        private static Transform Aim(GoblinView view) => view.transform.Find("AimPivot");

        /// <summary>Actor 1 is Team A, actor 2 is Team B; only actor 2's status changes.</summary>
        private static GameStateSnapshot Snapshot(Facing first, Facing second, CharacterStatus secondStatus)
        {
            var players = new[]
            {
                new PlayerState(1, null, TeamId.TeamA, 1),
                new PlayerState(2, null, TeamId.TeamB, 2)
            };
            var characters = new[]
            {
                new CharacterState(1, "tinkerer", 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(2, "tinkerer", secondStatus == CharacterStatus.Alive ? 100 : 0, 100, 100, secondStatus)
            };
            var movement = new[]
            {
                new MovementState(1, new Vector2Data(0, 0), new Vector2Data(0, 0), true, first),
                new MovementState(2, new Vector2Data(3, 0), new Vector2Data(0, 0), true, second)
            };
            return new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.OneVsOne, "arena", MatchStatus.Running),
                null, players, characters, movement, new EnergyState[0], new InventoryState[0], new ProjectileState[0],
                new TerrainState[0], default, default, null);
        }
    }
}
