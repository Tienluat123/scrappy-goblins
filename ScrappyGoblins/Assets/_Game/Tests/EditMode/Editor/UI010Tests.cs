using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class UI010Tests
    {
        private readonly List<Object> _objects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _objects) if (o != null) Object.DestroyImmediate(o);
            foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (camera.name == "MinimapCamera") Object.DestroyImmediate(camera.gameObject);
            _objects.Clear();
        }

        [Test]
        public void TheMinimapShowsEveryGoblinInSightAndTheOwnOneStandsOut()
        {
            var canvas = new GameObject("Hud", typeof(RectTransform), typeof(Canvas));
            _objects.Add(canvas);
            var output = new GameObject("Main").AddComponent<Camera>();
            _objects.Add(output.gameObject);
            output.orthographic = true;
            output.orthographicSize = 5;
            output.transform.position = new Vector3(0, 0, -10);

            MinimapView minimap = MinimapView.Create((RectTransform)canvas.transform, output, new Rect(-48, -10, 96, 30));
            minimap.Show(Snapshot(), viewerActorId: 1);

            Image[] dots = minimap.GetComponentsInChildren<Image>().Where(i => i.name == "Goblin").ToArray();
            Assert.AreEqual(2, dots.Length, "the eliminated goblin has no dot");
            Image own = dots.Single(d => d.rectTransform.sizeDelta.x > 10);
            Image enemy = dots.Single(d => d != own);
            Assert.Less(own.rectTransform.anchoredPosition.x, 0, "the goblin left of the centre is left on the map");
            Assert.Greater(enemy.rectTransform.anchoredPosition.x, 0);
            Assert.AreNotEqual(own.color, enemy.color);
            Assert.IsTrue(minimap.GetComponentsInChildren<Graphic>().All(g => !g.raycastTarget), "clicks reach the aim");
        }

        [Test]
        public void AVanishedEnemyHasNoDot_AndAVanishedTeammateStaysFaint()
        {
            var canvas = new GameObject("Hud", typeof(RectTransform), typeof(Canvas));
            _objects.Add(canvas);
            var output = new GameObject("Main").AddComponent<Camera>();
            _objects.Add(output.gameObject);
            output.orthographic = true;

            // Offline and hot seat, the snapshot keeps every goblin; only the Vanish effect says who is hidden.
            var players = new[] { new PlayerState(1, null, TeamId.TeamA, 1), new PlayerState(2, null, TeamId.TeamB, 2), new PlayerState(3, null, TeamId.TeamA, 4) };
            var characters = new[]
            {
                new CharacterState(1, FirstPlayableIds.Bruiser, 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(2, FirstPlayableIds.Sneak, 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(4, FirstPlayableIds.Sneak, 100, 100, 100, CharacterStatus.Alive)
            };
            var movement = new[]
            {
                new MovementState(1, new Vector2Data(-30, 0), default, true, Facing.Right),
                new MovementState(2, new Vector2Data(30, 0), default, true, Facing.Left),
                new MovementState(4, new Vector2Data(0, 0), default, true, Facing.Left)
            };
            var effects = new[]
            {
                new EffectState(7, EffectKind.Vanish, AbilityIds.Vanish, 2, default, true, 5),
                new EffectState(8, EffectKind.Vanish, AbilityIds.Vanish, 4, default, true, 5)
            };
            var snapshot = new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.TwoVsTwo, "arena", MatchStatus.Running),
                null, players, characters, movement, new EnergyState[0], new InventoryState[0],
                new ProjectileState[0], new TerrainState[0], default, default, null, effects: effects);

            MinimapView minimap = MinimapView.Create((RectTransform)canvas.transform, output, new Rect(-48, -10, 96, 30));
            minimap.Show(snapshot, viewerActorId: 1);

            Image[] dots = minimap.GetComponentsInChildren<Image>().Where(i => i.name == "Goblin").ToArray();
            Assert.AreEqual(2, dots.Length, "the vanished enemy has no dot");
            Assert.IsFalse(dots.Any(d => d.rectTransform.anchoredPosition.x > 1), "nothing where the enemy stands");
            Image teammate = dots.Single(d => d.rectTransform.sizeDelta.x < 10);
            Assert.Less(teammate.color.a, 1, "the vanished teammate is faint");
            Assert.AreEqual(0, minimap.transform.GetSiblingIndex(), "drawn under the HUD's overlays");
        }

        private static GameStateSnapshot Snapshot()
        {
            var players = new[]
            {
                new PlayerState(1, null, TeamId.TeamA, 1), new PlayerState(2, null, TeamId.TeamB, 2),
                new PlayerState(3, null, TeamId.TeamB, 3)
            };
            var characters = new[]
            {
                new CharacterState(1, FirstPlayableIds.Bruiser, 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(2, FirstPlayableIds.Sneak, 100, 100, 100, CharacterStatus.Alive),
                new CharacterState(3, FirstPlayableIds.Tinkerer, 0, 100, 100, CharacterStatus.Eliminated)
            };
            var movement = new[]
            {
                new MovementState(1, new Vector2Data(-30, 0), default, true, Facing.Right),
                new MovementState(2, new Vector2Data(30, 0), default, true, Facing.Left),
                new MovementState(3, new Vector2Data(10, 0), default, true, Facing.Left)
            };
            return new GameStateSnapshot(
                new MatchState("match", GameMode.OfflinePractice, MatchFormat.TwoVsTwo, "arena", MatchStatus.Running),
                null, players, characters, movement, new EnergyState[0], new InventoryState[0],
                new ProjectileState[0], new TerrainState[0], default, default, null);
        }
    }
}
