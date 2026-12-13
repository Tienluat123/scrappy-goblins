using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>GP-003: mask carving, dig planning, revisions/progress and collider outlines (4.3.7–4.3.8).</summary>
    public sealed class TerrainTests
    {
        private const string Match = "match";
        private const TerrainCell O = TerrainCell.Empty;
        private const TerrainCell D = TerrainCell.Destructible;
        private const TerrainCell B = TerrainCell.Indestructible;

        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void DestroyObjects()
        {
            foreach (GameObject value in _objects) Object.DestroyImmediate(value);
            _objects.Clear();
        }

        /// <summary>Rows are given top row first, as they read on screen; one cell is one world unit.</summary>
        private static TerrainMask Mask(params TerrainCell[][] rowsTopFirst)
        {
            int height = rowsTopFirst.Length, width = rowsTopFirst[0].Length;
            var cells = new TerrainCell[width * height];
            for (int row = 0; row < height; row++)
            for (int x = 0; x < width; x++)
                cells[(height - 1 - row) * width + x] = rowsTopFirst[row][x];
            return new TerrainMask(width, height, 1, new Vector2Data(0, 0), cells);
        }

        private static TerrainMask Filled(int width, int height, TerrainCell cell = TerrainCell.Destructible)
            => new TerrainMask(width, height, 1, new Vector2Data(0, 0), Enumerable.Repeat(cell, width * height).ToArray());

        private static TerrainCarve Circle(float x, float y, float radius) => new TerrainCarve(new Vector2Data(x, y), radius);
        private static AuthorityContext Authority(string operation = "op") => new AuthorityContext(Match, operation);
        private static GameplayContext Context() => new GameplayContext(Match, new GameplayTestKit.Authorization(), new GameplayTestKit.Clock());

        [Test]
        public void CarveRemovesOnlyDestructibleCellsInsideAndReportsTheChangedCells()
        {
            TerrainMask mask = Mask(
                new[] { D, D, D, D, D },
                new[] { D, D, B, D, D },
                new[] { D, D, D, D, D });
            var changes = new List<TerrainCellRect>();
            mask.Changed += changes.Add;

            Assert.AreEqual(4, mask.CountRemovable(Circle(2.5f, 1.5f, 1)), "centres within 1 u, bedrock excluded");
            Assert.AreEqual(4, mask.Carve(Circle(2.5f, 1.5f, 1)));
            Assert.AreEqual(TerrainCell.Indestructible, mask[2, 1]);
            Assert.AreEqual(TerrainCell.Empty, mask[1, 1]);
            Assert.AreEqual(TerrainCell.Empty, mask[2, 2]);
            Assert.AreEqual(TerrainCell.Destructible, mask[1, 2], "corner centre is √2 away");
            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual((1, 0, 4, 3), (changes[0].XMin, changes[0].YMin, changes[0].XMax, changes[0].YMax));

            Assert.AreEqual(0, mask.Carve(Circle(2.5f, 1.5f, 1)), "a repeated blast applies to what is left");
            Assert.AreEqual(1, changes.Count, "nothing removed, no change reported");
        }

        [Test]
        public void SegmentCannotPassAnIndestructibleWallEvenDiagonallyOrAtItsEnds()
        {
            TerrainMask mask = Mask(
                new[] { O, O, B, O },
                new[] { O, B, O, O },
                new[] { O, O, O, O });
            Assert.IsTrue(mask.CrossesIndestructible(new Vector2Data(0.5f, 0.5f), new Vector2Data(3.5f, 2.5f)));
            Assert.IsTrue(mask.CrossesIndestructible(new Vector2Data(0.5f, 2.5f), new Vector2Data(1.5f, 1.5f)), "ends inside");
            Assert.IsTrue(mask.CrossesIndestructible(new Vector2Data(1.5f, 2.5f), new Vector2Data(2.5f, 1.5f)),
                "squeezing between diagonal bedrock through their shared corner");
            Assert.IsFalse(mask.CrossesIndestructible(new Vector2Data(0.5f, 0.5f), new Vector2Data(3.5f, 0.5f)));
            Assert.IsFalse(mask.CrossesIndestructible(new Vector2Data(3.5f, 0.5f), new Vector2Data(3.5f, 2.5f)));
        }

        [Test]
        public void DigIsPlannedAlongTheAimFromTheTrustedOriginAndRejectedWithoutRemovableCells()
        {
            TerrainMask mask = Mask(
                new[] { O, O, O, O, O, O },
                new[] { O, O, O, D, B, D },
                new[] { D, D, D, D, B, D });
            var terrain = new TerrainService(Context(), "terrain", mask);

            OperationResult<TerrainCarve> right = terrain.PlanDig(new Vector2Data(1.5f, 1.5f), 0, 2, 0.6f);
            Assert.IsTrue(right.IsSuccess);
            Assert.AreEqual(3.5f, right.Value.Center.X, 1e-5f);
            Assert.AreEqual(1.5f, right.Value.Center.Y, 1e-5f);
            Assert.AreEqual(0.6f, right.Value.Radius);
            Assert.AreEqual(0, terrain.Revision, "planning changes nothing");
            Assert.AreEqual(TerrainCell.Destructible, mask[3, 1]);

            Assert.AreEqual(ActionError.InvalidTarget, terrain.PlanDig(new Vector2Data(3.5f, 1.5f), 0, 2, 0.6f).Error,
                "path crosses bedrock");
            Assert.AreEqual(ActionError.InvalidTarget, terrain.PlanDig(new Vector2Data(1.5f, 1.5f), 90, 1, 0.4f).Error,
                "only air in range");
            Assert.IsTrue(terrain.PlanDig(new Vector2Data(1.5f, 1.5f), -90, 1, 0.4f).IsSuccess, "digging down");
        }

        [Test]
        public void RevisionMovesOnlyWhenCellsAreRemovedAndProgressWaitsForColliders()
        {
            var terrain = new TerrainService(Context(), "terrain", Filled(4, 4));
            Assert.AreEqual(TerrainProgressStatus.Pending, terrain.ReadProgress().Status, "no collider built yet");
            terrain.MarkCollidersBuilt();
            Assert.AreEqual(TerrainProgressStatus.Ready, terrain.ReadProgress().Status);

            OperationResult<TerrainProgress> blast = terrain.Destroy(Authority(), Circle(1, 1, 1));
            Assert.IsTrue(blast.IsSuccess);
            Assert.AreEqual(1, blast.Value.RequiredRevision);
            Assert.AreEqual(TerrainProgressStatus.Pending, blast.Value.Status);
            Assert.AreEqual(0ul, blast.Value.ColliderRevision);

            OperationResult<TerrainProgress> again = terrain.Destroy(Authority("op-2"), Circle(1, 1, 1));
            Assert.AreEqual(1, again.Value.RequiredRevision, "removing nothing keeps the revision");
            terrain.MarkCollidersBuilt();
            TerrainProgress ready = terrain.ReadProgress();
            Assert.AreEqual((TerrainProgressStatus.Ready, 1ul, (ulong?)1), (ready.Status, ready.RequiredRevision, ready.ColliderRevision));

            terrain.MarkCollidersFaulted();
            Assert.AreEqual(TerrainProgressStatus.Faulted, terrain.ReadProgress().Status);
        }

        [Test]
        public void MaskChangeSubscribersAlreadySeeTheNewRevision()
        {
            var terrain = new TerrainService(Context(), "terrain", Filled(4, 4));
            ulong? seen = null;
            terrain.Mask.Changed += _ =>
            {
                seen = terrain.Revision;
                terrain.MarkCollidersBuilt(); // a builder that rebuilds synchronously
            };

            terrain.Destroy(Authority(), Circle(1, 1, 1));

            Assert.AreEqual(1ul, seen);
            Assert.AreEqual(TerrainProgressStatus.Ready, terrain.ReadProgress().Status);
        }

        [Test]
        public void DestroyFromAnotherMatchIsRejectedWithoutChange()
        {
            var terrain = new TerrainService(Context(), "terrain", Filled(3, 3));
            OperationResult<TerrainProgress> result = terrain.Destroy(new AuthorityContext("other", "op"), Circle(1.5f, 1.5f, 1));
            Assert.AreEqual(ActionError.Unauthorized, result.Error);
            Assert.AreEqual(0, terrain.Revision);
            Assert.AreEqual(TerrainCell.Destructible, terrain.Mask[1, 1]);
        }

        [Test]
        public void OutlinesFollowTheCellsWithHolesAndSeparateDiagonals()
        {
            TerrainMask ring = Mask(
                new[] { D, D, D },
                new[] { D, O, D },
                new[] { D, D, B });
            List<Vector2[]> paths = TerrainOutline.Trace(ring, new TerrainCellRect(0, 0, 3, 3));
            Assert.AreEqual(2, paths.Count);
            Vector2[] outer = paths.Single(p => SignedArea(p) > 0), hole = paths.Single(p => SignedArea(p) < 0);
            CollectionAssert.AreEquivalent(new[] { V(0, 0), V(3, 0), V(3, 3), V(0, 3) }, outer, "straight runs merged");
            CollectionAssert.AreEquivalent(new[] { V(1, 1), V(2, 1), V(2, 2), V(1, 2) }, hole);
            Assert.AreEqual(8, SignedArea(outer) + SignedArea(hole), 1e-5f, "area equals the solid cell count");

            TerrainMask diagonal = Mask(
                new[] { O, D },
                new[] { D, O });
            paths = TerrainOutline.Trace(diagonal, new TerrainCellRect(0, 0, 2, 2));
            Assert.AreEqual(2, paths.Count);
            Assert.IsTrue(paths.All(p => p.Length == 4 && Mathf.Approximately(SignedArea(p), 1)));

            TerrainMask wide = Filled(4, 1);
            paths = TerrainOutline.Trace(wide, new TerrainCellRect(2, 0, 4, 1));
            Assert.AreEqual(1, paths.Count, "a chunk closes its paths on its border");
            CollectionAssert.AreEquivalent(new[] { V(2, 0), V(4, 0), V(4, 1), V(2, 1) }, paths[0]);
        }

        [Test]
        public void CollidersMatchTheMaskAfterACarveAndReportWhenRebuilt()
        {
            var cells = Enumerable.Repeat(TerrainCell.Destructible, 64 * 32).ToArray();
            var mask = new TerrainMask(64, 32, 0.25f, new Vector2Data(-8, -4), cells);
            var root = new GameObject("Terrain");
            _objects.Add(root);
            root.transform.position = new Vector3(-8, -4, 0);
            var builder = root.AddComponent<TerrainColliderBuilder>();
            var terrain = new TerrainService(Context(), "terrain", mask);
            builder.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);
            Assert.AreEqual(TerrainProgressStatus.Ready, terrain.ReadProgress().Status, "baseline built on bind");
            Assert.IsTrue(IsSolid(root, new Vector2(0, 0)));

            terrain.Destroy(Authority(), Circle(0, 0, 1.5f));
            Assert.AreEqual(TerrainProgressStatus.Pending, terrain.ReadProgress().Status);
            Assert.IsTrue(IsSolid(root, new Vector2(0, 0)), "colliders lag until the rebuild");
            builder.Rebuild();
            Assert.AreEqual(TerrainProgressStatus.Ready, terrain.ReadProgress().Status);
            Assert.IsFalse(IsSolid(root, new Vector2(0, 0)), "no invisible collider inside the crater");
            Assert.IsFalse(IsSolid(root, new Vector2(1.2f, 0.3f)));
            Assert.IsTrue(IsSolid(root, new Vector2(2, 0)));
            Assert.IsTrue(IsSolid(root, new Vector2(-6, -3)), "untouched chunk keeps its collider");

            terrain.Destroy(Authority("op-2"), Circle(-6, 2, 1));
            builder.Rebuild();
            Assert.IsFalse(IsSolid(root, new Vector2(-6, 2)));
            Assert.IsTrue(IsSolid(root, new Vector2(0, 2)), "a crater enclosed by solid cells leaves the rest solid");
        }

        private static bool IsSolid(GameObject root, Vector2 point)
            => root.GetComponentsInChildren<PolygonCollider2D>().Any(c => c.enabled && c.OverlapPoint(point));

        private static Vector2 V(float x, float y) => new Vector2(x, y);

        private static float SignedArea(Vector2[] path)
        {
            float area = 0;
            for (int i = 0; i < path.Length; i++)
            {
                Vector2 a = path[i], b = path[(i + 1) % path.Length];
                area += a.x * b.y - b.x * a.y;
            }
            return area / 2;
        }
    }
}
