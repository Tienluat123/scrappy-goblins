using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.UI;
using ScrappyGoblins.Shared;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// The training ground on top of a normal offline match: the player owns every weapon and never runs out of
    /// Energy or skill uses, and the target stands still, takes damage and heals. Nobody dies and nothing is saved.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrainingDirector : MonoBehaviour
    {
        private const float HealAfterSeconds = 3;
        private const float NearestTarget = 4, BestTarget = 7, FarthestTarget = 14, TargetClimb = 5;
        /// <summary>The hero the player trains with; kept while the game runs.</summary>
        private static string _hero = FirstPlayableIds.Tinkerer;

        private LocalHotseatMatch _match;
        private LocalSeat _player;
        private LocalSeat _target;
        private TrainingView _view;
        private readonly Dictionary<ulong, Vector2Data> _homes = new Dictionary<ulong, Vector2Data>();
        private float _healAt;
        private bool _placed;
        private uint _passedTurn;

        public static string HeroOf(bool player) => player ? _hero : FirstPlayableIds.Bruiser;

        /// <summary>Call once the match is running.</summary>
        public void Begin(LocalHotseatMatch match, HotseatClient client, LocalSeat player)
        {
            _match = match;
            _player = player;
            var weapons = new List<string>();
            foreach (WeaponDefinition weapon in match.Data.Weapons) weapons.Add(weapon.WeaponId);
            match.Inventory.Restore(player.Player.ActorId, weapons, null);
            foreach (LocalSeat seat in match.Seats)
            {
                if (seat != player) _target = seat;
                match.Characters.MakeImmortal(seat.Player.ActorId);
                _homes[seat.Player.ActorId] = match.Movement.Read(seat.Player.ActorId).Position;
            }
            match.Gameplay.Events.EventReceived += OnEvent;
            if (client.Root == null) return;
            client.Root.Hud.HidePlayers();
            var prefab = Resources.Load<GameObject>(TrainingView.ResourcePath);
            if (prefab == null) throw new InvalidOperationException("Missing Resources/" + TrainingView.ResourcePath + ".prefab.");
            _view = Instantiate(prefab).GetComponent<TrainingView>();
            _view.Show(_hero);
            _view.HeroChosen += Restart;
        }

        /// <summary>Call once per fixed step, after the match.</summary>
        public void Tick()
        {
            if (_match == null || _match.Status != MatchStatus.Running) return;
            if (!_placed) PlaceTarget();
            foreach (LocalSeat seat in _match.Seats)
                if (!seat.Goblin.GetComponent<Rigidbody2D>().simulated) // It fell into the abyss.
                    _match.Movement.Restore(seat.Player.ActorId, _homes[seat.Player.ActorId],
                        seat == _player ? Facing.Right : Facing.Left, true);
            ulong actor = _player.Player.ActorId;
            EnergyState energy = _match.Energy.Read(actor);
            _match.Energy.Restore(actor, energy.MaxEnergy, energy.LastResetTurnId);
            _match.Abilities.Restore(actor, 0);
            if (_healAt > 0 && Time.time >= _healAt)
            {
                _healAt = 0;
                foreach (LocalSeat seat in _match.Seats)
                    _match.Characters.Restore(seat.Player.ActorId, int.MaxValue, CharacterStatus.Alive);
            }
            PassTargetTurn();
        }

        /// <summary>Stands the target on the ground nearest to a comfortable shot away from the player, once there is ground.</summary>
        private void PlaceTarget()
        {
            ulong target = _target.Player.ActorId;
            Vector2Data from = _homes[_player.Player.ActorId], at = _homes[target];
            float side = Mathf.Sign(at.X - from.X), best = float.MaxValue;
            for (float away = NearestTarget; away <= FarthestTarget; away += 0.5f)
            {
                float x = from.X + side * away;
                RaycastHit2D ground = Physics2D.Raycast(new Vector2(x, from.Y + TargetClimb), Vector2.down, 2 * TargetClimb,
                    LayerMask.GetMask("Terrain"));
                if (ground.collider == null) continue;
                _placed = true;
                float cost = Mathf.Abs(away - BestTarget) + Mathf.Abs(ground.point.y - from.Y);
                if (ground.distance < 1 || ground.normal.y < 0.9f || cost >= best) continue;
                best = cost;
                at = new Vector2Data(x, ground.point.y + 1);
            }
            if (!_placed) return;
            _homes[target] = at;
            _match.Movement.Restore(target, at, side > 0 ? Facing.Left : Facing.Right, true);
        }

        private void PassTargetTurn()
        {
            TurnState turn = _match.ReadTurn();
            if (turn == null || turn.TurnId == _passedTurn || turn.Phase != TurnPhase.ActTogether
                || turn.ActiveTeam != _target.Player.TeamId) return;
            _passedTurn = turn.TurnId;
            _target.Composition.Presentation.Actions.Submit(new EndTurnCommand(_match.MatchId, _target.Player.ActorId,
                turn.TurnId, _target.Identity.NextRequestId()));
        }

        private void OnEvent(ConfirmedGameplayEvent value)
        {
            if (value is HealthChangedEvent) _healAt = Time.time + HealAfterSeconds;
        }

        /// <summary>The arena starts over with the chosen hero and whole ground; choosing the same hero is the reset.</summary>
        private void Restart(string heroId)
        {
            _hero = heroId;
            SceneManager.LoadScene(gameObject.scene.name);
        }

        /// <summary>Call before the match is disposed.</summary>
        public void End()
        {
            if (_match == null) return;
            _match.Gameplay.Events.EventReceived -= OnEvent;
            _match = null;
            if (_view != null) Destroy(_view.gameObject);
            _view = null;
        }

        private void OnDestroy() => End();
    }
}
