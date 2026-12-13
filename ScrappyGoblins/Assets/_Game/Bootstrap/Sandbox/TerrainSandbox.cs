using ScrappyGoblins.Gameplay.Terrain;
using ScrappyGoblins.Presentation.Terrain;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap.Sandbox
{
    /// <summary>
    /// Sandbox_Terrain only. Composes the real terrain owner, colliders and view. Left click blasts with the
    /// Scrap Bomb's destruction radius; right click (or F) digs from the test goblin towards the pointer with
    /// the configured dig range and radius. Dig Energy is charged once the dispatcher orchestrates Dig.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TerrainSandbox : MonoBehaviour
    {
        private const string MatchId = "offline-sandbox-terrain";

        [SerializeField] private TerrainAuthoring _terrain;
        [SerializeField] private TerrainColliderBuilder _colliders;
        [SerializeField] private TerrainView _view;
        [SerializeField] private Transform _digger;
        [SerializeField] private Camera _camera;

        private float _blastRadius;
        private float _digRange;
        private float _digRadius;
        private uint _operations;
        private string _last = "-";

        public TerrainService Service { get; private set; }
        public Transform Digger => _digger;

        private void Start()
        {
            FirstPlayableGameData data = FirstPlayableConfig.LoadDefault().CreateSnapshot(MatchFormat.OneVsOne);
            WeaponDefinition bomb = data.GetWeapon(FirstPlayableIds.ScrapBomb);
            _blastRadius = data.GetProjectile(bomb.ProjectileDefinitionId).TerrainDestructionRadius;
            _digRange = data.Physics.DigRange;
            _digRadius = data.Physics.DigRadius;

            TerrainMask mask = _terrain.CreateMask();
            Service = new TerrainService(MatchId, _terrain.TerrainId, mask);
            _colliders.Bind(mask, Service.MarkCollidersBuilt, Service.MarkCollidersFaulted);
            _view.Bind(mask, _terrain.Shape);
        }

        public OperationResult<TerrainProgress> Blast(Vector2 point)
            => Report("Blast", Service.Destroy(NextAuthority(), new TerrainCarve(new Vector2Data(point.x, point.y), _blastRadius)));

        public OperationResult<TerrainProgress> Dig(Vector2 toward)
        {
            Vector2 origin = _digger.position;
            Vector2 direction = toward - origin;
            OperationResult<TerrainCarve> plan = Service.PlanDig(new Vector2Data(origin.x, origin.y),
                Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, _digRange, _digRadius);
            return Report("Dig", plan.IsSuccess
                ? Service.Destroy(NextAuthority(), plan.Value)
                : OperationResult<TerrainProgress>.Rejected(plan.Error.Value));
        }

        private AuthorityContext NextAuthority() => new AuthorityContext(MatchId, $"sandbox:{++_operations}");

        private OperationResult<TerrainProgress> Report(string action, OperationResult<TerrainProgress> result)
        {
            _last = result.IsSuccess ? $"{action} -> revision {result.Value.RequiredRevision}" : $"{action} rejected: {result.Error}";
            return result;
        }

        private void OnGUI()
        {
            if (Service == null) return;
            Event current = Event.current;
            bool dig = current.type == EventType.KeyDown && current.keyCode == KeyCode.F;
            if (current.type == EventType.MouseDown || dig)
            {
                Vector2 pointer = _camera.ScreenToWorldPoint(new Vector3(current.mousePosition.x,
                    Screen.height - current.mousePosition.y, -_camera.transform.position.z));
                if (dig || current.button == 1) Dig(pointer);
                else if (current.button == 0) Blast(pointer);
                current.Use();
            }

            TerrainProgress progress = Service.ReadProgress();
            GUI.Label(new Rect(10, 10, 600, 22), "Left click: blast   Right click / F: dig towards pointer");
            GUI.Label(new Rect(10, 32, 600, 22), $"Revision {Service.Revision}  colliders {progress.ColliderRevision?.ToString() ?? "-"}  {progress.Status}");
            GUI.Label(new Rect(10, 54, 600, 22), _last);
        }
    }
}
