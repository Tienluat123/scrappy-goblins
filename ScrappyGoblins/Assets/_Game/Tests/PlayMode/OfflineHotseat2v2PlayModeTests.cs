#if UNITY_EDITOR && !UNITY_SERVER
using System.Collections;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap;
using ScrappyGoblins.Bootstrap.UI;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ScrappyGoblins.Tests.PlayMode.INT001
{
    /// <summary>
    /// INT-001: Offline Practice 2v2 on one screen. Teammates take the keyboard in seat order; EndTurn stops only
    /// that goblin and passes the keyboard on (DES-003 4.1.3), and each goblin pays its own Energy.
    /// </summary>
    public sealed class OfflineHotseat2v2PlayModeTests
    {
        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            foreach (var flow in Object.FindObjectsByType<ClientMenuFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            foreach (var session in Object.FindObjectsByType<MatchSessionManager>(FindObjectsSortMode.None)) Object.Destroy(session.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TeammatesShareTheKeyboardAndEachPaysTheirOwnEnergy()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/_Game/Scenes/Menus/MainMenu.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            FindButton(Object.FindFirstObjectByType<MainMenuView>().gameObject, "PracticeButton2v2").onClick.Invoke();
            for (int i = 0; i < 180 && SceneManager.GetActiveScene().name != "Arena_Prototype"; i++) yield return null;
            yield return null;
            var installer = Object.FindFirstObjectByType<OfflineArenaInstaller>();
            Assert.IsNotNull(installer?.Match, "LOCAL 2V2 must build the local match.");
            LocalHotseatMatch match = installer.Match;
            HotseatClient client = installer.Client;
            ClientPresentationRoot root = client.Root;
            Assert.AreEqual(MatchFormat.TwoVsTwo, MatchSessionManager.Instance.LocalAssignment.Format);
            Assert.AreEqual(4, match.Seats.Count, "One goblin per seat in a 2v2.");
            Assert.AreEqual(2, CountTeam(match, TeamId.TeamA));
            Assert.AreEqual(2, CountTeam(match, TeamId.TeamB));
            for (int i = 0; i < 60; i++) yield return new WaitForFixedUpdate(); // Let the spawned goblins land.

            TeamId team = match.ReadTurn().ActiveTeam;
            uint turn = match.ReadTurn().TurnId;
            LocalSeat first = client.Controlled;
            Assert.AreSame(FirstSeat(match, team), first, "The active team's first seat starts with the keyboard.");
            LocalSeat mate = Teammate(match, first);

            double mateEnergy = Energy(match, mate);
            yield return AssertDigPays(match, first);
            Assert.AreEqual(mateEnergy, Energy(match, mate), "A goblin's action does not spend its teammate's Energy.");

            root.Hud.EndTurnButton.onClick.Invoke();
            for (int i = 0; i < 60 && client.Controlled == first; i++) yield return null;
            Assert.AreSame(mate, client.Controlled, "EndTurn passes the keyboard to the teammate.");
            Assert.AreEqual(turn, match.ReadTurn().TurnId, "Only that goblin stops; the team's turn goes on.");
            Assert.AreEqual(ActorActionStatus.Finished, StatusOf(match, first.Player.ActorId));
            Assert.AreSame(root, client.Root, "The hand-off keeps the same client root.");
            Assert.IsTrue(root.Input.Controller.CanRequestAction, "The teammate can act.");
            yield return AssertDigPays(match, mate);

            root.Hud.EndTurnButton.onClick.Invoke();
            for (int i = 0; i < 600 && match.ReadTurn().TurnId == turn; i++) yield return new WaitForFixedUpdate();
            yield return null; // The seat swap lands on the frame after the turn starts.
            yield return null;
            Assert.AreEqual(turn + 1, match.ReadTurn().TurnId, "The last teammate's EndTurn ends the team's turn.");
            TeamId other = match.ReadTurn().ActiveTeam;
            Assert.AreNotEqual(team, other);
            LocalSeat lead = client.Controlled;
            Assert.AreSame(FirstSeat(match, other), lead, "The other team starts at its first seat.");

            // A goblin that falls during its team's turn is skipped: the surviving teammate takes the keyboard.
            var body = lead.Goblin.GetComponent<Rigidbody2D>();
            body.position = new Vector2(body.position.x < 0 ? -15.5f : 15.5f, -8.8f);
            body.linearVelocity = new Vector2(0, -5);
            LocalSeat survivor = Teammate(match, lead);
            for (int i = 0; i < 300 && client.Controlled != survivor; i++) yield return new WaitForFixedUpdate();
            yield return null;
            Assert.AreEqual(ActorActionStatus.Eliminated, StatusOf(match, lead.Player.ActorId));
            Assert.AreSame(survivor, client.Controlled, "The surviving teammate takes the keyboard.");
            Assert.AreEqual(MatchStatus.Running, match.Status, "One goblin left keeps its team in the match.");
            Assert.IsTrue(root.Input.Controller.CanRequestAction, "The survivor can still act this turn.");
        }

        private static IEnumerator AssertDigPays(LocalHotseatMatch match, LocalSeat seat)
        {
            double energy = Energy(match, seat);
            seat.Composition.Presentation.Actions.Submit(new DigCommand(match.MatchId, seat.Player.ActorId,
                match.ReadTurn().TurnId, seat.Identity.NextRequestId(), -85f));
            yield return null;
            Assert.Less(Energy(match, seat), energy, $"Goblin {seat.Player.ActorId} digs and pays its own Energy.");
        }

        private static ActorActionStatus? StatusOf(LocalHotseatMatch match, ulong actorId)
        {
            foreach (ActorActionState action in match.ReadTurn().ActorActions)
                if (action.ActorId == actorId) return action.Status;
            return null;
        }

        private static double Energy(LocalHotseatMatch match, LocalSeat seat)
            => match.Energy.Read(seat.Player.ActorId).CurrentEnergy.Value;

        private static int CountTeam(LocalHotseatMatch match, TeamId team)
        {
            int count = 0;
            foreach (LocalSeat seat in match.Seats) if (seat.Player.TeamId == team) count++;
            return count;
        }

        private static LocalSeat FirstSeat(LocalHotseatMatch match, TeamId team)
        {
            foreach (LocalSeat seat in match.Seats) if (seat.Player.TeamId == team) return seat;
            Assert.Fail("No seat on " + team); return null;
        }

        private static LocalSeat Teammate(LocalHotseatMatch match, LocalSeat seat)
        {
            foreach (LocalSeat other in match.Seats)
                if (other != seat && other.Player.TeamId == seat.Player.TeamId) return other;
            Assert.Fail("No teammate for " + seat.Player.ActorId); return null;
        }

        private static Button FindButton(GameObject root, string name)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true)) if (button.name == name) return button;
            Assert.Fail("Missing button " + name); return null;
        }
    }
}
#endif
