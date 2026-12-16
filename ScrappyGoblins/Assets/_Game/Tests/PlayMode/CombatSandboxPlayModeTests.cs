#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Sandbox;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.GP002
{
    /// <summary>GP-002 acceptance in Sandbox_Combat: both Basic weapons fired with real input resolve their effects.</summary>
    public sealed class CombatSandboxPlayModeTests : InputTestFixture
    {
        private const string ScenePath = "Assets/_Game/Scenes/Sandbox/Sandbox_Combat.unity";
        private const ulong ShooterId = 1;
        private const ulong TargetId = 2;
        private Mouse _mouse;
        private CombatSandbox _sandbox;

        private IEnumerator LoadSandbox()
        {
            InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            _sandbox = Object.FindFirstObjectByType<CombatSandbox>();
            Assert.IsNotNull(_sandbox);
            Assert.IsTrue(_sandbox.IsReady, "Sandbox composition failed to start.");
            Object.FindFirstObjectByType<GameplayInputDriver>().SendMessage("OnApplicationFocus", true);
            // Flat ground around x −5..−3.5; frozen X keeps the frictionless capsules from sliding.
            Hold(_sandbox.Shooter.GetComponent<Rigidbody2D>(), new Vector2(-5, -3.4f));
            Hold(_sandbox.Target.GetComponent<Rigidbody2D>(), new Vector2(-3.7f, -3.4f));
            yield return Fixed(60);
        }

        [UnityTest]
        public IEnumerator ClickingTwiceFiresTheSlingshotIntoTheGoblinInFront()
        {
            yield return LoadSandbox();
            yield return PointAt(new Vector2(2, 0));
            yield return ClickTwice(); // ~0% power: 4 u/s at 0°
            Assert.AreEqual(1, _sandbox.Projectiles.ActiveCount);
            Assert.AreEqual(85, Energy, 1e-6, "Slingshot costs 15 Energy");

            yield return UntilLanded();
            Assert.AreEqual(85, _sandbox.ReadCharacter(TargetId).CurrentHealth, "15 direct damage");
            Assert.AreEqual(100, _sandbox.ReadCharacter(ShooterId).CurrentHealth);
            Assert.AreEqual(0, _sandbox.Terrain.Revision, "Slingshot does not dig");
        }

        [UnityTest]
        public IEnumerator ScrapBombAimedDownHurtsTheShooterAndDigsACrater()
        {
            yield return LoadSandbox();
            _sandbox.Controller.SelectWeapon(FirstPlayableIds.ScrapBomb);
            yield return null;
            Assert.AreEqual(FirstPlayableIds.ScrapBomb, _sandbox.Weapons.ReadSelection(ShooterId).SelectedWeaponId);
            yield return PointAt(new Vector2(0.03f, -1)); // straight down clamps to the −85° limit; close, so the HUD is not under it
            yield return ClickTwice();
            yield return UntilLanded();
            Assert.AreEqual(70, Energy, 1e-6, "Scrap Bomb costs 30 Energy");
            Assert.That(_sandbox.ReadCharacter(ShooterId).CurrentHealth, Is.LessThan(100), "Self Damage");
            Assert.AreEqual(1, _sandbox.Terrain.Revision, "the blast carves terrain");
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(TerrainProgressStatus.Ready, _sandbox.Terrain.ReadProgress().Status);
        }

        [UnityTest]
        public IEnumerator TurnDeadlineFiresAnAimedChargeOnce()
        {
            yield return LoadSandbox();
            yield return PointAt(new Vector2(2, 0));
            Press(_mouse.leftButton); yield return null; Release(_mouse.leftButton);
            yield return new WaitForSeconds(0.3f);
            uint turn = _sandbox.TurnId;

            _sandbox.NextTurn();
            Assert.AreEqual(1, _sandbox.Projectiles.ActiveCount, "the deadline fired the aimed charge");
            Assert.AreEqual(ChargeStatus.Fired, _sandbox.Weapons.ReadCharge(ShooterId).Status);
            yield return null;
            yield return null;
            Assert.AreEqual(turn + 1, _sandbox.TurnId);
            Assert.AreEqual(ChargeStatus.Fired, _sandbox.Weapons.ReadCharge(ShooterId).Status, "no new charge or shot");
            Assert.That(_sandbox.Projectiles.ActiveCount, Is.LessThanOrEqualTo(1));
            yield return UntilLanded();
        }

        private double Energy => _sandbox.ReadEnergy().CurrentEnergy.Value;

        private static void Hold(Rigidbody2D body, Vector2 position)
        {
            body.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            body.position = position;
            body.linearVelocity = Vector2.zero;
        }

        /// <summary>Puts the pointer at a world offset from the shooter, then lets the input read it.</summary>
        private IEnumerator PointAt(Vector2 offset)
        {
            Vector2 shooter = _sandbox.Shooter.GetComponent<Rigidbody2D>().position;
            Set(_mouse.position, (Vector2)Camera.main.WorldToScreenPoint(shooter + offset));
            yield return null;
            yield return null;
        }

        /// <summary>The first click starts aiming, the second fires right away.</summary>
        private IEnumerator ClickTwice()
        {
            for (int i = 0; i < 2; i++)
            {
                Press(_mouse.leftButton);
                yield return null;
                Release(_mouse.leftButton);
                yield return null;
            }
            yield return null;
        }

        private IEnumerator UntilLanded()
        {
            for (int i = 0; i < 400 && _sandbox.Projectiles.ActiveCount > 0; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(0, _sandbox.Projectiles.ActiveCount, "the projectile ends, so Resolve could finish");
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }
    }
}
#endif
