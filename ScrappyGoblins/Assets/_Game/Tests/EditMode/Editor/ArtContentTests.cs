using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ScrappyGoblins.Tests.EditMode
{
    /// <summary>Guards the sliced atlases and clips: a re-slice that drops a frame would otherwise only show in play.</summary>
    public sealed class ArtContentTests
    {
        private const string Content = "Assets/_Game/Content/";
        private static readonly string[] Looping = { "Idle", "Walk", "Fall", "Dig", "Victory" };

        private static readonly (string Name, int Frames)[] HeroClips =
        {
            ("Idle", 6), ("Walk", 8), ("Jump", 2), ("Fall", 2), ("Land", 2), ("Aim", 1), ("Fire", 3), ("Hit", 2),
            ("Death", 6), ("Dig", 4), ("Craft", 3), ("Ability", 4), ("PickUp", 4), ("Throw", 4), ("Victory", 6), ("Defeat", 4)
        };

        private static readonly (string Name, int Frames)[] BossClips = { ("Attack", 6), ("Hit", 2), ("Death", 6) };

        [Test]
        public void HeroClipsAnimateEveryLayerAndAnchor([Values("Bruiser", "Tinkerer", "Sneak", "Digger")] string hero)
        {
            foreach ((string name, int frames) in HeroClips)
            {
                AnimationClip clip = Load($"Characters/{hero}/{hero}_{name}");
                AssertFrames(clip, "Back", $"{hero}Back_{name}", frames, 160, 0);
                AssertFrames(clip, "FrontArm", $"{hero}FrontArm_{name}", frames, 160, 0);
                AssertFrames(clip, "", $"{hero}_{name}", frames, 160, 0);
                AssertFrames(clip, "TeamAccent", $"{hero}Accent_{name}", frames, 160, 0);
                AssertFrames(clip, "Headgear", $"{hero}Headgear_{name}", frames, 160, 0);
                AssertFrames(clip, "Headgear/TeamAccent", $"{hero}HeadgearAccent_{name}", frames, 160, 0);
                foreach (string anchor in new[] { "HatAnchor", "WeaponGrip" })
                foreach (string property in new[] { "m_LocalPosition.x", "m_LocalPosition.y", "localEulerAnglesRaw.z" })
                {
                    AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, EditorCurveBinding.FloatCurve(anchor, typeof(Transform), property));
                    Assert.AreEqual(frames, curve?.length, $"{clip.name} {anchor} {property}");
                }
                Assert.AreEqual(Looping.Contains(name), clip.isLooping, clip.name);
            }
        }

        [TestCase("SmallBoss", 128, 0f, 6, 10)]
        [TestCase("LargeBoss", 256, 0.5f, 48, 20, Description = "flies, so it is placed by its centre")]
        public void BossClipsHaveEveryFrame(string boss, int size, float pivotY, int idleFrames, int idleFps)
        {
            AssertFrames(Load($"Environment/Boss/{boss}_Idle", idleFps), "", $"{boss}_Idle", idleFrames, size, pivotY);
            foreach ((string name, int frames) in BossClips)
                AssertFrames(Load($"Environment/Boss/{boss}_{name}"), "", $"{boss}_{name}", frames, size, pivotY);
        }

        private static AnimationClip Load(string path, int fps = 10)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Content + path + ".anim");
            Assert.IsNotNull(clip, path);
            Assert.AreEqual(fps, clip.frameRate, path);
            return clip;
        }

        private static void AssertFrames(AnimationClip clip, string child, string sprite, int frames, int size, float pivotY)
        {
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(
                clip, EditorCurveBinding.PPtrCurve(child, typeof(SpriteRenderer), "m_Sprite"));
            Assert.IsNotNull(keys, $"{clip.name} '{child}'");
            CollectionAssert.AreEqual(
                Enumerable.Range(1, frames).Select(i => $"{sprite}_{i:00}"), keys.Select(key => key.value != null ? key.value.name : "missing"));
            foreach (Sprite frame in keys.Select(key => (Sprite)key.value))
            {
                Assert.AreEqual(64, frame.pixelsPerUnit, frame.name);
                Assert.AreEqual(new Vector2(size, size), frame.rect.size, frame.name);
                Assert.AreEqual(new Vector2(size / 2f, size * pivotY), frame.pivot, frame.name);
            }
        }
    }
}
