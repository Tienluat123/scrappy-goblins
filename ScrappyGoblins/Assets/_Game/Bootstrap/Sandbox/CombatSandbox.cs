using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Combat;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Gameplay.Inventory;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Presentation.Input;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>
    /// Sandbox_Combat only. Composes weapons, projectiles and combat with the GP-001/GP-003 owners offline
    /// behind UI-001 input: A/D move, W jump, the mouse aims, a click starts aiming and the next one fires (right
    /// click cancels), F locks the angle. The panel picks the weapon and the wind, and closes the turn to show the deadline auto-fire.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatSandbox : MonoBehaviour
    {
        private const string MatchId = "offline-sandbox-combat";
        private const ulong ShooterId = 1;
        private const ulong TargetId = 2;
        private const int ShooterPlayerId = 1;
        private const int TargetPlayerId = 2;
        private const int LogLines = 4;

        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [SerializeField] private GoblinMotor _shooter;
        [SerializeField] private GoblinMotor _target;
        [SerializeField] private ProjectileBody _projectile;
        [SerializeField] private string _characterId = FirstPlayableIds.Tinkerer;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);

        private readonly List<string> _log = new List<string>();
        private FirstPlayableGameData _data;
        private SandboxTurn _turn;
        private MatchComposition _composition;
        private ClientPresentationRoot _client;
        private string _last = "-";

        public TerrainService Terrain { get; private set; }
        public WeaponService Weapons => _turn.Weapons;
        public ProjectileService Projectiles => _turn.Projectiles;
        public GoblinMotor Shooter => _shooter;
        public GoblinMotor Target => _target;
        public bool IsReady => Terrain != null;
        public GameplayInputController Controller => _client != null ? _client.Input?.Controller : null;
        public CharacterState ReadCharacter(ulong actorId) => _turn.Characters.Read(actorId);
        public EnergyState ReadEnergy() => _turn.Energy.Read(ShooterId);
        public uint TurnId => _turn.TurnId;

        private void Start()
        {
            _data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            _turn = new SandboxTurn(MatchId, ShooterId, ShooterPlayerId, "sandbox-combat");
            _turn.AddTarget(TargetId, TargetPlayerId);
            var gameplay = new GameplayContext(MatchId, _turn, _turn);
            var characters = new CharacterService(gameplay);
            var energy = new EnergyService(gameplay, _data.Energy);
            var movement = new MovementService(gameplay, characters, energy, _data.Physics);
            CharacterGameData character = _data.GetCharacter(_characterId);
            foreach ((ulong id, GoblinMotor motor) in new[] { (ShooterId, _shooter), (TargetId, _target) })
            {
                characters.Register(id, character.Definition);
                energy.Register(id);
                movement.Register(id, motor, character.Movement);
            }

            TerrainMask mask = _terrain.CreateMask();
            Terrain = new TerrainService(gameplay, _terrain.TerrainId, mask);
            _colliders.Bind(mask, Terrain.MarkCollidersBuilt, Terrain.MarkCollidersFaulted);
            _view.Bind(mask, _terrain.Shape);

            var combat = new CombatService(gameplay, characters, movement, _data.Physics, Terrain);
            combat.Register(ShooterId, TeamId.TeamA);
            combat.Register(TargetId, TeamId.TeamB);
            var projectiles = new ProjectileService(gameplay, combat, _data.Physics, _projectile, _arenaBounds, terrain: Terrain);
            var dig = new DigService(gameplay, characters, energy, movement, Terrain, _data.Physics);
            var inventory = new InventoryService(gameplay, _data.Weapons);
            var weapons = new WeaponService(gameplay, characters, inventory, energy, movement, projectiles, _data.Physics,
                _data.Weapons, _data.Projectiles, dig, combat);
            var basic = new List<string>();
            foreach (WeaponDefinition weapon in _data.Weapons)
                if (weapon.Category == WeaponCategory.Basic) basic.Add(weapon.WeaponId);
            basic.Add(FirstPlayableIds.ScrapBomb); // The sandbox also tries a blast.
            inventory.Register(ShooterId, basic);
            weapons.Register(ShooterId);
            _turn.Bind(gameplay.Events, characters, energy, movement, weapons, projectiles);
            gameplay.Events.EventReceived += Log;

            var authority = new AuthorityServices(MatchId, gameplay, _turn,
                new ActionDispatcher(gameplay, movement, weapons), _turn, _turn);
            _composition = MatchComposition.CreateOffline(authority,
                new CommandContext(MatchId, ShooterPlayerId, ShooterId, 1));
            _composition.Presentation.Actions.ResultReceived += result => _last =
                $"{result.Status}{(result.Error.HasValue ? " " + result.Error : "")} (#{result.RequestId})";
            _client = ClientPresentationRoot.Install(_composition, _data,
                new ClientInputIdentity(MatchId, ShooterId, 1), ShooterPlayerId, _camera, _arenaBounds);
            _turn.Open();
        }

        public void SetWind(float acceleration) => _turn.SetWind(new Vector2(acceleration, 0));

        private void FixedUpdate() => _turn?.Step();

        /// <summary>Closes the turn at its deadline (auto-fire of an active charge) and opens the next.</summary>
        public void NextTurn()
        {
            _turn.Close();
            _turn.Open();
        }

        private void Log(ConfirmedGameplayEvent value)
        {
            string line;
            switch (value)
            {
                case ProjectileSpawnedEvent spawned: line = $"Projectile {spawned.ProjectileId} fired"; break;
                case ProjectileExplodedEvent exploded: line = $"Projectile {exploded.ProjectileId} exploded"; break;
                case DamageAppliedEvent damage: line = $"Goblin {damage.TargetId} took {damage.AppliedDamage}"; break;
                case PlayerEliminatedEvent eliminated: line = $"Goblin {eliminated.ActorId} eliminated"; break;
                default: return;
            }
            _log.Add(line);
            if (_log.Count > LogLines) _log.RemoveAt(0);
        }

        private void OnDestroy()
        {
            if (_client != null) Destroy(_client.gameObject);
            _composition?.Dispose();
        }

        private void OnGUI()
        {
            if (Terrain == null) return;
            GameplayInputController input = Controller;
            CharacterState shooter = ReadCharacter(ShooterId), target = ReadCharacter(TargetId);
            GUILayout.BeginArea(new Rect(10, 10, 380, 300), GUI.skin.box);
            GUILayout.Label("A/D move, W jump, mouse aim: click to aim, click to fire, right click cancel, F lock angle");
            GUILayout.BeginHorizontal();
            foreach (WeaponDefinition weapon in _data.Weapons)
                if (GUILayout.Button(weapon.WeaponId)) input?.SelectWeapon(weapon.WeaponId);
            GUILayout.EndHorizontal();
            WeaponSelectionState selection = Weapons.ReadSelection(ShooterId);
            GUILayout.Label($"{selection.SelectedWeaponId}  aim {input?.AimDegrees ?? 0:0}°  power {(input?.PreviewPower01 ?? 0) * 100:0}%");
            GUILayout.Label($"Shooter HP {shooter.CurrentHealth}  Energy {ReadEnergy().CurrentEnergy.Value:0.0}   Target HP {target.CurrentHealth} {target.Status}");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Wind {_turn.Wind.x:+0.0;-0.0;0} u/s²", GUILayout.Width(110));
            if (GUILayout.Button("-")) SetWind(Mathf.Max(_data.Physics.WindAcceleration.Min, _turn.Wind.x - 1));
            if (GUILayout.Button("+")) SetWind(Mathf.Min(_data.Physics.WindAcceleration.Max, _turn.Wind.x + 1));
            GUILayout.EndHorizontal();
            GUILayout.Label($"Projectiles in flight {Projectiles.ActiveCount}  terrain revision {Terrain.Revision}");
            GUILayout.Label($"Last request {_last}");
            foreach (string line in _log) GUILayout.Label(line);
            if (GUILayout.Button("End turn at deadline (auto-fires a charge)")) NextTurn();
            GUILayout.EndArea();
        }
    }
}
