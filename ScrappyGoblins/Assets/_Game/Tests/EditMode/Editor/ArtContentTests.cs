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

        /// <summary>The octopus is half the Sea's 96 u wide and as high as its arena; it is placed by its face, 17.5 u up.</summary>
        [Test]
        public void TheOctopusFillsHalfTheSeaInEveryFrame()
        {
            foreach ((string name, int frames) in BossClips.Append(("Idle", 14)))
            {
                AnimationClip clip = Load($"Environment/Boss/Octopus_{name}", 8);
                Sprite[] sprites = Frames(clip, "", $"Octopus_{name}", frames);
                foreach (Sprite frame in sprites)
                {
                    Assert.AreEqual(new Vector2(48, 27), (Vector2)frame.bounds.size, frame.name);
                    Assert.AreEqual(17.5f, frame.pivot.y / frame.pixelsPerUnit, 0.01f, frame.name);
                }
            }
        }

        /// <summary>A tentacle is as tall as the Sea's arena nearly is, and rooted at the bottom of its picture.</summary>
        [TestCase("Rise", 6, 10)]
        [TestCase("Idle", 12, 8)]
        [TestCase("Attack", 6, 10)]
        [TestCase("Death", 4, 10)]
        public void TheTentacleIsAGiantInEveryFrame(string name, int frames, int fps)
        {
            AnimationClip clip = Load($"Environment/Boss/Tentacle_{name}", fps);
            Assert.AreEqual(name == "Idle", clip.isLooping);
            foreach (Sprite frame in Frames(clip, "", $"Tentacle_{name}", frames))
            {
                Assert.AreEqual(new Vector2(16, 26), (Vector2)frame.bounds.size, frame.name);
                Assert.AreEqual(new Vector2(256, 0), frame.pivot, frame.name);
            }
        }

        /// <summary>A skin reuses the hero's cells, so its sheets must match the hero's own in size, pivot and scale.</summary>
        [Test]
        public void SkinSheetsMatchTheHeroSheets(
            [Values("Bruiser", "Tinkerer", "Sneak", "Digger")] string hero, [Values("Rust", "Moss", "Gold")] string skin)
        {
            foreach (string layer in new[] { "Back", "Atlas", "TeamAccent", "Headgear", "HeadgearAccent", "FrontArm" })
            {
                string path = $"{Content}Characters/{hero}/Skins/{hero}_{skin}_{layer}.png";
                var sheet = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (hero == "Sneak" && layer.StartsWith("Headgear"))
                {
                    Assert.IsNull(sheet, "Sneak's hood is part of the body");
                    continue;
                }
                Assert.IsNotNull(sheet, path);
                var own = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Content}Characters/{hero}/{hero}_{layer}.png");
                Assert.AreEqual(new Vector2(own.width, own.height), sheet.rect.size, path);
                Assert.AreEqual(64, sheet.pixelsPerUnit, path);
            }
        }

        [TestCase("UI/Textures/GameLogo", new[] { "" }, 712, 324, 100, 0.5f)]
        [TestCase("UI/Textures/MenuHeroes", new[] { "" }, 1056, 496, 100, 0.5f)]
        [TestCase("UI/Textures/Level_", new[] { "Desert", "Sea", "Volcano" }, 880, 392, 100, 0.5f)]
        [TestCase("Cosmetics/Hats/Hat_", new[] { "Goggles", "Helmet", "Crown" }, 96, 96, 64, 0.5f)]
        [TestCase("Cosmetics/Gravestones/Grave_", new[] { "Wood", "Stone", "Gold" }, 96, 96, 64, 0f)]
        [TestCase("UI/Cards/Card_", new[]
        {
            "Bruiser", "Tinkerer", "Sneak", "Digger", "Bruiser_Locked", "Tinkerer_Locked", "Sneak_Locked", "Digger_Locked"
        }, 256, 320, 100, 0.5f)]
        [TestCase("UI/Icons/Icon_", new[]
        {
            "Coins", "SkinRust", "SkinMoss", "SkinGold", "HatGoggles", "HatHelmet", "HatCrown", "GraveWood", "GraveStone", "GraveGold"
        }, 128, 128, 100, 0.5f)]
        [TestCase("UI/Icons/Icon_", new[]
        {
            "ShieldWall", "HeavyBody", "ScrapTurret", "MagneticCollector", "Vanish", "Decoy", "DrillRush", "HiddenTreasure"
        }, 128, 128, 100, 0.5f)]
        [TestCase("Characters/Bruiser/ShieldWall", new[] { "", "_Broken" }, 96, 192, 64, 16f / 192)]
        [TestCase("Characters/Tinkerer/ScrapTurret", new[] { "" }, 64, 64, 64, 4f / 64)]
        [TestCase("Characters/Tinkerer/ScrapTurret_Gun", new[] { "" }, 96, 96, 64, 0.5f)]
        [TestCase("Characters/Tinkerer/Turret_Projectile", new[] { "" }, 48, 48, 128, 0.5f)]
        [TestCase("Characters/Sneak/Decoy", new[] { "", "_TeamAccent" }, 128, 128, 64, 15.5f / 128)]
        [TestCase("Environment/Meteor/Meteor", new[] { "" }, 80, 136, 64, 36f / 136)]
        [TestCase("Environment/PowerRing/PowerRing", new[] { "" }, 144, 144, 64, 0.5f)]
        public void StillSpritesHaveTheirSizeAndPivot(string prefix, string[] names, int width, int height, int pixelsPerUnit, float pivotY)
        {
            foreach (string name in names)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Content}{prefix}{name}.png");
                Assert.IsNotNull(sprite, prefix + name);
                Assert.AreEqual(new Vector2(width, height), sprite.rect.size, sprite.name);
                Assert.AreEqual(width / 2f, sprite.pivot.x, 0.01f, sprite.name);
                Assert.AreEqual(height * pivotY, sprite.pivot.y, 0.01f, sprite.name);
                Assert.AreEqual(pixelsPerUnit, sprite.pixelsPerUnit, sprite.name);
            }
        }

        [TestCase("ExplosionSmall", 7, 232, 232, 0.5f, 0.5f)]
        [TestCase("ExplosionSmall_Glue", 7, 232, 232, 0.5f, 0.5f)]
        [TestCase("ExplosionSmall_Magnet", 7, 232, 232, 0.5f, 0.5f)]
        [TestCase("ExplosionSmall_PowerRing", 7, 232, 232, 0.5f, 0.5f)]
        [TestCase("ExplosionSmall_Turret", 7, 232, 232, 0.5f, 0.5f)]
        [TestCase("ExplosionLarge", 7, 336, 336, 0.5f, 0.5f)]
        [TestCase("GlueArea", 4, 192, 64, 0.5f, 4f / 64)]
        [TestCase("MagnetPull", 6, 192, 192, 0.5f, 0.5f)]
        [TestCase("AirBlast", 5, 208, 128, 8f / 208, 0.5f)]
        [TestCase("SawSparks", 4, 192, 128, 0.5f, 0.25f)]
        [TestCase("MuzzleFlash", 3, 96, 72, 4f / 96, 0.5f)]
        [TestCase("Hit", 4, 144, 144, 0.5f, 0.5f)]
        [TestCase("TerrainDebris", 5, 176, 176, 0.5f, 0.5f)]
        [TestCase("Trail", 4, 64, 64, 0.5f, 28f / 64)]
        [TestCase("ItemPickup", 5, 128, 128, 0.5f, 48f / 128)]
        [TestCase("ChestOpening", 6, 208, 128, 0.5f, 16f / 128)]
        public void EffectSheetsHaveEveryFrame(string sheet, int frames, int width, int height, float pivotX, float pivotY)
        {
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath($"{Content}VFX/Textures/{sheet}.png").OfType<Sprite>().ToArray();
            CollectionAssert.AreEquivalent(Enumerable.Range(0, frames).Select(i => $"{sheet}_{i}"), sprites.Select(s => s.name));
            foreach (Sprite sprite in sprites)
            {
                Assert.AreEqual(new Vector2(width, height), sprite.rect.size, sprite.name);
                Assert.AreEqual(width * pivotX, sprite.pivot.x, 0.01f, sprite.name);
                Assert.AreEqual(height * pivotY, sprite.pivot.y, 0.01f, sprite.name);
                Assert.AreEqual(64, sprite.pixelsPerUnit, sprite.name);
            }
        }

        [Test]
        public void MenuPlatesStretchAsNineSlices(
            [Values("Button_Green", "Button_Teal", "Button_Yellow", "Button_Steel", "Button_Red", "Button_Disabled", "Panel")] string plate)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Content}UI/Textures/{plate}.png");
            Assert.IsNotNull(sprite, plate);
            for (int side = 0; side < 4; side++) Assert.Greater(sprite.border[side], 0f, plate);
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
            foreach (Sprite frame in Frames(clip, child, sprite, frames))
            {
                Assert.AreEqual(64, frame.pixelsPerUnit, frame.name);
                Assert.AreEqual(new Vector2(size, size), frame.rect.size, frame.name);
                Assert.AreEqual(new Vector2(size / 2f, size * pivotY), frame.pivot, frame.name);
            }
        }

        private static Sprite[] Frames(AnimationClip clip, string child, string sprite, int frames)
        {
            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(
                clip, EditorCurveBinding.PPtrCurve(child, typeof(SpriteRenderer), "m_Sprite"));
            Assert.IsNotNull(keys, $"{clip.name} '{child}'");
            CollectionAssert.AreEqual(
                Enumerable.Range(1, frames).Select(i => $"{sprite}_{i:00}"), keys.Select(key => key.value != null ? key.value.name : "missing"));
            return keys.Select(key => (Sprite)key.value).ToArray();
        }
    }
}
