using System;
using System.Collections.Generic;
using ScrappyGoblins.Gameplay.Movement;
using ScrappyGoblins.Gameplay.Weapons;
using ScrappyGoblins.Online.Networking;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Bootstrap
{
    /// <summary>
    /// Spawns and updates client-side <see cref="GoblinView"/> and <see cref="ProjectileBody"/> visuals
    /// from <see cref="ClientStateReplica"/> snapshots, keeping local physics/motor disabled so the
    /// Dedicated Server remains the sole simulation authority.
    /// </summary>
    public sealed class OnlineClientViewSync : IDisposable
    {
        private readonly ClientStateReplica _replica;
        private readonly ClientPresentationRoot _clientRoot;
        private readonly Action<IEnumerable<GoblinView>, IReadOnlyDictionary<ulong, GoblinCosmetics>> _showGoblins;
        private readonly GoblinMotor _goblinPrefab;
        private readonly ProjectileBody _defaultProjectilePrefab;
        private readonly Dictionary<string, ProjectileBody> _weaponProjectiles = new Dictionary<string, ProjectileBody>(StringComparer.Ordinal);
        private readonly Transform _charactersParent;
        private readonly Transform _projectilesParent;

        private readonly Dictionary<ulong, GoblinView> _goblins = new Dictionary<ulong, GoblinView>();
        private readonly Dictionary<ulong, GoblinCosmetics> _cosmetics = new Dictionary<ulong, GoblinCosmetics>();
        private readonly Dictionary<ulong, MovementState> _movementByActor = new Dictionary<ulong, MovementState>();
        private readonly Dictionary<ulong, ProjectileBody> _projectiles = new Dictionary<ulong, ProjectileBody>();
        private readonly HashSet<ulong> _activeProjectileIds = new HashSet<ulong>();
        private readonly List<ulong> _staleProjectileIds = new List<ulong>();
        private bool _cosmeticsApplied;
        private bool _disposed;

        public IReadOnlyDictionary<ulong, GoblinView> Goblins => _goblins;
        public IReadOnlyDictionary<ulong, GoblinCosmetics> Cosmetics => _cosmetics;
        public IReadOnlyDictionary<ulong, ProjectileBody> Projectiles => _projectiles;

        public OnlineClientViewSync(
            ClientStateReplica replica,
            ClientPresentationRoot clientRoot,
            GoblinMotor goblinPrefab,
            ProjectileBody defaultProjectilePrefab,
            IReadOnlyList<ProjectileBody> weaponProjectiles = null,
            Transform charactersParent = null,
            Transform projectilesParent = null,
            Action<IEnumerable<GoblinView>, IReadOnlyDictionary<ulong, GoblinCosmetics>> showGoblins = null)
        {
            _replica = replica ?? throw new ArgumentNullException(nameof(replica));
            _clientRoot = clientRoot;
            _showGoblins = showGoblins ?? (_clientRoot != null
                ? (Action<IEnumerable<GoblinView>, IReadOnlyDictionary<ulong, GoblinCosmetics>>)_clientRoot.ShowGoblins
                : null);
            _goblinPrefab = goblinPrefab;
            if (_goblinPrefab != null && !_goblinPrefab.TryGetComponent<GoblinView>(out _))
                throw new ArgumentException($"Goblin prefab '{_goblinPrefab.name}' is missing a GoblinView component.", nameof(goblinPrefab));
            _defaultProjectilePrefab = defaultProjectilePrefab;
            _charactersParent = charactersParent;
            _projectilesParent = projectilesParent;

            if (weaponProjectiles != null)
            {
                for (int i = 0; i < weaponProjectiles.Count; i++)
                {
                    ProjectileBody body = weaponProjectiles[i];
                    if (body == null || string.IsNullOrWhiteSpace(body.ProjectileDefinitionId)) continue;
                    _weaponProjectiles[body.ProjectileDefinitionId] = body;
                }
            }

            _replica.StateChanged += Sync;
            Sync();
        }

        public void Sync()
        {
            if (_disposed) return;

            OperationResult<GameStateSnapshot> read = _replica.Read();
            if (!read.IsSuccess || read.Value == null) return;

            SyncGoblins(read.Value);
            SyncProjectiles(read.Value);
        }

        private void SyncGoblins(GameStateSnapshot snapshot)
        {
            _movementByActor.Clear();
            for (int i = 0; i < snapshot.Movement.Count; i++)
            {
                MovementState mv = snapshot.Movement[i];
                _movementByActor[mv.ActorId] = mv;
            }

            bool goblinsChanged = false;
            for (int i = 0; i < snapshot.Players.Count; i++)
            {
                PlayerState player = snapshot.Players[i];
                bool hasMovement = _movementByActor.TryGetValue(player.ActorId, out MovementState mv);

                if (!_goblins.TryGetValue(player.ActorId, out GoblinView view) || view == null)
                {
                    if (_goblinPrefab == null) continue;
                    Vector3 spawnPos = hasMovement ? new Vector3(mv.Position.X, mv.Position.Y, 0f) : Vector3.zero;
                    GoblinMotor motor = UnityEngine.Object.Instantiate(_goblinPrefab, spawnPos, Quaternion.identity, _charactersParent);
                    motor.name = $"ClientGoblin_P{player.PlayerId}_{player.TeamId}";
                    motor.enabled = false;
                    DisablePhysics(motor.gameObject);

                    if (!motor.TryGetComponent(out view))
                    {
                        DestroyObject(motor.gameObject);
                        throw new InvalidOperationException($"Goblin prefab '{_goblinPrefab.name}' is missing a GoblinView component.");
                    }
                    view.Bind(player.ActorId);
                    _goblins[player.ActorId] = view;
                    goblinsChanged = true;
                }
                else if (hasMovement)
                {
                    Vector3 current = view.transform.position;
                    view.transform.position = new Vector3(mv.Position.X, mv.Position.Y, current.z);
                }
            }

            bool cosmeticsChanged = SyncCosmetics();
            if (goblinsChanged || (cosmeticsChanged && _goblins.Count > 0))
            {
                _showGoblins?.Invoke(_goblins.Values, _cosmetics);
                _cosmeticsApplied = true;
            }
        }

        private bool SyncCosmetics()
        {
            IReadOnlyDictionary<ulong, EquippedCosmetics> incoming = _replica.ActorCosmetics;
            bool changed = (!_cosmeticsApplied && incoming.Count > 0) || incoming.Count != _cosmetics.Count;
            if (!changed)
            {
                foreach (KeyValuePair<ulong, EquippedCosmetics> pair in incoming)
                {
                    EquippedCosmetics c = pair.Value;
                    if (!_cosmetics.TryGetValue(pair.Key, out GoblinCosmetics existing)
                        || existing.SkinId != c.SkinId || existing.HatId != c.HatId || existing.GravestoneId != c.GravestoneId)
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed) return false;

            _cosmetics.Clear();
            foreach (KeyValuePair<ulong, EquippedCosmetics> pair in incoming)
            {
                EquippedCosmetics c = pair.Value;
                _cosmetics[pair.Key] = c.IsEmpty ? GoblinCosmetics.None : new GoblinCosmetics(c.SkinId, c.HatId, c.GravestoneId);
            }
            return true;
        }

        private void SyncProjectiles(GameStateSnapshot snapshot)
        {
            _activeProjectileIds.Clear();

            for (int i = 0; i < snapshot.Projectiles.Count; i++)
            {
                ProjectileState proj = snapshot.Projectiles[i];
                _activeProjectileIds.Add(proj.ProjectileId);

                if (!_projectiles.TryGetValue(proj.ProjectileId, out ProjectileBody body) || body == null)
                {
                    ProjectileBody prefab = _weaponProjectiles.TryGetValue(proj.ProjectileDefinitionId, out ProjectileBody specific)
                        ? specific
                        : _defaultProjectilePrefab;
                    if (prefab == null) continue;

                    body = UnityEngine.Object.Instantiate(prefab, new Vector3(proj.Position.X, proj.Position.Y, 0f),
                        Quaternion.identity, _projectilesParent);
                    body.name = $"ClientProjectile_{proj.ProjectileId}_{proj.ProjectileDefinitionId}";
                    DisablePhysics(body.gameObject);
                    _projectiles[proj.ProjectileId] = body;
                }
                else
                {
                    Vector3 current = body.transform.position;
                    body.transform.position = new Vector3(proj.Position.X, proj.Position.Y, current.z);
                }
            }

            _staleProjectileIds.Clear();
            foreach (ulong id in _projectiles.Keys)
            {
                if (!_activeProjectileIds.Contains(id)) _staleProjectileIds.Add(id);
            }

            for (int i = 0; i < _staleProjectileIds.Count; i++)
            {
                ulong id = _staleProjectileIds[i];
                if (_projectiles.TryGetValue(id, out ProjectileBody body) && body != null)
                {
                    DestroyObject(body.gameObject);
                }
                _projectiles.Remove(id);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _replica.StateChanged -= Sync;

            foreach (GoblinView view in _goblins.Values)
            {
                if (view != null) DestroyObject(view.gameObject);
            }
            _goblins.Clear();

            foreach (ProjectileBody body in _projectiles.Values)
            {
                if (body != null) DestroyObject(body.gameObject);
            }
            _projectiles.Clear();
        }

        private static void DisablePhysics(GameObject go)
        {
            if (go.TryGetComponent(out Rigidbody2D rb))
            {
                rb.bodyType = RigidbodyType2D.Kinematic;
                rb.simulated = false;
            }
            Collider2D[] colliders = go.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                colliders[i].enabled = false;
            }
        }

        private static void DestroyObject(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(go);
            else UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
