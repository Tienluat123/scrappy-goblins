using System;
using System.Collections.Generic;
using NUnit.Framework;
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
    }
}
