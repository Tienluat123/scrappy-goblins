#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.GP005
{
    /// <summary>
    /// GP-005 acceptance: one carve, with its collider rebuild, repaint and upload, stays within the frame budget on
    /// the largest arena (Desert, 1536 × 432 cells, colours at 3×). The carve is the widest the data allows today: a
    /// Rusty Rocket (1.4 u) in the softest ground (Desert ×1.4), centred on a chunk so it rebuilds 3 × 3 chunks.
    /// </summary>
    public sealed class TerrainBudgetPlayModeTests
    {
        private const string MatchId = "gp005-budget";
        private const string ShapePath = "Assets/_Game/Content/Arenas/Desert/TerrainShape_Desert.png";
        private const string ColorsPath = "Assets/_Game/Content/Arenas/Desert/TerrainColors_Desert.png";
        private const float BlastScale = 1.4f;
        private const float RocketRadius = 1.4f;
        /// <summary>A quarter of a 60 fps frame (16.7 ms), leaving the rest for physics, rendering and gameplay.</summary>
        private const double BudgetMs = 4;

        private GameObject _root;

        [TearDown]
        public void TearDown()
        {
            if (_root != null) Object.Destroy(_root);
        }

        [UnityTest]
        public IEnumerator OneWideCarveOnTheDesertStaysWithinTheFrameBudget()
        {
            _root = new GameObject("Terrain_Desert");
            var authoring = _root.AddComponent<TerrainAuthoring>();
            var settings = new SerializedObject(authoring);
            settings.FindProperty("_shape").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(ShapePath);
            settings.FindProperty("_colors").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(ColorsPath);
            settings.FindProperty("_blastScale").floatValue = BlastScale;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var colliders = _root.AddComponent<TerrainColliderBuilder>();
            var view = _root.AddComponent<TerrainView>();

            var clock = new StubClock();
            var gameplay = new GameplayContext(MatchId, clock, clock);
            TerrainMask mask = authoring.CreateMask();
            var terrain = new TerrainService(gameplay, authoring.TerrainId, mask, authoring.BlastScale);
            colliders.Bind(mask, terrain.MarkCollidersBuilt, terrain.MarkCollidersFaulted);
            view.Bind(mask, authoring.Colors);
            yield return null;
            yield return null;

            List<Vector2Data> centres = ChunkCentres(mask, colliders.ChunkSize);
            Assert.That(centres.Count, Is.GreaterThanOrEqualTo(4), "enough solid ground on the Desert islands to measure");
            float radius = RocketRadius * terrain.BlastScale;

            using ProfilerRecorder upload = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, TerrainView.UploadMarkerName);
            var report = new List<string>();
            double worst = 0;
            uint blasts = 0;
            for (int i = 0; i < centres.Count; i++)
            {
                // Twice per spot, the second offset by half a chunk, so later carves cut already ragged ground.
                for (int pass = 0; pass < 2; pass++)
                {
                    Vector2Data at = pass == 0 ? centres[i] : new Vector2Data(centres[i].X + 1, centres[i].Y - 0.5f);
                    yield return null;
                    var timer = Stopwatch.StartNew();
                    gameplay.Events.BeginOperation();
                    OperationResult<TerrainProgress> result = terrain.Destroy(new AuthorityContext(MatchId, $"blast:{++blasts}"),
                        new TerrainCarve(at, radius));
                    gameplay.Events.Commit();
                    double carveMs = timer.Elapsed.TotalMilliseconds;
                    timer.Restart();
                    colliders.Rebuild();
                    double rebuildMs = timer.Elapsed.TotalMilliseconds;
                    Assert.IsTrue(result.IsSuccess);
                    Assert.AreEqual(TerrainProgressStatus.Ready, terrain.ReadProgress().Status);
                    // Destroy repaints and uploads the carved block. Only without region copies does the carve frame's
                    // LateUpdate re-upload the whole texture; that sample is complete one frame later.
                    yield return null;
                    double uploadMs = upload.LastValue / 1e6;
                    double total = carveMs + rebuildMs + uploadMs;
                    // The first carve pays for JIT and first-use allocations; report it but keep it out of the budget.
                    if (blasts > 1) worst = System.Math.Max(worst, total);
                    report.Add($"#{blasts} carve+draw {carveMs:0.00} ms, colliders {rebuildMs:0.00} ms, upload {uploadMs:0.00} ms = {total:0.00} ms");
                }
            }

            Debug.Log($"GP-005 terrain budget, radius {radius:0.00} u, region copies {SystemInfo.copyTextureSupport}, " +
                $"worst {worst:0.00} ms of {BudgetMs} ms:\n" + string.Join("\n", report));
            Assert.That(worst, Is.LessThanOrEqualTo(BudgetMs), string.Join("\n", report));

            // What reaches the GPU: the first crater is see-through, untouched bedrock still drawn.
            Texture texture = _root.GetComponent<SpriteRenderer>().sprite.texture;
            int scale = texture.width / mask.Width;
            Vector2Int crater = Cell(mask, centres[0]);
            Vector2Int bedrock = InnerBedrock(mask);
            Assert.AreEqual(0, GpuAlpha(texture, crater.x * scale + scale / 2, crater.y * scale + scale / 2), "crater drawn empty");
            Assert.Greater(GpuAlpha(texture, bedrock.x * scale + scale / 2, bedrock.y * scale + scale / 2), 0, "bedrock still drawn");
        }

        private static Vector2Int Cell(TerrainMask mask, Vector2Data point)
            => new Vector2Int((int)((point.X - mask.Origin.X) / mask.CellSize), (int)((point.Y - mask.Origin.Y) / mask.CellSize));

        private static Vector2Int InnerBedrock(TerrainMask mask)
        {
            for (int y = 1; y < mask.Height - 1; y++)
            for (int x = 1; x < mask.Width - 1; x++)
                if (mask[x, y] == TerrainCell.Indestructible && mask.IsSolid(x - 1, y) && mask.IsSolid(x + 1, y)
                    && mask.IsSolid(x, y - 1) && mask.IsSolid(x, y + 1))
                    return new Vector2Int(x, y);
            Assert.Fail("The Desert has no inner bedrock cell.");
            return default;
        }

        /// <summary>Reads one pixel back from the GPU copy of the texture.</summary>
        private static byte GpuAlpha(Texture texture, int x, int y)
        {
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                pixel.ReadPixels(new Rect(x, y, 1, 1), 0, 0, false);
                return pixel.GetPixel(0, 0).a > 0.5f ? (byte)255 : (byte)0;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixel);
            }
        }

        /// <summary>Centres of chunks well inside destructible ground, one column every three chunks, just below the surface.</summary>
        private static List<Vector2Data> ChunkCentres(TerrainMask mask, int chunkSize)
        {
            var centres = new List<Vector2Data>();
            for (int cx = 2; (cx + 1) * chunkSize < mask.Width; cx += 3)
            {
                int x = cx * chunkSize + chunkSize / 2;
                for (int cy = mask.Height / chunkSize - 2; cy >= 1; cy--)
                {
                    int y = cy * chunkSize + chunkSize / 2;
                    if (mask[x, y] != TerrainCell.Destructible || mask[x, y + chunkSize] == TerrainCell.Empty) continue;
                    // Ground reaches at least a chunk above: the carve's top row of chunks has solid cells to trace.
                    centres.Add(new Vector2Data(mask.Origin.X + x * mask.CellSize, mask.Origin.Y + y * mask.CellSize));
                    break;
                }
            }
            return centres;
        }

        private sealed class StubClock : ISimulationClock, IActionAuthorization
        {
            public long NowMs => 0;
            public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public bool MayAct(ulong actorId) => false;
        }
    }
}
#endif
