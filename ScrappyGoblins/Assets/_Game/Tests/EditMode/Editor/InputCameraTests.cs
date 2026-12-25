using System;
using System.Collections.Generic;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Presentation;
using ScrappyGoblins.Presentation.Camera;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Shared;
using Unity.Cinemachine;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.EditMode.UI001
{
    public sealed class InputCameraTests
    {
        private FirstPlayableGameData _data;
        private Ports _ports;
        private PresentationContext Context => new PresentationContext(_ports, _ports, _ports);
        [SetUp] public void SetUp() { _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.TwoVsTwo); _ports = new Ports(); }
        private GameplayInputController Open(ClientInputIdentity identity = null, int playerId = 1)
        {
            var controller = new GameplayInputController(Context, _data, identity ?? new ClientInputIdentity("match", 7, 1), playerId);
            controller.SetBlocked(false);
            return controller;
        }

        [Test]
        public void MovementAndJumpEmitIntentWithoutChangingHealthOrEnergy()
        {
            using (var c = Open())
            {
                c.Tick(0, 1);
                c.Jump();
                Assert.AreEqual(1, _ports.Moves.Count);
                Assert.AreEqual(1, _ports.Moves[0].Axis);
                Assert.IsInstanceOf<JumpCommand>(_ports.Commands[0]);
                Assert.AreEqual(0, c.View.PermittedEnergy[0].CurrentEnergy.Value);
                Assert.AreEqual(120, c.View.VisibleCharacters[0].CurrentHealth);
            }
        }

        [Test]
        public void UiBlockingStopsMovementAndCancelsChargeWithoutFiring()
        {
            using (var c = Open())
            {
                c.Tick(0, 1);
                c.StartCharge();
                c.SetBlocked(true);
                c.ReleaseFire();
                Assert.AreEqual(0, _ports.Moves[_ports.Moves.Count - 1].Axis);
                Assert.AreEqual(1, _ports.Commands.FindAll(x => x is CancelChargeCommand).Count);
                Assert.AreEqual(0, _ports.Commands.FindAll(x => x is FireCommand).Count);
            }
        }

        [Test]
        public void PhaseTransitionDoesNotSendCancelOrFireAtTheAuthorityDeadline()
        {
            using (var c = Open())
            {
                c.StartCharge();
                _ports.Phase = TurnPhase.Resolve;
                _ports.Notify();
                c.ReleaseFire();
                Assert.IsFalse(c.HasCharge);
                Assert.AreEqual(1, _ports.Commands.Count);
                Assert.IsInstanceOf<StartChargeCommand>(_ports.Commands[0]);
            }
        }

        [Test]
        public void ReleaseBeforeStartAcknowledgementUsesOneChargeAndOneFire()
        {
            _ports.Immediate = false;
            using (var c = Open())
            {
                c.Tick(0, 0);
                c.StartCharge();
                c.Tick(0.5, 0);
                c.ReleaseFire();
                Assert.AreEqual(1, _ports.Commands.Count);
                _ports.Reply(_ports.Commands[0]);
                Assert.AreEqual(2, _ports.Commands.Count);
                var start = (StartChargeCommand)_ports.Commands[0];
                var fire = (FireCommand)_ports.Commands[1];
                Assert.AreEqual(start.ChargeId, fire.ChargeId);
                Assert.AreEqual(0.5f, fire.Power01, 0.001f);
                Assert.AreNotEqual(start.RequestId, fire.RequestId);
                c.ReleaseFire();
                Assert.AreEqual(2, _ports.Commands.Count);
            }
        }

        [Test]
        public void UiCancellationWhileStartIsPendingWaitsForAcknowledgement()
        {
            _ports.Immediate = false;
            using (var c = Open())
            {
                c.StartCharge();
                c.SetBlocked(true);
                _ports.Reply(_ports.Commands[0]);
                Assert.AreEqual(2, _ports.Commands.Count);
                Assert.IsInstanceOf<CancelChargeCommand>(_ports.Commands[1]);
            }
        }

        [Test]
        public void UnansweredEndTurnRetriesTheSameRequestEvenWhileInputIsBlocked()
        {
            _ports.Immediate = false;
            using (var c = Open())
            {
                c.EndTurn();
                var original = _ports.Commands[0];
                Assert.IsFalse(c.CanAct);
                c.SetBlocked(true);
                c.Tick(0.9, 0);
                Assert.AreEqual(1, _ports.Commands.Count);
                _ports.NotSent = true;
                c.Tick(1, 0);
                Assert.AreSame(original, _ports.Commands[1]);
                _ports.NotSent = false;
                _ports.Immediate = true;
                c.Tick(2, 0);
                Assert.AreSame(original, _ports.Commands[2]);
                c.SetBlocked(false);
                Assert.IsFalse(c.CanAct, "The recovered Accepted result completes this player only.");
                c.Tick(3, 0);
                Assert.AreEqual(3, _ports.Commands.Count);
            }
        }

        [Test]
        public void UnansweredChargeStartRetriesWithoutChangingTheChargeOrReleasedPower()
        {
            _ports.Immediate = false;
            using (var c = Open())
            {
                c.StartCharge();
                var start = (StartChargeCommand)_ports.Commands[0];
                c.Tick(0.5, 0);
                c.ReleaseFire();
                _ports.Immediate = true;
                c.Tick(1, 0);
                Assert.AreEqual(3, _ports.Commands.Count);
                Assert.AreSame(start, _ports.Commands[1]);
                var fire = (FireCommand)_ports.Commands[2];
                Assert.AreEqual(start.ChargeId, fire.ChargeId);
                Assert.AreEqual(0.5f, fire.Power01, 0.001f);
                Assert.AreEqual(start.RequestId + 1, fire.RequestId);
                Assert.IsFalse(c.HasCharge);
            }
        }

        [Test]
        public void TurnChangeFreesPendingBudgetAndIgnoresOldEndTurnResults()
        {
            _ports.Immediate = false;
            using (var c = Open())
            {
                for (int i = 0; i < 30; i++) c.Jump();
                c.Jump();
                Assert.AreEqual(30, _ports.Commands.Count);
                c.EndTurn();
                var oldEnd = _ports.Commands[30];
                _ports.TurnId = 2;
                _ports.Notify();
                _ports.Reply(oldEnd);
                Assert.IsTrue(c.CanAct);
                c.Jump();
                Assert.AreEqual(32, _ports.Commands.Count);
                Assert.AreEqual(2, _ports.Commands[31].TurnId);
                _ports.Immediate = true;
                c.Tick(1, 0);
                Assert.AreSame(_ports.Commands[31], _ports.Commands[32], "Never replay retired-turn commands.");
            }
        }

        [Test]
        public void RecoveryIsRateLimitedAndStopsOutsideTheActionWindowOrAfterControlChanges()
        {
            _ports.Immediate = false;
            var identity = new ClientInputIdentity("match", 7, 1);
            using (var c = Open(identity))
            {
                c.Jump(); c.Jump();
                c.Tick(1, 0);
                c.Tick(1.01, 0);
                Assert.AreEqual(3, _ports.Commands.Count);
                c.Tick(1.25, 0);
                Assert.AreEqual(4, _ports.Commands.Count);
                _ports.Phase = TurnPhase.Resolve; _ports.Notify();
                c.Tick(3, 0);
                Assert.AreEqual(4, _ports.Commands.Count);
                _ports.Phase = TurnPhase.ActTogether; _ports.Notify();
                identity.UpdateControlRevision(2);
                c.Tick(4, 0);
                Assert.AreEqual(4, _ports.Commands.Count);
            }
        }

        [Test]
        public void EndTurnAtZeroEnergyDoesNotCompleteTheTeammatesInput()
        {
            using (var first = Open())
            using (var teammate = Open(new ClientInputIdentity("match", 8, 1), 2))
            {
                first.EndTurn();
                Assert.IsFalse(first.CanAct);
                Assert.IsTrue(teammate.CanAct);
                Assert.AreEqual(0, first.View.PermittedEnergy[0].CurrentEnergy.Value);
            }
        }

        [TestCase(false, false, TeamId.TeamA)]
        [TestCase(true, true, TeamId.TeamA)]
        [TestCase(true, false, TeamId.TeamB)]
        public void UnreadyFinishedOrInactiveActorsCannotSendGameplay(bool ready, bool finished, TeamId active)
        {
            _ports.Ready = ready; _ports.Finished = finished; _ports.ActiveTeam = active;
            using (var c = Open())
            {
                c.Jump(); c.EndTurn(); c.StartCharge(); c.Tick(1, 1);
                Assert.AreEqual(0, _ports.Commands.Count);
                Assert.AreEqual(0, _ports.Moves.Count);
            }
        }

        [Test]
        public void RequestIdentitySurvivesRebindAndNeverWraps()
        {
            var identity = new ClientInputIdentity("match", 7, 1, 10, 20);
            using (var c = Open(identity)) c.Jump();
            using (var c = Open(identity)) c.Jump();
            Assert.AreEqual(11, _ports.Commands[0].RequestId);
            Assert.AreEqual(12, _ports.Commands[1].RequestId);
            var exhausted = new ClientInputIdentity("match", 7, 1, uint.MaxValue);
            Assert.Throws<OverflowException>(() => exhausted.NextRequestId());
            using (var c = Open(identity))
            {
                identity.UpdateControlRevision(2);
                c.Jump();
                Assert.AreEqual(2, _ports.Commands.Count);
            }
        }

        [Test]
        public void TheGoblinFacesThePointerEvenWhileWalkingTheOtherWay()
        {
            using (var c = Open())
            {
                c.PointAt(-1, 1, Facing.Right); // up and behind: world 135°
                c.Tick(0, 1);
                Assert.AreEqual(Facing.Left, c.AimFacing);
                Assert.AreEqual((1f, Facing.Left), (_ports.Moves[0].Axis, _ports.Moves[0].Facing),
                    "walking right while pointing left");
                Assert.AreEqual(45, c.AimDegrees, 1e-3);
                Assert.AreEqual(135, c.AimWorldDegrees, 1e-3);

                c.Tick(0.1, 0);
                c.PointAt(1, 1, Facing.Left);
                c.Tick(0.2, 0);
                Assert.AreEqual((0f, Facing.Right), (_ports.Moves[_ports.Moves.Count - 1].Axis,
                    _ports.Moves[_ports.Moves.Count - 1].Facing), "standing still, it turns with the pointer");
                int sent = _ports.Moves.Count;
                c.Tick(0.3, 0);
                Assert.AreEqual(sent, _ports.Moves.Count, "nothing more to send while nothing changes");

                c.PressPrimary();
                Assert.AreEqual(Facing.Right, ((StartChargeCommand)_ports.Commands[0]).Facing);
            }
        }

        [Test]
        public void NumberKeysSelectTheOwnedItemInThatPlace()
        {
            using (var c = Open())
            {
                c.SelectSlot(0);
                Assert.IsEmpty(_ports.Commands, "the first item is already selected");
                c.SelectSlot(2);
                Assert.AreEqual(FirstPlayableIds.Shovel, ((SelectWeaponCommand)_ports.Commands[0]).WeaponId,
                    "slingshot, scrap bomb, shovel: the HUD order");
                c.SelectSlot(8);
                Assert.AreEqual(1, _ports.Commands.Count, "an empty place selects nothing");
            }
        }

        [Test]
        public void SecondPressFiresAndRightClickCancelsInstead()
        {
            using (var c = Open())
            {
                c.PointAt(1, 1, Facing.Right);
                c.Tick(0, 0);
                c.PressPrimary();
                Assert.IsTrue(c.HasCharge);
                c.Tick(0.5, 0);
                c.PressPrimary();
                var fire = (FireCommand)_ports.Commands[1];
                Assert.AreEqual(45, fire.AimDegrees, 1e-3);
                Assert.AreEqual(Facing.Right, fire.Facing);
                Assert.IsFalse(c.HasCharge);
            }
            _ports.Commands.Clear();
            using (var c = Open())
            {
                c.PressPrimary();
                c.CancelCharge();
                Assert.IsInstanceOf<StartChargeCommand>(_ports.Commands[0]);
                Assert.IsInstanceOf<CancelChargeCommand>(_ports.Commands[1]);
                Assert.AreEqual(2, _ports.Commands.Count, "Cancelling never fires.");
            }
        }

        [Test]
        public void LockedAimIgnoresThePointerUntilUnlocked()
        {
            using (var c = Open())
            {
                c.PointAt(1, 1, Facing.Right);
                c.Tick(0, 0);
                c.ToggleAimLock();
                c.PointAt(1, -1, Facing.Right);
                c.Tick(0.1, 0);
                Assert.AreEqual(45, c.AimDegrees, 1e-3);
                c.PressPrimary();
                Assert.AreEqual(45, ((StartChargeCommand)_ports.Commands[0]).AimDegrees, 1e-3, "A locked aim still fires.");
                c.ToggleAimLock();
                c.PointAt(1, -1, Facing.Right);
                c.Tick(0.2, 0);
                Assert.AreEqual(-45, c.AimDegrees, 1e-3);
            }
        }

        [Test]
        public void TheShovelDigsForAsLongAsTheButtonIsHeld()
        {
            _ports.Weapon = FirstPlayableIds.Shovel;
            using (var c = Open())
            {
                c.PointAt(1, -1, Facing.Right);
                c.Tick(0, 0);
                c.PressPrimary();
                var start = (StartChargeCommand)_ports.Commands[0];
                Assert.AreEqual((FirstPlayableIds.Shovel, -45f), (start.WeaponId, start.AimDegrees));
                Assert.AreEqual(0, c.PreviewPower01, "a held item has no power");
                c.Tick(1, 0);
                c.PressPrimary();
                Assert.AreEqual(1, _ports.Commands.Count, "another press does not fire a hold");
                c.ReleasePrimary();
                Assert.IsInstanceOf<CancelChargeCommand>(_ports.Commands[1], "letting go ends the hold");
                Assert.IsFalse(c.HasCharge);
            }
        }

#if !UNITY_SERVER
        [Test]
        public void CameraKeepsManualZoomDuringFlightAndFreeLookStaysWhereItWasDragged()
        {
            var output = new GameObject("Output", typeof(Camera));
            var host = new GameObject("Rig", typeof(GameplayCameraRig));
            var rig = host.GetComponent<GameplayCameraRig>();
            try
            {
                output.GetComponent<Camera>().aspect = 1;
                rig.Bind(output.GetComponent<Camera>(), new Rect(-30, -20, 60, 40));
                rig.SetFollowPosition(new Vector2(2, 0));
                rig.SetResolvePositions(true, new[] { new Vector2(8, 0) });
                Assert.AreEqual(rig.ManualSize, rig.VirtualCamera.Lens.OrthographicSize, "A single shot must not force a close-up.");
                Assert.AreEqual(new Vector2(8, 0), rig.FocusPosition);
                rig.PanPixels(new Vector2(1, 0));
                Vector2 dragged = rig.FocusPosition;
                rig.SetFollowPosition(new Vector2(4, 0));
                rig.SetResolvePositions(true, new[] { new Vector2(10, 0) });
                Assert.IsTrue(rig.IsFreeLook); Assert.AreEqual(dragged, rig.FocusPosition);
                rig.ResetFollow();
                Assert.AreEqual(new Vector2(4, 0), rig.FocusPosition);
            }
            finally { Object.DestroyImmediate(host); Object.DestroyImmediate(output); }
        }

        [Test]
        public void OverviewFitsTheArenaInANarrowGameViewWithoutLosingThePlayersZoom()
        {
            var output = new GameObject("Output", typeof(Camera));
            var host = new GameObject("Rig", typeof(GameplayCameraRig));
            var rig = host.GetComponent<GameplayCameraRig>();
            try
            {
                var camera = output.GetComponent<Camera>(); camera.aspect = 0.5f;
                rig.Bind(camera, new Rect(-16, -9, 32, 18));
                rig.SetFollowPosition(new Vector2(2, 0));
                rig.ShowOverview();
                float size = rig.VirtualCamera.Lens.OrthographicSize;
                Assert.GreaterOrEqual(size * 2 * camera.aspect, 32);
                Assert.GreaterOrEqual(size * 2, 18);
                Assert.AreEqual(Vector2.zero, rig.FocusPosition);
                rig.ResetFollow();
                Assert.AreEqual(rig.ManualSize, rig.VirtualCamera.Lens.OrthographicSize);
                Assert.AreEqual(new Vector2(2, 0), rig.FocusPosition);
                rig.ShowOverview(); rig.ZoomStep(-1);
                camera.aspect = 2;
                rig.UpdateFraming();
                Assert.LessOrEqual(rig.VirtualCamera.Lens.OrthographicSize, 14,
                    "A wider Game View must refresh the manual zoom limit.");
            }
            finally { Object.DestroyImmediate(host); Object.DestroyImmediate(output); }
        }

        [Test]
        public void InputCameraTracksProjectilesDuringActAndIgnoresHiddenActorMovement()
        {
            var output = new GameObject("Output", typeof(Camera));
            ClientPresentationRoot root = null;
            using (var composition = MatchComposition.CreateOnlineClient(_ports, _ports, _ports))
            {
                try
                {
                    output.GetComponent<Camera>().aspect = 1;
                    root = ClientPresentationRoot.Install(composition, _data, new ClientInputIdentity("match", 7, 1),
                        1, output.GetComponent<Camera>(), new Rect(-30, -20, 60, 40));
                    _ports.Projectiles.Add(new ProjectileState(2, 8, FirstPlayableIds.Slingshot, "slingshot",
                        new Vector2Data(-20, 1), new Vector2Data(1, 0), null));
                    root.Input.ProcessFrame(0, .02f);
                    Assert.AreEqual(new Vector2(2, 3), root.CameraRig.FocusPosition,
                        "A teammate's shot must not take over this player's camera during Act.");
                    _ports.Projectiles.Add(new ProjectileState(1, 7, FirstPlayableIds.Slingshot, "slingshot",
                        new Vector2Data(10, 1), new Vector2Data(1, 0), null));
                    root.Input.ProcessFrame(0, .02f);
                    Assert.AreEqual(new Vector2(10, 1), root.CameraRig.FocusPosition);
                    _ports.Phase = TurnPhase.Resolve; _ports.Notify(); root.Input.ProcessFrame(.02, .02f);
                    Assert.AreEqual(new Vector2(-5, 2), root.CameraRig.FocusPosition,
                        "Resolve frames every permitted projectile together with the acting team.");
                    root.CameraRig.SetFollowPosition(Vector2.zero); // Drops the short hold on the last impact.
                    _ports.Projectiles.Clear(); _ports.Phase = TurnPhase.Resolve; _ports.IncludeHiddenActor = true;
                    _ports.Notify(); root.Input.ProcessFrame(.02, .02f);
                    Assert.AreEqual(new Vector2(2, 3), root.CameraRig.FocusPosition, "Hidden movement must not drive framing.");
                }
                finally { if (root != null) Object.DestroyImmediate(root.gameObject); Object.DestroyImmediate(output); }
            }
        }

        [Test]
        public void TheEnemyTurnIsFollowedUnlessTheWholeMapIsOpen()
        {
            var output = new GameObject("Output", typeof(Camera));
            ClientPresentationRoot root = null;
            using (var composition = MatchComposition.CreateOnlineClient(_ports, _ports, _ports))
            {
                try
                {
                    output.GetComponent<Camera>().aspect = 1;
                    root = ClientPresentationRoot.Install(composition, _data, new ClientInputIdentity("match", 7, 1),
                        1, output.GetComponent<Camera>(), new Rect(-30, -20, 60, 40));
                    _ports.Enemy = true; _ports.Finished = true; _ports.ActiveTeam = TeamId.TeamB; _ports.TurnId = 2;
                    _ports.Notify(); root.Input.ProcessFrame(0, .02f);
                    Assert.AreEqual(new Vector2(12, 4), root.CameraRig.FocusPosition);

                    root.CameraRig.ToggleOverview();
                    _ports.TurnId = 3; _ports.Notify(); root.Input.ProcessFrame(0, .02f);
                    Assert.IsTrue(root.CameraRig.IsOverview); Assert.AreEqual(Vector2.zero, root.CameraRig.FocusPosition);
                    root.CameraRig.ToggleOverview();
                    Assert.AreEqual(new Vector2(12, 4), root.CameraRig.FocusPosition);

                    _ports.Finished = false; _ports.ActiveTeam = TeamId.TeamA; _ports.TurnId = 4;
                    _ports.Notify(); root.Input.ProcessFrame(0, .02f);
                    Assert.AreEqual(new Vector2(2, 3), root.CameraRig.FocusPosition);
                }
                finally { if (root != null) Object.DestroyImmediate(root.gameObject); Object.DestroyImmediate(output); }
            }
        }

        [Test]
        public void TheEnemyTurnKeepsTheirTeamAndEveryShotInViewUntilThePlayerLooksAround()
        {
            var output = new GameObject("Output", typeof(Camera));
            ClientPresentationRoot root = null;
            using (var composition = MatchComposition.CreateOnlineClient(_ports, _ports, _ports))
            {
                try
                {
                    output.GetComponent<Camera>().aspect = 1;
                    root = ClientPresentationRoot.Install(composition, _data, new ClientInputIdentity("match", 7, 1),
                        1, output.GetComponent<Camera>(), new Rect(-30, -20, 60, 40));
                    GameplayCameraRig rig = root.CameraRig;
                    float zoom = rig.ManualSize;
                    _ports.Enemy = true; _ports.ActiveTeam = TeamId.TeamB; _ports.TurnId = 2;
                    _ports.Projectiles.Add(new ProjectileState(1, 7, FirstPlayableIds.Slingshot, "slingshot",
                        new Vector2Data(-20, 1), new Vector2Data(1, 0), null));
                    _ports.Projectiles.Add(new ProjectileState(2, 8, FirstPlayableIds.Slingshot, "slingshot",
                        new Vector2Data(0, 75), new Vector2Data(1, 0), null));
                    _ports.Notify(); root.Input.ProcessFrame(0, .02f);
                    AssertInView(rig, new Vector2(12, 4), new Vector2(-20, 1), new Vector2(0, 75));

                    float shown = rig.VirtualCamera.Lens.OrthographicSize;
                    _ports.Projectiles.Clear(); root.Input.ProcessFrame(0, .02f);
                    Assert.AreEqual(shown, rig.VirtualCamera.Lens.OrthographicSize, "The view stays on the last impact for a moment.");

                    rig.PanPixels(new Vector2(1, 0));
                    Assert.IsTrue(rig.IsFreeLook);
                    Assert.Greater(rig.ManualSize, zoom, "Dragging starts from the wide view.");
                    rig.ResetFollow();
                    Assert.AreEqual(zoom, rig.ManualSize, "The player's own zoom comes back.");
                }
                finally { if (root != null) Object.DestroyImmediate(root.gameObject); Object.DestroyImmediate(output); }
            }
        }

        private static void AssertInView(GameplayCameraRig rig, params Vector2[] points)
        {
            float half = rig.VirtualCamera.Lens.OrthographicSize; // The test camera is square.
            foreach (Vector2 p in points)
            {
                Assert.LessOrEqual(Mathf.Abs(p.x - rig.FocusPosition.x), half, $"{p} is out of view sideways.");
                Assert.LessOrEqual(Mathf.Abs(p.y - rig.FocusPosition.y), half, $"{p} is out of view vertically.");
            }
        }

        [Test]
        public void CinemachineFollowPanZoomAndResolveStayInsideTheLocalViewBounds()
        {
            var cameraObject = new GameObject("OutputCamera", typeof(Camera));
            var rigObject = new GameObject("Rig", typeof(GameplayCameraRig));
            var camera = cameraObject.GetComponent<Camera>();
            var rig = rigObject.GetComponent<GameplayCameraRig>();
            try
            {
                camera.aspect = 1;
                rig.Bind(camera, new Rect(-30, -20, 60, 40));
                rig.SetFollowPosition(new Vector2(2, 3)); rig.UpdateFraming();
                Assert.AreEqual(new Vector2(2, 3), rig.FocusPosition);
                Assert.IsNotNull(camera.GetComponent<CinemachineBrain>());
                rig.Zoom(100000); Assert.AreEqual(3, rig.VirtualCamera.Lens.OrthographicSize);
                rig.PanPixels(new Vector2(100000, 100000));
                Assert.That(rig.FocusPosition.x, Is.InRange(-32, 32), "The view may pass the arena edge by 5 units.");
                rig.SetResolvePositions(true, new[] { new Vector2(-10, 0), new Vector2(10, 0) });
                Assert.AreEqual(11, rig.VirtualCamera.Lens.OrthographicSize);
                Assert.AreEqual(Vector2.zero, rig.FocusPosition);
                rig.Release(); rig.Bind(camera, new Rect(-30, -20, 60, 40));
                Assert.AreEqual(1, cameraObject.GetComponents<CinemachineBrain>().Length);
            }
            finally { Object.DestroyImmediate(rigObject); Object.DestroyImmediate(cameraObject); }
        }
#endif

        [Test]
        public void DedicatedServerNeverCreatesTheClientPrefab()
        {
            var authority = new AuthorityServices("match", new GameplayContext("match", _ports, _ports),
                _ports, _ports, _ports, _ports);
            using (var composition = MatchComposition.CreateDedicatedServer(authority))
                Assert.IsNull(ClientPresentationRoot.Install(composition, _data,
                    new ClientInputIdentity("match", 7, 1), 1, null, new Rect(-20, -10, 40, 20)));
        }

#if !UNITY_SERVER
        [Test]
        public void ClientPrefabInstallsSharedPortsAndFollowsThePermittedReplicaPosition()
        {
            var cameraObject = new GameObject("ClientOutput", typeof(Camera));
            ClientPresentationRoot root = null;
            using (var composition = MatchComposition.CreateOnlineClient(_ports, _ports, _ports))
            {
                try
                {
                    cameraObject.GetComponent<Camera>().aspect = 1;
                    root = ClientPresentationRoot.Install(composition, _data,
                        new ClientInputIdentity("match", 7, 1), 1, cameraObject.GetComponent<Camera>(),
                        new Rect(-30, -20, 60, 40));
                    Assert.IsNotNull(root.Input.Controller);
                    root.Input.ProcessFrame(0, 0.02f);
                    root.CameraRig.UpdateFraming();
                    Assert.AreEqual(new Vector2(2, 3), root.CameraRig.FocusPosition);
                    Assert.Throws<InvalidOperationException>(() => ClientPresentationRoot.Install(composition, _data,
                        new ClientInputIdentity("match", 7, 1), 1, cameraObject.GetComponent<Camera>(),
                        new Rect(-30, -20, 60, 40)), "Only one gameplay reader may bind the local output.");
                    root.Release();
                    Object.DestroyImmediate(root.gameObject);
                    root = ClientPresentationRoot.Install(composition, _data,
                        new ClientInputIdentity("match", 7, 1), 1, cameraObject.GetComponent<Camera>(),
                        new Rect(-30, -20, 60, 40));
                    Assert.IsNotNull(root.Input.Controller);
                }
                finally
                {
                    if (root != null) Object.DestroyImmediate(root.gameObject);
                    Object.DestroyImmediate(cameraObject);
                }
            }
        }
#endif

        private sealed class Ports : IActionRequestSender, IGameStateReader, IGameplayEventSource,
            IActionDispatcher, IActionAuthorization, IMatchService, ISimulationClock
        {
            public readonly List<GameplayCommand> Commands = new List<GameplayCommand>();
            public readonly List<MoveInput> Moves = new List<MoveInput>();
            public readonly List<ProjectileState> Projectiles = new List<ProjectileState>();
            public bool IncludeHiddenActor;
            /// <summary>Actor 8 plays for the other team.</summary>
            public bool Enemy;
            public bool Immediate = true;
            public bool NotSent;
            public bool Ready = true;
            public bool Finished;
            public uint TurnId = 1;
            public TeamId ActiveTeam = TeamId.TeamA;
            public TurnPhase Phase = TurnPhase.ActTogether;
            public string Weapon = FirstPlayableIds.Slingshot;
            public long NowMs => 0;
            public event Action<CommandResult> ResultReceived;
            public event Action StateChanged;
            public event Action<ConfirmedGameplayEvent> EventReceived { add { } remove { } }
            public void Notify() => StateChanged?.Invoke();
            public void Reply(GameplayCommand command) => ResultReceived?.Invoke(new CommandResult(command.MatchId,
                command.ActorId, command.RequestId, ActionStatus.Accepted, null, 1));
            public SubmissionReceipt Submit(GameplayCommand command)
            {
                Commands.Add(command); if (Immediate && !NotSent) Reply(command);
                return new SubmissionReceipt(command.RequestId, NotSent ? SubmissionStatus.NotSent : SubmissionStatus.Queued);
            }
            public bool TrySubmitMoveInput(MoveInput input) { Moves.Add(input); return true; }
            public bool TrySubmitChargeAim(ChargeAimInput input) => true;
            public OperationResult<MatchReadModel> ReadHud()
            {
                var players = new[] { new PlayerState(1, null, TeamId.TeamA, 7), new PlayerState(2, null, Enemy ? TeamId.TeamB : TeamId.TeamA, 8) };
                var chars = new[] { new CharacterState(7, FirstPlayableIds.Bruiser, 120, 120, 120, CharacterStatus.Alive),
                    new CharacterState(8, FirstPlayableIds.Tinkerer, 100, 100, 100, CharacterStatus.Alive) };
                var turn = new TurnState(TurnId, 1, ActiveTeam, Phase, 1000, 1000,
                    new[] { new ActorActionState(7, Finished ? ActorActionStatus.Finished : ActorActionStatus.Acting),
                        new ActorActionState(8, ActorActionStatus.Acting) });
                return OperationResult<MatchReadModel>.Success(new MatchReadModel(1, 1, Ready,
                    new MatchState("match", GameMode.OfflinePractice, MatchFormat.TwoVsTwo, "arena", MatchStatus.Running),
                    turn, players, chars, new[] { new EnergyState(7, new EnergyAmount(0), new EnergyAmount(100), 1) },
                    null, new WeaponSelectionState(7, Weapon, 0), null,
                    new WindState(1, new Vector2Data(0, 0)), null, null));
            }
            public OperationResult<GameStateSnapshot> Read()
            {
                var v = ReadHud().Value;
                var movement = new List<MovementState> { new MovementState(7, new Vector2Data(2, 3), new Vector2Data(0, 0), true, Facing.Right) };
                if (Enemy) movement.Add(new MovementState(8, new Vector2Data(12, 4), new Vector2Data(0, 0), true, Facing.Left));
                if (IncludeHiddenActor) movement.Add(new MovementState(999, new Vector2Data(25, 15), new Vector2Data(0, 0), true, Facing.Right));
                return OperationResult<GameStateSnapshot>.Success(new GameStateSnapshot(v.Match, v.Turn, v.Players,
                    v.VisibleCharacters, movement, v.PermittedEnergy, null, Projectiles, null, v.Wind, null, null));
            }
            public OperationResult<CommandResult> Dispatch(CommandContext caller, GameplayCommand command)
                => OperationResult<CommandResult>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<uint> SubmitMoveInput(CommandContext caller, MoveInput input)
                => OperationResult<uint>.Success(input.InputSequence);
            public OperationResult<uint> SubmitChargeAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<uint>.Success(input.InputSequence);
            public OperationResult<MovementState> StopMoveInput(AuthorityContext authority, ulong actorId)
                => OperationResult<MovementState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> Check(CommandContext caller, GameplayCommand command)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckMove(CommandContext caller, MoveInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<TurnState> CheckAim(CommandContext caller, ChargeAimInput input)
                => OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);
            public bool MayAct(ulong actorId) => false;
            public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
                => OperationResult<MatchState>.Rejected(ActionError.ActionNotAllowed);
            public OperationResult<MatchResult> Finish(AuthorityContext authority)
                => OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
        }
    }
}
