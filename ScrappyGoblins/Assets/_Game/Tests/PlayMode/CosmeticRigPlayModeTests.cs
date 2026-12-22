#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.UI007
{
    public sealed class CosmeticRigPlayModeTests
    {
        [UnityTest]
        public IEnumerator CosmeticsFollowTheRunningAnimatorWithoutRebuildingIt()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab");
            var goblin = Object.Instantiate(prefab);
            try
            {
                var view = goblin.GetComponent<GoblinView>();
                var worn = new GoblinCosmetics("skin-gold", "hat-crown", "grave-stone");
                view.SetLook(FirstPlayableIds.Tinkerer, worn);
                view.Show(TeamId.TeamA, Facing.Right, false, null);
                yield return null;
                var rig = view.Rig;
                var animator = rig.GetComponent<Animator>();
                rig.Trigger(GoblinClip.Walk);
                yield return new WaitForSeconds(0.25f);
                Sprite frame = view.Look.Layer(HeroLookView.BodyPath).sprite;
                Assert.That(frame.name, Does.StartWith("Tinkerer_Walk"));
                Assert.AreSame(SkinArt.Load(FirstPlayableIds.Tinkerer, "skin-gold").Body, frame.texture);
                Assert.AreEqual(1, goblin.GetComponentsInChildren<Animator>(true).Length);
                Assert.AreSame(rig.transform.Find("HatAnchor"), view.Look.Hat.transform.parent);

                float time = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                view.SetLook(FirstPlayableIds.Tinkerer, new GoblinCosmetics("skin-gold", "hat-crown", "grave-stone"));
                Assert.AreSame(rig, view.Rig);
                Assert.AreEqual(time, animator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                view.SetLook(FirstPlayableIds.Tinkerer, GoblinCosmetics.None);
                Assert.AreSame(rig, view.Rig);
                Assert.AreEqual(time, animator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                Assert.IsTrue(view.Look.Layer(HeroLookView.HeadgearPath).gameObject.activeInHierarchy);

                view.SetLook(FirstPlayableIds.Tinkerer, worn);
                view.Show(TeamId.TeamA, Facing.Right, true, null);
                Assert.IsFalse(rig.gameObject.activeSelf);
                Assert.IsTrue(view.Look.Gravestone.gameObject.activeInHierarchy);
                view.Show(TeamId.TeamA, Facing.Right, true, null, GoblinVisibility.Hidden);
                Assert.IsFalse(view.Look.Gravestone.gameObject.activeInHierarchy);
            }
            finally { Object.Destroy(goblin); }
            yield return null;
        }
    }
}
#endif
