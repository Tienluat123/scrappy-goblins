using System;
using System.Collections.Generic;
using ScrappyGoblins.Core.Turn;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Effects;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Environment;
using ScrappyGoblins.Gameplay.Loot;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Core.Match
{
    /// <summary>
    /// MOD-01 match lifecycle with MOD-03 resolution (4.1). Start checks the roster, records each goblin's
    /// Initial Max Health, picks the first team at random and opens round 1. The host calls <see cref="Tick"/>
    /// every fixed step: Act Together closes at the deadline (an active charge fires once) or when nobody on
    /// the team can still act; Resolve waits for projectiles, movement and terrain colliders within the
    /// Resolution Timeout; Hand Over first removes the mines and glue whose last team turn this was (4.5.1), then
    /// decides the result or gives the turn to the other team. Each transition is one committed operation; the
    /// result is published once.
    /// </summary>
    public sealed class MatchService : IMatchService
    {
        private readonly GameplayContext _gameplay;
        private readonly TurnService _turn;
        private readonly GameMode _mode;
        private readonly CharacterService _characters;
        private readonly EnergyService _energy;
        private readonly MovementService _movement;
        private readonly WeaponService _weapons;
        private readonly ProjectileService _projectiles;
        private readonly TerrainService _terrain;
        private readonly PhysicsConfig _physics;
        private readonly LootService _loot;
        private readonly EnvironmentService _environment;
        private readonly EffectService _effects;
        private readonly Random _random;
        private readonly List<PlayerState> _roster = new List<PlayerState>();
        private readonly Dictionary<ulong, int> _initialMaxHealth = new Dictionary<ulong, int>();
        private MatchSetup _setup;
        private long _resolveDeadlineMs;

        public MatchStatus Status { get; private set; } = MatchStatus.Waiting;
        public IReadOnlyList<PlayerState> Players => _roster;
        public WindState Wind { get; private set; }
        /// <summary>The latest Resolve check of the current turn; null outside Resolve.</summary>
        public ResolutionState Resolution { get; private set; }
        public MatchResult Result { get; private set; }

        public MatchService(GameplayContext gameplay, TurnService turn, GameMode mode, CharacterService characters,
            EnergyService energy, MovementService movement, WeaponService weapons, ProjectileService projectiles,
            TerrainService terrain, PhysicsConfig physics, Random random, LootService loot = null,
            EnvironmentService environment = null, EffectService effects = null)
        {
            _gameplay = gameplay ?? throw new ArgumentNullException(nameof(gameplay));
            _turn = turn ?? throw new ArgumentNullException(nameof(turn));
            if (!ReferenceEquals(gameplay.Authorization, turn))
                throw new ArgumentException("Gameplay must be authorized by this match's turn service.", nameof(turn));
            _mode = mode;
            _characters = characters ?? throw new ArgumentNullException(nameof(characters));
            _energy = energy ?? throw new ArgumentNullException(nameof(energy));
            _movement = movement ?? throw new ArgumentNullException(nameof(movement));
            _weapons = weapons ?? throw new ArgumentNullException(nameof(weapons));
            _projectiles = projectiles ?? throw new ArgumentNullException(nameof(projectiles));
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _loot = loot;
            _environment = environment;
            _effects = effects;
        }

        public TurnService Turn => _turn;

        /// <summary>The level's weather and events as everyone sees them; calm on arenas without any.</summary>
        public EnvironmentState ReadEnvironment()
        {
            if (_environment == null) return EnvironmentState.Calm;
            var actors = new List<ulong>(_roster.Count);
            foreach (PlayerState player in _roster) actors.Add(player.ActorId);
            return _environment.Read(actors);
        }

        public MatchState ReadMatch() => new MatchState(_gameplay.MatchId, _mode,
            _setup?.Config.Format ?? MatchFormat.OneVsOne, _setup?.ArenaId ?? "pending", Status);

        /// <summary>
        /// Starts a match whose goblins are already registered with the gameplay owners. The host calls it once
        /// session readiness is confirmed (NET-003/INT-001); an invalid setup changes nothing.
        /// </summary>
        public OperationResult<MatchState> Start(AuthorityContext authority, MatchSetup setup)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            if (authority.MatchId != _gameplay.MatchId) return OperationResult<MatchState>.Rejected(ActionError.Unauthorized);
            if (Status != MatchStatus.Waiting) return OperationResult<MatchState>.Rejected(ActionError.ActionNotAllowed);
            if (setup.MatchId != _gameplay.MatchId || !ValidRoster(setup))
                return OperationResult<MatchState>.Rejected(ActionError.InvalidArgument);

            _gameplay.Events.BeginOperation();
            try
            {
                _setup = setup;
                foreach (PlayerState player in setup.Roster)
                {
                    _roster.Add(player);
                    _initialMaxHealth.Add(player.ActorId, _characters.Read(player.ActorId).MaxHealth);
                }
                _roster.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
                Status = MatchStatus.Running;
                _turn.Start(_roster);
                string matchId = _gameplay.MatchId;
                _gameplay.Events.Record((id, revision) => new MatchStartedEvent(matchId, id, revision));
                TeamId first = _random.Next(2) == 0 ? TeamId.TeamA : TeamId.TeamB;
                StartRound(1);
                BeginTurn(first, 1, 1);
                _gameplay.Events.Commit();
            }
            catch
            {
                _gameplay.Events.Discard();
                throw;
            }
            return OperationResult<MatchState>.Success(ReadMatch());
        }

        /// <summary>
        /// Resumes an Offline Practice match from a saved turn checkpoint.
        /// </summary>
        public OperationResult<MatchState> StartFromCheckpoint(AuthorityContext authority, MatchSetup setup, MatchCheckpointData checkpoint)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (setup == null) throw new ArgumentNullException(nameof(setup));
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            if (authority.MatchId != _gameplay.MatchId) return OperationResult<MatchState>.Rejected(ActionError.Unauthorized);
            if (Status != MatchStatus.Waiting) return OperationResult<MatchState>.Rejected(ActionError.ActionNotAllowed);
            if (setup.MatchId != _gameplay.MatchId || checkpoint.MatchId != _gameplay.MatchId
                || !string.Equals(checkpoint.ArenaId, setup.ArenaId, StringComparison.Ordinal)
                || (_terrain != null && !string.Equals(checkpoint.TerrainId, _terrain.TerrainId, StringComparison.Ordinal))
                || !ValidRoster(setup, requireAlive: false))
                return OperationResult<MatchState>.Rejected(ActionError.InvalidArgument);

            var initialMaxHealthByActor = new Dictionary<ulong, int>(checkpoint.Goblins.Count);
            foreach (GoblinCheckpointData g in checkpoint.Goblins)
                initialMaxHealthByActor[g.ActorId] = g.InitialMaxHealth;

            _gameplay.Events.BeginOperation();
            try
            {
                _setup = setup;
                foreach (PlayerState player in setup.Roster)
                {
                    _roster.Add(player);
                    int initialMax = initialMaxHealthByActor.TryGetValue(player.ActorId, out int savedMax)
                        ? savedMax
                        : _characters.Read(player.ActorId).MaxHealth;
                    _initialMaxHealth.Add(player.ActorId, initialMax);
                }
                _roster.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
                Status = MatchStatus.Running;
                _turn.Start(_roster);
                string matchId = _gameplay.MatchId;
                _gameplay.Events.Record((id, revision) => new MatchStartedEvent(matchId, id, revision));

                Wind = checkpoint.Wind;
                _projectiles.SetWind(Wind);
                _gameplay.Events.Record((id, revision) => new WindChangedEvent(matchId, id, revision, Wind));
                _environment?.Restore(new AuthorityContext(matchId, $"resume-{checkpoint.RoundNumber}"),
                    checkpoint.RoundNumber, Wind);

                _turn.RestoreTurn(checkpoint.TurnId, checkpoint.RoundNumber, checkpoint.TurnInRound,
                    checkpoint.ActiveTeam, _setup.Config.TeamTurnDurationMs, _characters.IsAlive);
                uint turnId = _turn.TurnId;
                _effects?.BeginTurn(turnId);
                _environment?.ResumeTurn(new AuthorityContext(matchId, $"resume-turn-{turnId}"), checkpoint.RoundNumber,
                    _turn.ActiveActors, checkpoint.TurnInRound >= _setup.Config.TeamTurnsPerRound);
                _gameplay.Events.Record((id, revision) =>
                    new TurnStartedEvent(matchId, id, revision, turnId, checkpoint.ActiveTeam, checkpoint.RoundNumber));

                _gameplay.Events.Commit();
            }
            catch
            {
                _gameplay.Events.Discard();
                throw;
            }
            return OperationResult<MatchState>.Success(ReadMatch());
        }

        /// <summary>
        /// Accepted EndTurn (4.1.3): only this goblin stops; its charge is cancelled without firing and its move
        /// intent ends. When nobody on the team can still act, Act Together closes in the same operation.
        /// </summary>
        public OperationResult<TurnState> EndTurn(AuthorityContext authority, EndTurnCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (authority.MatchId != _gameplay.MatchId || !authority.Caller.HasValue
                || authority.Caller.Value.ActorId != command.ActorId)
                return OperationResult<TurnState>.Rejected(ActionError.Unauthorized);
            OperationResult<TurnState> allowed = _turn.Check(authority.Caller.Value, command);
            if (!allowed.IsSuccess) return allowed;
            if (!_characters.IsAlive(command.ActorId)) return OperationResult<TurnState>.Rejected(ActionError.ActionNotAllowed);

            StopActing(command.ActorId);
            RecordActorStatus(command.ActorId, ActorActionStatus.Finished);
            if (!_turn.HasActingActor) CloseAct(atDeadline: false);
            return OperationResult<TurnState>.Success(_turn.Read());
        }

        /// <summary>Advances the match by one fixed step of the authority's simulation.</summary>
        public void Tick()
        {
            if (Status != MatchStatus.Running) return;
            _gameplay.Events.BeginOperation();
            try
            {
                SyncEliminated();
                // Materials are taken on contact in any phase, in or out of the goblin's turn (4.4.4).
                bool lootMoved = _loot != null && _loot.Tick(new AuthorityContext(_gameplay.MatchId, $"loot-{_turn.TurnId}"));
                // Mines go off when a goblin comes near in any phase, in or out of its owner's turn (4.6.5.2);
                // turrets shoot in either team's Act, never in Resolve (4.5.3).
                bool effectsChanged = _effects != null && _effects.Tick(new AuthorityContext(_gameplay.MatchId, $"effects-{_turn.TurnId}"),
                    _turn.Phase == TurnPhase.ActTogether);
                if (_turn.Phase == TurnPhase.ActTogether)
                {
                    if (_gameplay.Clock.NowMs >= _turn.ActionDeadlineMs) CloseAct(atDeadline: true);
                    else
                    {
                        _weapons.Tick(new AuthorityContext(_gameplay.MatchId, $"hold-{_turn.TurnId}"));
                        if (!_turn.HasActingActor || !TeamAlive(TeamId.TeamA) || !TeamAlive(TeamId.TeamB))
                            CloseAct(atDeadline: false);
                    }
                }
                else if (_turn.Phase == TurnPhase.Resolve)
                {
                    Resolution = EvaluateResolution();
                    if (Resolution.Status == ResolutionStatus.Ready) HandOver();
                    else if (Resolution.Status != ResolutionStatus.Pending) EndMatch(TechnicalFailure());
                }
                _gameplay.Events.Commit(forceStateChanged: lootMoved || effectsChanged);
            }
            catch
            {
                _gameplay.Events.Discard();
                Abort();
                throw;
            }
        }

        /// <summary>
        /// The official result. Before one exists the host can only stop a running match as a technical failure
        /// (4.1.4: no winner, no draw), for example when its simulation faulted or the server is shutting down.
        /// </summary>
        public OperationResult<MatchResult> Finish(AuthorityContext authority)
        {
            if (authority == null) throw new ArgumentNullException(nameof(authority));
            if (authority.MatchId != _gameplay.MatchId) return OperationResult<MatchResult>.Rejected(ActionError.Unauthorized);
            if (Result == null && Status == MatchStatus.Waiting) return OperationResult<MatchResult>.Rejected(ActionError.ActionNotAllowed);
            if (Result == null) Abort();
            return OperationResult<MatchResult>.Success(Result);
        }

        private void Abort()
        {
            if (Status != MatchStatus.Running) return;
            _gameplay.Events.BeginOperation();
            try
            {
                foreach (PlayerState player in _roster) StopActing(player.ActorId);
                EndMatch(TechnicalFailure());
                _gameplay.Events.Commit();
            }
            catch
            {
                _gameplay.Events.Discard();
                throw;
            }
        }

        private bool ValidRoster(MatchSetup setup, bool requireAlive = true)
        {
            int perTeam = setup.Config.Format == MatchFormat.TwoVsTwo ? 2 : 1;
            int teamA = 0, teamB = 0;
            int aliveA = 0, aliveB = 0;
            var playerIds = new HashSet<int>();
            var actorIds = new HashSet<ulong>();
            foreach (PlayerState player in setup.Roster)
            {
                if (player == null || !playerIds.Add(player.PlayerId) || !actorIds.Add(player.ActorId)
                    || (requireAlive && !_characters.IsAlive(player.ActorId)) || !_movement.TryRead(player.ActorId, out _))
                    return false;
                if (player.TeamId == TeamId.TeamA)
                {
                    teamA++;
                    if (_characters.IsAlive(player.ActorId)) aliveA++;
                }
                else if (player.TeamId == TeamId.TeamB)
                {
                    teamB++;
                    if (_characters.IsAlive(player.ActorId)) aliveB++;
                }
                else return false;
            }
            return teamA == perTeam && teamB == perTeam && aliveA > 0 && aliveB > 0;
        }

        /// <summary>
        /// Wind is chosen once per round (4.5.6), uniformly within the configured range (4.6, proposal) unless the
        /// level's weather sets it (4.6.10.1); the round's Supply Crates appear (4.4.5) and the level announces what
        /// strikes next round.
        /// </summary>
        private void StartRound(int roundNumber)
        {
            FloatRange range = _physics.WindAcceleration;
            float x = _environment?.ChooseWind(roundNumber) ?? (float)(range.Min + (range.Max - range.Min) * _random.NextDouble());
            WindState wind = new WindState(roundNumber, new Vector2Data(x, 0));
            Wind = wind;
            _projectiles.SetWind(wind);
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new WindChangedEvent(matchId, id, revision, wind));
            var authority = new AuthorityContext(matchId, $"round-{roundNumber}");
            _loot?.StartRound(authority, roundNumber);
            _environment?.StartRound(authority, roundNumber, wind);
        }

        /// <summary>A turn starts in Act Together: Plan has no separate time (4.1.2). Living goblins of the team refill Energy once per TurnId.</summary>
        private void BeginTurn(TeamId team, int roundNumber, int turnInRound)
        {
            _turn.BeginTurn(team, roundNumber, turnInRound, _setup.Config.TeamTurnDurationMs, _characters.IsAlive);
            Resolution = null;
            uint turnId = _turn.TurnId;
            _effects?.BeginTurn(turnId);
            var authority = new AuthorityContext(_gameplay.MatchId, $"turn-{turnId}");
            foreach (ulong actorId in _turn.ActiveActors)
                if (_characters.IsAlive(actorId)) _energy.Apply(authority, EnergyChange.Reset(actorId, turnId));
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new TurnStartedEvent(matchId, id, revision, turnId, team, roundNumber));
            // What the level announced strikes at the start of the round's first Act, before anyone moves (4.6.10.1).
            _environment?.BeginTurn(authority, roundNumber, turnInRound, _turn.ActiveActors,
                turnInRound >= _setup.Config.TeamTurnsPerRound);
        }

        /// <summary>
        /// Closes Act Together. At the deadline each still-acting goblin's charge fires once, in ascending PlayerId,
        /// before input stops (4.3.3); otherwise charges are cancelled. Resolve's limit starts now (4.1.4).
        /// </summary>
        private void CloseAct(bool atDeadline)
        {
            if (atDeadline)
            {
                var authority = new AuthorityContext(_gameplay.MatchId, $"deadline-{_turn.TurnId}");
                foreach (ulong actorId in _turn.ActiveActors)
                    if (_turn.StatusOf(actorId) == ActorActionStatus.Acting)
                        _weapons.FireAtDeadline(authority, actorId, _turn.TurnId, _turn.ActionDeadlineMs.Value);
            }
            foreach (ulong actorId in _turn.ActiveActors)
            {
                StopActing(actorId);
                if (_turn.StatusOf(actorId) == ActorActionStatus.Acting) _turn.SetStatus(actorId, ActorActionStatus.Finished);
            }
            _resolveDeadlineMs = _gameplay.Clock.NowMs + _setup.Config.ResolutionTimeoutMs;
            ChangePhase(TurnPhase.Resolve);
            // Wind and water hurt the team whose turn ends, once, before Resolve can decide anything (4.6.10.8).
            // A small boss whose time is up blows itself up at the close of its round's last Act (4.6.10.2).
            _environment?.EndTurn(new AuthorityContext(_gameplay.MatchId, $"turn-end-{_turn.TurnId}"), _turn.ActiveActors,
                _turn.RoundNumber, _turn.TurnInRound >= _setup.Config.TeamTurnsPerRound);
            Resolution = EvaluateResolution();
        }

        private ResolutionState EvaluateResolution()
        {
            var pending = new List<ulong>();
            foreach (ProjectileState projectile in _projectiles.Read()) pending.Add(projectile.ProjectileId);
            bool settled = _movement.AreAllSettled();
            TerrainProgress terrain = _terrain.ReadProgress();
            ResolutionStatus status;
            InternalFailure failure = null;
            if (terrain.Status == TerrainProgressStatus.Faulted)
            {
                status = ResolutionStatus.Faulted;
                failure = new InternalFailure("terrain-colliders-faulted");
            }
            else if (pending.Count == 0 && settled && terrain.Status == TerrainProgressStatus.Ready)
                status = ResolutionStatus.Ready;
            else if (_gameplay.Clock.NowMs >= _resolveDeadlineMs)
            {
                status = ResolutionStatus.TimedOut;
                failure = new InternalFailure("resolution-timeout");
            }
            else status = ResolutionStatus.Pending;
            return new ResolutionState(_turn.TurnId, pending, Array.Empty<string>(), settled, new[] { terrain },
                _resolveDeadlineMs, status, failure);
        }

        /// <summary>Decides the result only after Resolve (4.1.5); otherwise the other team takes the next turn.</summary>
        private void HandOver()
        {
            uint turnId = _turn.TurnId;
            _effects?.EndTurn(turnId);
            ChangePhase(TurnPhase.HandOver);
            TeamId team = _turn.ActiveTeam;
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new TurnEndedEvent(matchId, id, revision, turnId, team));

            MatchResult result = Decide();
            if (result != null)
            {
                EndMatch(result);
                return;
            }
            TeamId next = team == TeamId.TeamA ? TeamId.TeamB : TeamId.TeamA;
            int round = _turn.RoundNumber, turnInRound = _turn.TurnInRound + 1;
            if (turnInRound > _setup.Config.TeamTurnsPerRound)
            {
                round++;
                turnInRound = 1;
                StartRound(round);
            }
            BeginTurn(next, round, turnInRound);
        }

        private MatchResult Decide()
        {
            bool aliveA = TeamAlive(TeamId.TeamA), aliveB = TeamAlive(TeamId.TeamB);
            if (!aliveA && !aliveB) return Scored(MatchOutcome.Draw, null, MatchTerminationReason.SimultaneousElimination);
            if (!aliveA) return Scored(MatchOutcome.Winner, TeamId.TeamB, MatchTerminationReason.TeamEliminated);
            if (!aliveB) return Scored(MatchOutcome.Winner, TeamId.TeamA, MatchTerminationReason.TeamEliminated);
            if (_turn.RoundNumber < _setup.Config.MaximumRounds || _turn.TurnInRound < _setup.Config.TeamTurnsPerRound)
                return null;

            // Remaining / Initial Max compared by integer cross-multiplication, never rounded or as floats (4.1.5).
            TeamHealthScore a = Score(TeamId.TeamA), b = Score(TeamId.TeamB);
            long left = a.CurrentHealthSum * b.InitialMaxHealthSum, right = b.CurrentHealthSum * a.InitialMaxHealthSum;
            if (left == right) return Scored(MatchOutcome.Draw, null, MatchTerminationReason.FinalHealthScore);
            return Scored(MatchOutcome.Winner, left > right ? TeamId.TeamA : TeamId.TeamB, MatchTerminationReason.FinalHealthScore);
        }

        private MatchResult Scored(MatchOutcome outcome, TeamId? winner, MatchTerminationReason reason)
            => new MatchResult(_gameplay.MatchId, outcome, winner, reason, _roster,
                new[] { Score(TeamId.TeamA), Score(TeamId.TeamB) });

        private MatchResult TechnicalFailure()
            => new MatchResult(_gameplay.MatchId, null, null, MatchTerminationReason.TechnicalFailure, _roster,
                new[] { Score(TeamId.TeamA), Score(TeamId.TeamB) });

        private TeamHealthScore Score(TeamId team)
        {
            long current = 0, initial = 0;
            foreach (PlayerState player in _roster)
            {
                if (player.TeamId != team) continue;
                current += _characters.Read(player.ActorId).CurrentHealth;
                initial += _initialMaxHealth[player.ActorId];
            }
            return new TeamHealthScore(team, current, initial);
        }

        private bool TeamAlive(TeamId team)
        {
            foreach (PlayerState player in _roster)
                if (player.TeamId == team && _characters.IsAlive(player.ActorId)) return true;
            return false;
        }

        private void EndMatch(MatchResult result)
        {
            Result = result;
            Status = result.TerminationReason == MatchTerminationReason.TechnicalFailure ? MatchStatus.Faulted : MatchStatus.Finished;
            _turn.Stop();
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new MatchEndedEvent(matchId, id, revision, result));
        }

        /// <summary>Goblins eliminated since the last step stop acting; nobody waits for them (4.1.3).</summary>
        private void SyncEliminated()
        {
            foreach (ulong actorId in _turn.ActiveActors)
                if (_turn.StatusOf(actorId) != ActorActionStatus.Eliminated && !_characters.IsAlive(actorId))
                {
                    StopActing(actorId);
                    RecordActorStatus(actorId, ActorActionStatus.Eliminated);
                }
        }

        private void StopActing(ulong actorId)
        {
            _weapons.CancelActiveCharge(actorId);
            _movement.StopInput(new AuthorityContext(_gameplay.MatchId, $"stop-{_turn.TurnId}-{actorId}"), actorId);
        }

        private void RecordActorStatus(ulong actorId, ActorActionStatus status)
        {
            _turn.SetStatus(actorId, status);
            uint turnId = _turn.TurnId;
            var state = new ActorActionState(actorId, status);
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new ActorActionChangedEvent(matchId, id, revision, turnId, state));
        }

        private void ChangePhase(TurnPhase phase)
        {
            TurnPhase previous = _turn.Phase;
            _turn.EnterPhase(phase);
            uint turnId = _turn.TurnId;
            TeamId team = _turn.ActiveTeam;
            string matchId = _gameplay.MatchId;
            _gameplay.Events.Record((id, revision) => new PhaseChangedEvent(matchId, id, revision, turnId, team, previous, phase));
        }
    }
}
