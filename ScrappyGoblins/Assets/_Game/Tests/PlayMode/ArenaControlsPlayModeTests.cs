#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.INT001
{
    /// <summary>
    /// INT-001 acceptance handed over from UI-001 (#85): the keyboard and mouse controls and the camera, against the
    /// real local match in Arena_Prototype rather than mock ports.
    /// </summary>
    public sealed class ArenaControlsPlayModeTests : InputTestFixture
    {
        private Keyboard _keyboard;
        private Mouse _mouse;
        private OfflineArenaInstaller _arena;
        private ClientPresentationRoot _root;

        public override void Setup()
        {
            base.Setup();
            // The menu's UI actions are a shared asset: an earlier test leaves them bound to the real devices.
            foreach (var asset in Resources.FindObjectsOfTypeAll<InputActionAsset>())
            {
                asset.devices = new InputDevice[0];
                asset.devices = null;
            }
        }

        public override void TearDown()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator ControlsReachTheRealMatchAndTheCameraFramesIt()
        {
            yield return EnterArena();
            LocalSeat seat = _arena.Client.Controlled;
            Rigidbody2D body = seat.Goblin.GetComponent<Rigidbody2D>();
            Camera camera = Camera.main;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(camera.WorldToViewportPoint(body.position).x, Is.InRange(.1f, .9f), "The camera follows the active goblin.");

            // A/D: MoveInput reaches Movement, moves the goblin and spends Energy.
            float x = body.position.x; double energy = Energy(seat);
            // Either team may start, and both spawn near an edge: walk towards the centre.
            float direction = x < 0 ? 1 : -1;
            var walk = x < 0 ? _keyboard.dKey : _keyboard.aKey;
            Press(walk);
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            Release(walk);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            Assert.Greater((body.position.x - x) * direction, 0.2f, "A/D walks the goblin.");
            Assert.Less(Energy(seat), energy, "Walking spends Energy.");

            // W: JumpCommand lifts the goblin.
            float ground = body.position.y, top = ground;
            Press(_keyboard.wKey); yield return null; Release(_keyboard.wKey);
            for (int i = 0; i < 30; i++) { yield return new WaitForFixedUpdate(); top = Mathf.Max(top, body.position.y); }
            Assert.Greater(top, ground + 0.2f, "W jumps.");
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate();

            // The pointer aims (locally); F locks the angle until pressed again.
            yield return PointAt(body, new Vector2(direction * 2, 2));
            Assert.AreEqual(45, _root.Input.Controller.AimDegrees, 3, "The aim follows the pointer.");
            Press(_keyboard.fKey); yield return null; Release(_keyboard.fKey);
            yield return PointAt(body, new Vector2(direction * 2, -2));
            Assert.AreEqual(45, _root.Input.Controller.AimDegrees, 3, "F locks the angle.");
            Press(_keyboard.fKey); yield return null; Release(_keyboard.fKey);
            yield return PointAt(body, new Vector2(direction * 2, -2));
            Assert.AreEqual(-45, _root.Input.Controller.AimDegrees, 3, "F again unlocks it.");

            // With the shovel, holding the left button digs along the aim and pays Energy until let go.
            // Number keys pick the item in that place of the HUD list: 3 is the shovel.
            Press(_keyboard.digit3Key); yield return null; Release(_keyboard.digit3Key);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(FirstPlayableIds.Shovel, SelectedItem(seat), "3 selects the third item.");
            yield return PointAt(body, new Vector2(direction * 0.3f, -2));
            energy = Energy(seat);
            Press(_mouse.leftButton); yield return new WaitForSecondsRealtime(0.5f); Release(_mouse.leftButton);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.Less(Energy(seat), energy, "Holding the shovel digs, and only a dig that carves is paid for.");
            Assert.IsFalse(_root.Input.Controller.HasCharge, "Letting go stops digging.");
            energy = Energy(seat);
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(energy, Energy(seat), "Nothing is paid once the button is up.");
            Press(_keyboard.digit1Key); yield return null; Release(_keyboard.digit1Key);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(FirstPlayableIds.Slingshot, SelectedItem(seat), "1 selects the first item.");

            // Mouse wheel and the HUD buttons zoom; V shows the whole arena; Shift+drag pans; R follows again.
            Set(_mouse.position, new Vector2(camera.pixelWidth * 0.5f, camera.pixelHeight * 0.6f));
            yield return null;
            float size = _root.CameraRig.ManualSize;
            Set(_mouse.scroll, new Vector2(0, -120)); yield return null; Set(_mouse.scroll, Vector2.zero);
            yield return null;
            Assert.Greater(_root.CameraRig.ManualSize, size, "Scrolling down zooms out.");
            size = _root.CameraRig.ManualSize;
            FindButton("ZoomInButton").onClick.Invoke();
            Assert.Less(_root.CameraRig.ManualSize, size, "The + button zooms in.");

            Press(_keyboard.vKey); yield return null; Release(_keyboard.vKey);
            yield return null;
            Assert.Less(Vector2.Distance(_root.CameraRig.FocusPosition, new Rect(-48, -13.5f, 96, 27).center), 0.5f,
                "V frames the whole arena.");
            Press(_keyboard.rKey); yield return null; Release(_keyboard.rKey);
            yield return null;
            Assert.IsFalse(_root.CameraRig.IsFreeLook);

            Press(_keyboard.leftShiftKey); Press(_mouse.leftButton);
            for (int i = 0; i < 3; i++) { Set(_mouse.delta, new Vector2(-40, 0)); yield return null; }
            Release(_mouse.leftButton); Release(_keyboard.leftShiftKey);
            yield return null;
            Assert.IsTrue(_root.CameraRig.IsFreeLook, "Shift+drag pans away from the goblin.");
            Press(_keyboard.rKey); yield return null; Release(_keyboard.rKey);
            yield return null;
            Assert.IsFalse(_root.CameraRig.IsFreeLook, "R returns to following the goblin.");

            // Right click cancels an aim for free; a click starts aiming and the next click fires. The camera
            // frames the live projectile until it lands.
            // Low and close: zoomed in, a point far above the goblin can sit under the HUD, which keeps the click.
            yield return PointAt(body, new Vector2(direction * 1.5f, 0.8f));
            Assert.IsFalse(EventSystem.current.IsPointerOverGameObject(), "The aim point is clear of the HUD.");
            energy = Energy(seat);
            yield return Click(_mouse.leftButton);
            Assert.IsTrue(_root.Input.Controller.HasCharge, "A click starts aiming.");
            yield return Click(_mouse.rightButton);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Assert.IsFalse(_root.Input.Controller.HasCharge, "Right click cancels.");
            Assert.AreEqual(energy, Energy(seat), "A cancelled aim costs nothing.");
            yield return Click(_mouse.leftButton);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Click(_mouse.leftButton);
            int seen = 0, framed = 0;
            for (float end = Time.realtimeSinceStartup + 10;
                Time.realtimeSinceStartup < end && (seen == 0 || _arena.Match.Projectiles.ActiveCount > 0);)
            {
                yield return null;
                foreach (ProjectileState projectile in _arena.Match.Projectiles.Read())
                {
                    seen++;
                    Vector3 view = camera.WorldToViewportPoint(new Vector3(projectile.Position.X, projectile.Position.Y));
                    if (view.x > 0 && view.x < 1 && view.y > 0 && view.y < 1) framed++;
                }
            }
            Assert.Greater(seen, 0, $"The second click fires a real projectile ({FeedbackText()}).");
            Assert.Less(Energy(seat), energy, "Firing spends Energy.");
            Assert.Greater(framed, seen / 2, $"The camera keeps the flying projectile on screen ({framed}/{seen} frames).");

            // Enter ends the action; Resolve runs and the other team gets the keyboard.
            Press(_keyboard.enterKey); yield return null; Release(_keyboard.enterKey);
            for (int i = 0; i < 120 && _arena.Match.ReadTurn().Phase != TurnPhase.Resolve; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(TurnPhase.Resolve, _arena.Match.ReadTurn().Phase, "Enter ends the action and starts Resolve.");
            for (int i = 0; i < 600 && _arena.Match.ReadTurn().Phase != TurnPhase.ActTogether; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreNotEqual(seat.Player.ActorId, _arena.Client.Controlled.Player.ActorId, "The keyboard moves to the other team.");

            // Escape opens the match menu; gameplay keys do nothing until it closes.
            Press(_keyboard.escapeKey); yield return null; Release(_keyboard.escapeKey);
            yield return null;
            Assert.IsTrue(_root.Hud.IsModal, "Escape opens the match menu.");
            LocalSeat next = _arena.Client.Controlled;
            energy = Energy(next);
            Press(_keyboard.dKey);
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            Release(_keyboard.dKey);
            Assert.AreEqual(energy, Energy(next), "The open menu blocks movement.");
        }

        [UnityTest]
        public IEnumerator BackpackAndCraftingKeysOpenOneWindowAndEscapeClosesItBeforeTheMenu()
        {
            yield return EnterArena();
            LocalSeat seat = _arena.Client.Controlled;
            yield return Tap(_keyboard.bKey);
            Assert.IsTrue(_root.Items.IsOpen, "B opens the Backpack.");
            Assert.AreEqual(ItemsPage.Backpack, _root.Items.Page);
            double energy = Energy(seat);
            Press(_keyboard.dKey);
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            Release(_keyboard.dKey);
            Assert.AreEqual(energy, Energy(seat), "The open window blocks movement.");
            yield return Tap(_keyboard.cKey);
            Assert.AreEqual(ItemsPage.Crafting, _root.Items.Page, "C changes the page.");
            yield return Tap(_keyboard.cKey);
            Assert.IsFalse(_root.Items.IsOpen, "The same key closes the window.");
            yield return Tap(_keyboard.cKey);
            yield return Tap(_keyboard.escapeKey);
            Assert.IsFalse(_root.Items.IsOpen, "Escape closes the window first.");
            Assert.IsFalse(_root.Hud.IsModal);
            yield return Tap(_keyboard.escapeKey);
            Assert.IsTrue(_root.Hud.IsModal, "The next Escape opens the match menu.");
            yield return Tap(_keyboard.bKey);
            Assert.IsFalse(_root.Items.IsOpen, "The match menu keeps the Backpack closed.");
        }

        private IEnumerator Tap(UnityEngine.InputSystem.Controls.KeyControl key)
        {
            Press(key); yield return null; Release(key); yield return null;
        }

        /// <summary>It is no starting weapon; a match hands it out as loot or craft.</summary>
        private void GiveScrapBomb(LocalSeat seat) => _arena.Match.Inventory.Restore(seat.Player.ActorId,
            new[] { FirstPlayableIds.Slingshot, FirstPlayableIds.ScrapBomb }, new MaterialStack[0]);

        [UnityTest]
        public IEnumerator EachWeaponFiresItsOwnProjectileBody()
        {
            yield return EnterArena();
            foreach (string weaponId in new[] { FirstPlayableIds.Slingshot, FirstPlayableIds.ScrapBomb })
            {
                LocalSeat seat = _arena.Client.Controlled;
                // A seat switch re-reads the real window focus, which an Editor in the background does not have.
                _root.Input.SendMessage("OnApplicationFocus", true);
                yield return MenuSteps.WaitUntil(() => _root.Input.Controller.CanAct);
                Assert.IsTrue(_root.Input.Controller.CanAct, "The active seat can act.");
                GiveScrapBomb(seat);
                yield return new WaitForFixedUpdate();
                _root.Input.Controller.SelectWeapon(weaponId);
                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
                Rigidbody2D goblin = seat.Goblin.GetComponent<Rigidbody2D>();
                yield return PointAt(goblin, new Vector2(goblin.position.x < 0 ? 2 : -2, 2));
                yield return Click(_mouse.leftButton);
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Click(_mouse.leftButton);
                yield return MenuSteps.WaitUntil(() => _arena.Match.Projectiles.ActiveCount > 0);

                Assert.AreEqual(1, _arena.Match.Projectiles.ActiveCount, $"{weaponId} fires ({FeedbackText()}).");
                ProjectileState state = null;
                foreach (ProjectileState projectile in _arena.Match.Projectiles.Read()) state = projectile;
                Assert.AreEqual(weaponId, state.WeaponId);
                ProjectileBody body = Object.FindFirstObjectByType<ProjectileBody>();
                Assert.AreEqual(state.ProjectileDefinitionId, body.ProjectileDefinitionId,
                    "The arena must draw the weapon's own body, not the Basic fallback.");

                Press(_keyboard.enterKey); yield return null; Release(_keyboard.enterKey);
                for (int i = 0; i < 900 && _arena.Client.Controlled == seat; i++) yield return new WaitForFixedUpdate();
                Assert.AreNotSame(seat, _arena.Client.Controlled, "The turn passes to the other team.");
            }
        }

        [UnityTest]
        public IEnumerator AScrapBombLeavesATrailExplodesAndShakesTheCameraUnlessTurnedOff()
        {
            yield return EnterArena();
            LocalSeat seat = _arena.Client.Controlled;
            _root.Input.SendMessage("OnApplicationFocus", true);
            yield return MenuSteps.WaitUntil(() => _root.Input.Controller.CanAct);
            GiveScrapBomb(seat);
            yield return new WaitForFixedUpdate();
            _root.Input.Controller.SelectWeapon(FirstPlayableIds.ScrapBomb);
            for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();
            Rigidbody2D goblin = seat.Goblin.GetComponent<Rigidbody2D>();
            // Almost straight up, so it lands beside the thrower and no wind carries it into the abyss.
            yield return PointAt(goblin, new Vector2(goblin.position.x < 0 ? 0.4f : -0.4f, 3));
            yield return Click(_mouse.leftButton);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Click(_mouse.leftButton);
            yield return MenuSteps.WaitUntil(() => _arena.Match.Projectiles.ActiveCount > 0);
            Assert.AreEqual(1, _arena.Match.Projectiles.ActiveCount, FeedbackText());

            int trail = 0;
            for (int i = 0; i < 900 && _arena.Match.Projectiles.ActiveCount > 0; i++)
            {
                trail = Mathf.Max(trail, _root.Feedback.ActiveCount);
                yield return null;
            }
            Assert.Greater(trail, 0, "The flying bomb leaves a trail.");
            yield return null;
            Assert.Greater(_root.Feedback.ActiveCount, 0, "The explosion is drawn.");
            yield return new WaitForSecondsRealtime(2);
            Assert.AreEqual(0, _root.Feedback.ActiveCount, "Every effect ends.");

            float on = 0;
            yield return ShakeAndMeasure(1, moved => on = moved);
            Assert.Greater(on, 0.2f, "An explosion moves the view.");
            float off = 0;
            yield return ShakeAndMeasure(0, moved => off = moved);
            Assert.Less(off, 0.01f, "Screen shake off in Options keeps the view still.");
        }

        private IEnumerator ShakeAndMeasure(float setting, System.Action<float> done)
        {
            float saved = GameSettings.Current.ScreenShakeIntensity;
            Transform view = Camera.main.transform;
            float moved = 0;
            try
            {
                GameSettings.Current.ScreenShakeIntensity = setting;
                Vector3 rest = view.position;
                _root.CameraRig.Shake(1);
                for (float start = Time.realtimeSinceStartup; Time.realtimeSinceStartup - start < 0.6f;)
                {
                    yield return null;
                    moved = Mathf.Max(moved, Vector2.Distance(rest, view.position));
                }
            }
            finally { GameSettings.Current.ScreenShakeIntensity = saved; }
            done(moved);
        }

        /// <summary>Puts the pointer at a world offset from the goblin, then lets the input read it.</summary>
        private IEnumerator PointAt(Rigidbody2D goblin, Vector2 offset)
        {
            Set(_mouse.position, (Vector2)Camera.main.WorldToScreenPoint(goblin.position + offset));
            yield return null;
            yield return null;
        }

        private IEnumerator Click(UnityEngine.InputSystem.Controls.ButtonControl button)
        {
            Press(button); yield return null; Release(button); yield return null;
        }

        private IEnumerator EnterArena()
        {
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            MenuSteps.StartOffline();
            yield return MenuSteps.WaitForScene("Arena_Desert");
            yield return null;
            _arena = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(_arena?.Match, "START LOCAL must build the local match.");
            _root = _arena.Client.Root;
            _root.Input.SendMessage("OnApplicationFocus", true);
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate(); // Let the spawned goblins land.
        }

        private string FeedbackText()
        {
            foreach (var text in _root.Hud.GetComponentsInChildren<Text>(true)) if (text.name == "ActionFeedback") return text.text;
            return "?";
        }

        private double Energy(LocalSeat seat) => _arena.Match.Energy.Read(seat.Player.ActorId).CurrentEnergy.Value;

        private string SelectedItem(LocalSeat seat) => _root.Input.Controller.View?.OwnWeaponSelection?.SelectedWeaponId;

        private Button FindButton(string name)
        {
            foreach (var button in _root.Hud.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            Assert.Fail("Missing HUD button " + name); return null;
        }
    }
}
#endif
