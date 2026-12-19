using System.Collections.Generic;
using ScrappyGoblins.Core;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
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
    /// Sandbox_Terrain only. Composes the real terrain owner, colliders and view with the GP-001 services
    /// offline behind UI-001 input: A/D move and turn, the mouse aims, holding the left button digs with the shovel
    /// for Energy. Right click (cancel, when not aiming) stands in for an explosion (GP-002) with the Scrap Bomb's
    /// destruction radius.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TerrainSandbox : MonoBehaviour
    {
        private const string MatchId = "offline-sandbox-terrain";
        private const ulong ActorId = 1;
        private const int PlayerId = 1;

        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [SerializeField] private GoblinMotor _goblin;
        [SerializeField] private string _characterId = FirstPlayableIds.Digger;
        [SerializeField] private Camera _camera;
        [SerializeField] private Rect _arenaBounds = new Rect(-16, -9, 32, 18);

        private SandboxTurn _turn;
        private GameplayContext _gameplay;
        private MatchComposition _composition;
        private ClientPresentationRoot _client;
        private float _blastRadius;
        private uint _blasts;
        private string _last = "-";

        public TerrainService Terrain { get; private set; }
        public GoblinMotor Goblin => _goblin;
        public bool IsReady => Terrain != null;
        public EnergyState ReadEnergy() => _turn.Energy.Read(ActorId);
        public MovementState ReadMovement() => _turn.Movement.Read(ActorId);

        private void Start()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            WeaponDefinition bomb = data.GetWeapon(FirstPlayableIds.ScrapBomb);
            _blastRadius = data.GetProjectile(bomb.ProjectileDefinitionId).TerrainDestructionRadius;

            _turn = new SandboxTurn(MatchId, ActorId, PlayerId, "sandbox-terrain");
            _gameplay = new GameplayContext(MatchId, _turn, _turn);
            var characters = new CharacterService(_gameplay);
            var energy = new EnergyService(_gameplay, data.Energy);
            var movement = new MovementService(_gameplay, characters, energy, data.Physics);
            CharacterGameData character = data.GetCharacter(_characterId);
            characters.Register(ActorId, character.Definition);
            energy.Register(ActorId);
            movement.Register(ActorId, _goblin, character.Movement);

            TerrainMask mask = _terrain.CreateMask();
            Terrain = new TerrainService(_gameplay, _terrain.TerrainId, mask);
            _colliders.Bind(mask, Terrain.MarkCollidersBuilt, Terrain.MarkCollidersFaulted);
            _view.Bind(mask, _terrain.Shape);
            var dig = new DigService(_gameplay, characters, energy, movement, Terrain, data.Physics);
            // No projectiles here: the goblin carries only its dig items.
            var inventory = new InventoryService(_gameplay, data.Weapons);
            var weapons = new WeaponService(_gameplay, characters, inventory, energy, movement, null, data.Physics,
                data.Weapons, data.Projectiles, dig);
            var diggers = new List<string>();
            foreach (WeaponDefinition weapon in data.Weapons)
                if (weapon.Effect == ItemEffect.Dig) diggers.Add(weapon.WeaponId);
            inventory.Register(ActorId, diggers);
            weapons.Register(ActorId);
            _turn.Bind(_gameplay.Events, characters, energy, movement, weapons);

            var authority = new AuthorityServices(MatchId, _gameplay, _turn,
                new ActionDispatcher(_gameplay, movement, weapons), _turn, _turn);
            _composition = MatchComposition.CreateOffline(authority, new CommandContext(MatchId, PlayerId, ActorId, 1));
            _composition.Presentation.Actions.ResultReceived += result => _last =
                $"#{result.RequestId} {result.Status}{(result.Error.HasValue ? " " + result.Error : "")}";
            _client = ClientPresentationRoot.Install(_composition, data, new ClientInputIdentity(MatchId, ActorId, 1),
                PlayerId, _camera, _arenaBounds);
            _turn.Open();
        }

        private void FixedUpdate() => _turn?.Step();

        /// <summary>Stand-in explosion, committed as its own operation like a projectile impact would be.</summary>
        public OperationResult<TerrainProgress> Blast(Vector2 point)
        {
            _gameplay.Events.BeginOperation();
            OperationResult<TerrainProgress> result = Terrain.Destroy(new AuthorityContext(MatchId, $"blast:{++_blasts}"),
                new TerrainCarve(new Vector2Data(point.x, point.y), _blastRadius));
            _gameplay.Events.Commit();
            _last = $"Blast -> terrain revision {result.Value.RequiredRevision}";
            return result;
        }

        private void OnDestroy()
        {
            if (_client != null) Destroy(_client.gameObject);
            _composition?.Dispose();
        }

        private void OnGUI()
        {
            if (Terrain == null) return;
            Event current = Event.current;
            if (current.type == EventType.MouseDown && current.button == 1)
            {
                Vector2 pointer = _camera.ScreenToWorldPoint(new Vector3(current.mousePosition.x,
                    Screen.height - current.mousePosition.y, -_camera.transform.position.z));
                Blast(pointer);
                current.Use();
            }

            TerrainProgress progress = Terrain.ReadProgress();
            MovementState motion = ReadMovement();
            GUILayout.BeginArea(new Rect(10, 10, 360, 160), GUI.skin.box);
            GUILayout.Label("A/D move, W jump, mouse aim, hold left click to dig with the shovel; right click blasts");
            GUILayout.Label($"Energy {ReadEnergy().CurrentEnergy.Value:0.0}  facing {motion.Facing}  aim {_client?.Input?.Controller?.AimDegrees ?? 0:0}°");
            GUILayout.Label($"Terrain revision {Terrain.Revision}  colliders {progress.ColliderRevision?.ToString() ?? "-"}  {progress.Status}");
            GUILayout.Label($"Last {_last}");
            if (GUILayout.Button("Start next turn (refill Energy)")) { _turn.Close(); _turn.Open(); }
            GUILayout.EndArea();
        }
    }
}
