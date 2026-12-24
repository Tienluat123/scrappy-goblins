using System;
using System.Collections.Generic;
using ScrappyGoblins.Presentation.Characters;
using ScrappyGoblins.Presentation.Loot;
using ScrappyGoblins.Presentation.Settings;
using ScrappyGoblins.Shared;
using UnityEngine;

namespace ScrappyGoblins.Presentation.Effects
{
    /// <summary>
    /// Draws the lasting effects of the current state, offline and online alike, for both teams (4.6.5.2, 4.5.2,
    /// 4.5.3): a mine as its weapon's picture, dim until armed, with a faint disc where a goblin would set it off; a
    /// glue zone as a translucent disc of its radius; a wall or turret as its picture standing on the ground, fitted
    /// to its height, that darkens as it loses Health (a turret with a ring in its team's colour as far as it shoots, a wall shows its broken picture from half Health), or a tinted
    /// box of its size without one; a Decoy as a copy of its goblin (4.5.4): its hero's rig idling (else the
    /// placeholder box and eye), team colour, and the facing the goblin last showed; a boss as its clips (4.5.7,
    /// 4.5.8; <see cref="BossView"/>), turned towards the nearest goblin, that dies out after it leaves the map.
    /// Presentation only.
    /// </summary>
    public sealed class EffectViewPresenter : IDisposable
    {
        private const string SortingLayer = "WorldObjects";
        private const string CharacterLayer = "Characters";
        // The octopus is part of the view behind the level: in front of the Sea's waves (4), behind its scenery (10).
        private const string BackgroundLayer = "Background";
        private const int BackgroundOrder = 8;
        // A tentacle rises in front of the reefs, but behind everything a player needs to see; the sea in the foreground covers its root.
        private const int TentacleOrder = -1;
        private static readonly Vector2 TentacleBox = new Vector2(3, 20);
        private const float MineSize = 0.45f;
        private const float TurretGunHeight = 0.7f; // Of the turret's height, from its bottom.
        private const int DiscPixels = 64;
        private static readonly Color UnarmedTint = new Color(0.55f, 0.55f, 0.55f, 1f);
        private static readonly Color TriggerColor = new Color(1f, 0.25f, 0.15f, 0.12f);
        private static readonly Color GlueColor = new Color(0.85f, 0.8f, 0.2f, 0.4f);
        private static readonly Color WallColor = new Color(0.55f, 0.65f, 0.8f, 1f);
        private static readonly Color TurretColor = new Color(0.85f, 0.5f, 0.2f, 1f);
        // The Decoy copies GoblinView's defaults (team colours, rig at the feet) or, without a rig, Goblin_Placeholder;
        // it must change with the goblin's look.
        private static readonly Color GoblinTeamA = new Color(0.36f, 0.62f, 0.92f);
        private static readonly Color GoblinTeamB = new Color(0.92f, 0.42f, 0.34f);
        private static readonly Color GoblinNoTeam = new Color(0.6f, 0.6f, 0.6f);
        private static readonly Color GoblinEye = new Color(0.12f, 0.1f, 0.12f);
        private static readonly Vector2 GoblinEyePosition = new Vector2(0.22f, 0.2f); // In body units.
        private static readonly Vector2 GoblinEyeSize = new Vector2(0.18f, 0.1f);
        private static readonly Color BrokenColor = new Color(0.25f, 0.22f, 0.2f, 1f);
        private static readonly Color BossColor = new Color(0.6f, 0.2f, 0.25f, 1f);

        private readonly Transform _parent;
        private readonly LootLibrary _library;
        private readonly EffectLibrary _looks;
        private readonly AbilityConfig _abilities;
        private readonly EnvironmentConfig _environment;
        private readonly Dictionary<ulong, int> _bossHealth = new Dictionary<ulong, int>();
        private readonly Dictionary<string, ProjectileDefinition> _projectiles = new Dictionary<string, ProjectileDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _placedBy = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<ulong, View> _views = new Dictionary<ulong, View>();
        private readonly HashSet<ulong> _listed = new HashSet<ulong>();
        private readonly Dictionary<ulong, Facing> _facing = new Dictionary<ulong, Facing>();
        private readonly Dictionary<ulong, string> _heroes = new Dictionary<ulong, string>();
        private readonly CharacterLookLibrary _heroLooks;
        private readonly List<ulong> _gone = new List<ulong>();
        private Sprite _disc;
        private Sprite _box;
        private Sprite _ring;

        public EffectViewPresenter(Transform parent, LootLibrary library, EffectLibrary looks,
            IEnumerable<WeaponDefinition> weapons, IEnumerable<ProjectileDefinition> projectiles, AbilityConfig abilities,
            EnvironmentConfig environment = null, CharacterLookLibrary heroLooks = null)
        {
            _environment = environment ?? EnvironmentConfig.Prototype;
            _heroLooks = heroLooks;
            _parent = parent != null ? parent : throw new ArgumentNullException(nameof(parent));
            _library = library != null ? library : throw new ArgumentNullException(nameof(library));
            _looks = looks != null ? looks : throw new ArgumentNullException(nameof(looks));
            _abilities = abilities ?? throw new ArgumentNullException(nameof(abilities));
            foreach (ProjectileDefinition projectile in projectiles ?? throw new ArgumentNullException(nameof(projectiles)))
                _projectiles[projectile.ProjectileDefinitionId] = projectile;
            foreach (WeaponDefinition weapon in weapons ?? throw new ArgumentNullException(nameof(weapons)))
                if (weapon.ProjectileDefinitionId != null) _placedBy[weapon.ProjectileDefinitionId] = weapon.WeaponId;
        }

        public int Count => _views.Count;

        public void Refresh(GameStateSnapshot snapshot)
        {
            if (snapshot == null) return;
            _listed.Clear();
            foreach (EffectState effect in snapshot.Effects)
            {
                if (effect.Kind == EffectKind.Decoy)
                {
                    _listed.Add(effect.EffectId);
                    if (!_views.ContainsKey(effect.EffectId)) _views.Add(effect.EffectId, CreateDecoy(effect, snapshot));
                    continue;
                }
                if (EffectState.IsLevels(effect.Kind))
                {
                    _listed.Add(effect.EffectId);
                    if (!_views.TryGetValue(effect.EffectId, out View boss))
                    {
                        boss = CreateBoss(effect);
                        if (effect.Kind == EffectKind.Tentacle && boss.Boss != null)
                            boss.Boss.Face(effect.DefinitionId == TentacleProfile.BendsLeft);
                        _views.Add(effect.EffectId, boss);
                    }
                    if (effect.Kind == EffectKind.Tentacle) continue; // Rooted, and it keeps bending the way it rose.
                    if (_bossHealth.TryGetValue(effect.EffectId, out int before) && effect.Health < before && boss.Boss != null)
                        boss.Boss.Hit();
                    _bossHealth[effect.EffectId] = effect.Health;
                    var stands = new Vector3(effect.Position.X, effect.Position.Y, 0);
                    if (boss.Boss == null) boss.Root.transform.position = stands;
                    else if (Stands(effect.Kind)) boss.Boss.WalkTo(stands);
                    FaceNearestGoblin(boss, effect, snapshot);
                    continue;
                }
                if (EffectState.HasHealth(effect.Kind))
                {
                    _listed.Add(effect.EffectId);
                    if (!_views.TryGetValue(effect.EffectId, out View box))
                    {
                        box = CreateBox(effect);
                        if (effect.Kind == EffectKind.Turret) Range(box.Root.transform, effect, snapshot);
                        _views.Add(effect.EffectId, box);
                    }
                    int most = effect.Kind == EffectKind.Wall ? _abilities.ShieldWall.Health : _abilities.ScrapTurret.Health;
                    if (effect.Kind == EffectKind.Wall && box.Drawn && _looks.ShieldWallBroken != null)
                        box.Picture.sprite = effect.Health * 2 <= most ? _looks.ShieldWallBroken : _looks.ShieldWall;
                    Color whole = box.Drawn ? Color.white : effect.Kind == EffectKind.Wall ? WallColor : TurretColor;
                    box.Picture.color = Color.Lerp(BrokenColor, whole, (float)effect.Health / most);
                    if (box.Gun != null) box.Gun.color = box.Picture.color;
                    continue;
                }
                if (!_projectiles.TryGetValue(effect.DefinitionId, out ProjectileDefinition definition)) continue;
                _listed.Add(effect.EffectId);
                if (!_views.TryGetValue(effect.EffectId, out View view))
                {
                    view = Create(effect, definition);
                    _views.Add(effect.EffectId, view);
                }
                if (view.Picture != null) view.Picture.color = effect.Armed ? Color.white : UnarmedTint;
                if (effect.Kind == EffectKind.Mine) view.Disc.gameObject.SetActive(effect.Armed);
            }
            // After the effects: a Decoy is made in the snapshot that hides its goblin, so it takes the facing seen before.
            foreach (MovementState movement in snapshot.Movement) _facing[movement.ActorId] = movement.Facing;
            foreach (CharacterState character in snapshot.Characters) _heroes[character.ActorId] = character.CharacterId;
            _gone.Clear();
            foreach (ulong id in _views.Keys) if (!_listed.Contains(id)) _gone.Add(id);
            foreach (ulong id in _gone)
            {
                View view = _views[id];
                _views.Remove(id);
                _bossHealth.Remove(id);
                // A boss plays its Death clip first and removes itself.
                if (view.Boss != null) view.Boss.Die();
                else Destroy(view.Root);
            }
        }

        /// <summary>
        /// A boss struck at <paramref name="at"/> (4.5.7, 4.5.8): the boss nearest to it plays its Attack clip, facing
        /// the spot. False when no boss is drawn; otherwise <paramref name="from"/> is where its shot leaves.
        /// </summary>
        public bool PlayBossAttack(Vector2Data at, out Vector3 from)
        {
            from = default;
            BossView nearest = null;
            float best = float.PositiveInfinity;
            var target = new Vector3(at.X, at.Y, 0);
            foreach (View view in _views.Values)
            {
                if (view.Boss == null) continue;
                float distance = (view.Root.transform.position - target).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = view.Boss;
                from = view.Root.transform.position;
            }
            if (nearest == null) return false;
            if (at.X != from.x) nearest.Face(at.X < from.x); // A tentacle strikes from its own root and keeps its side.
            nearest.Attack();
            return true;
        }

        public void Dispose()
        {
            foreach (View view in _views.Values) Destroy(view.Root);
            _views.Clear();
            if (_disc != null)
            {
                Destroy(_disc.texture);
                Destroy(_disc);
            }
            _disc = null;
            if (_box != null)
            {
                Destroy(_box.texture);
                Destroy(_box);
            }
            _box = null;
            if (_ring != null)
            {
                Destroy(_ring.texture);
                Destroy(_ring);
            }
            _ring = null;
        }

        /// <summary>How far a turret shoots, for both teams to see.</summary>
        private void Range(Transform turret, EffectState effect, GameStateSnapshot snapshot)
        {
            TeamId team = TeamLabel.Of(snapshot.Players, effect.OwnerActorId) ?? TeamId.None;
            Color color = TeamColors.Pick(team, team == TeamId.TeamA ? GoblinTeamA : team == TeamId.TeamB ? GoblinTeamB : GoblinNoTeam);
            float range = _abilities.ScrapTurret.Range;
            SpriteRenderer ring = Picture(turret, "Range", _ring ??= CreateRing(), 1);
            ring.transform.localScale = Vector3.one * (range * 2);
            ring.color = new Color(color.r, color.g, color.b, 0.75f);
            Disc(turret, range, new Color(color.r, color.g, color.b, 0.07f), 0);
        }

        /// <summary>A white dashed circle one unit across.</summary>
        private static Sprite CreateRing()
        {
            const int size = 512, dashes = 40;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var from = new Vector2(x + 0.5f - size / 2f, y + 0.5f - size / 2f);
                float line = Mathf.Clamp01(2.2f - Mathf.Abs(from.magnitude - (size / 2f - 3)));
                bool dash = Mathf.Repeat(Mathf.Atan2(from.y, from.x) / (2 * Mathf.PI) * dashes, 1) < 0.6f;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(dash ? line * 255 : 0));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>
        /// A boss's picture at its native size, standing at the bottom of its box, or placed by its pivot
        /// (dragon; the octopus's face, behind the level; a tentacle's root under the sea), playing its clips; a tinted box of its size when its clips are missing.
        /// </summary>
        private View CreateBoss(EffectState effect)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            BossProfile profile = _environment.BossOf(effect.Kind);
            Vector2 size = profile != null ? new Vector2(profile.Width, profile.Height)
                : TentacleBox;
            BossClips clips = effect.Kind switch
            {
                EffectKind.SmallBoss => _looks.SmallBoss,
                EffectKind.LargeBoss => _looks.LargeBoss,
                EffectKind.Octopus => _looks.Octopus,
                _ => _looks.Tentacle
            };
            if (clips == null || !clips.Complete)
            {
                SpriteRenderer box = Picture(root.transform, "Picture", _box ??= CreateBox(), 10);
                box.transform.localScale = new Vector3(size.x, size.y, 1);
                box.color = BossColor;
                return new View(root, null, box, null, false);
            }
            SpriteRenderer picture = Picture(root.transform, "Picture", null, 10);
            if (Stands(effect.Kind)) picture.transform.localPosition = new Vector3(0, -size.y / 2, 0);
            picture.gameObject.AddComponent<Animator>();
            var boss = root.AddComponent<BossView>();
            if (effect.Kind == EffectKind.Octopus)
            {
                picture.sortingLayerName = BackgroundLayer;
                picture.sortingOrder = BackgroundOrder;
            }
            float pace = 1;
            if (effect.Kind == EffectKind.Tentacle)
            {
                picture.sortingOrder = TentacleOrder;
                pace = UnityEngine.Random.Range(0.8f, 1.1f);
            }
            boss.Begin(clips, picture, turns: effect.Kind != EffectKind.Octopus, pace);
            return new View(root, null, picture, null, true, boss);
        }

        private static bool Stands(EffectKind kind) => kind == EffectKind.SmallBoss;

        /// <summary>The art faces right; it turns to the goblin nearest to it.</summary>
        private static void FaceNearestGoblin(View view, EffectState effect, GameStateSnapshot snapshot)
        {
            if (view.Boss == null) return;
            float best = float.PositiveInfinity, x = effect.Position.X;
            bool left = false;
            foreach (MovementState goblin in snapshot.Movement)
            {
                float distance = new Vector2(goblin.Position.X - x, goblin.Position.Y - effect.Position.Y).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                left = goblin.Position.X < x;
            }
            if (!float.IsPositiveInfinity(best)) view.Boss.Face(left);
        }

        private View CreateBox(EffectState effect)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            bool wall = effect.Kind == EffectKind.Wall;
            Vector2 size = wall
                ? new Vector2(_abilities.ShieldWall.Width, _abilities.ShieldWall.Height)
                : Vector2.one * _abilities.ScrapTurret.Size;
            Sprite art = wall ? _looks.ShieldWall : _looks.ScrapTurret;
            if (art == null || art.bounds.max.y <= 0)
            {
                SpriteRenderer box = Picture(root.transform, "Picture", _box ??= CreateBox(), 10);
                box.transform.localScale = new Vector3(size.x, size.y, 1);
                return new View(root, null, box, null, false);
            }
            // The picture's pivot is where it stands; its top reaches the box's top.
            float scale = size.y / art.bounds.max.y;
            SpriteRenderer picture = Picture(root.transform, "Picture", art, 10);
            picture.transform.localPosition = new Vector3(0, -size.y / 2, 0);
            picture.transform.localScale = Vector3.one * scale;
            SpriteRenderer gun = null;
            if (effect.Kind == EffectKind.Turret && _looks.ScrapTurretGun != null)
            {
                gun = Picture(root.transform, "Gun", _looks.ScrapTurretGun, 11);
                gun.transform.localPosition = new Vector3(0, size.y * (TurretGunHeight - 0.5f), 0);
                gun.transform.localScale = Vector3.one * scale;
            }
            return new View(root, null, picture, gun, true);
        }

        private static SpriteRenderer Picture(Transform parent, string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var picture = go.AddComponent<SpriteRenderer>();
            picture.sprite = sprite;
            picture.sortingLayerName = SortingLayer;
            picture.sortingOrder = order;
            return picture;
        }

        private View CreateDecoy(EffectState effect, GameStateSnapshot snapshot)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            bool left = _facing.TryGetValue(effect.OwnerActorId, out Facing facing) && facing == Facing.Left;
            TeamId team = TeamLabel.Of(snapshot.Players, effect.OwnerActorId) ?? TeamId.None;
            Color color = TeamColors.Pick(team, team == TeamId.TeamA ? GoblinTeamA : team == TeamId.TeamB ? GoblinTeamB : GoblinNoTeam);
            GoblinRig rigPrefab = _heroLooks != null && _heroes.TryGetValue(effect.OwnerActorId, out string hero)
                ? _heroLooks.RigOf(hero) : null;
            if (rigPrefab != null)
            {
                GoblinRig rig = UnityEngine.Object.Instantiate(rigPrefab, root.transform);
                rig.transform.localPosition = new Vector3(0, -_abilities.Vanish.DecoyHeight / 2, 0);
                rig.Face(left ? Facing.Left : Facing.Right);
                rig.Paint(color, 1);
                rig.Show(GoblinClip.Idle);
                return new View(root, null, null, null, false);
            }
            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = new Vector3(_abilities.Vanish.DecoyWidth * (left ? -1 : 1), _abilities.Vanish.DecoyHeight, 1);
            SpriteRenderer body = Square(visual.transform, "Body", color, 0);
            SpriteRenderer eye = Square(visual.transform, "Eye", GoblinEye, 1);
            eye.transform.localPosition = GoblinEyePosition;
            eye.transform.localScale = new Vector3(GoblinEyeSize.x, GoblinEyeSize.y, 1);
            return new View(root, null, body, null, false);
        }

        private SpriteRenderer Square(Transform parent, string name, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var square = go.AddComponent<SpriteRenderer>();
            square.sprite = _box ??= CreateBox();
            square.color = color;
            square.sortingLayerName = CharacterLayer;
            square.sortingOrder = order;
            return square;
        }

        /// <summary>A white square one unit across.</summary>
        private static Sprite CreateBox()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1);
        }

        private View Create(EffectState effect, ProjectileDefinition definition)
        {
            var root = new GameObject($"{effect.Kind} {effect.EffectId}");
            root.transform.SetParent(_parent, false);
            root.transform.position = new Vector3(effect.Position.X, effect.Position.Y, 0);
            bool mine = effect.Kind == EffectKind.Mine;
            float radius = mine ? definition.Mine?.TriggerRadius ?? 0 : definition.Zone?.Radius ?? 0;
            SpriteRenderer disc = Disc(root.transform, radius, mine ? TriggerColor : GlueColor, mine ? 5 : 0);
            SpriteRenderer picture = null;
            if (mine)
            {
                var go = new GameObject("Picture");
                go.transform.SetParent(root.transform, false);
                picture = go.AddComponent<SpriteRenderer>();
                picture.sortingLayerName = SortingLayer;
                picture.sortingOrder = 10;
                picture.sprite = _library.PictureOf(_placedBy.TryGetValue(effect.DefinitionId, out string weaponId) ? weaponId : null);
                if (picture.sprite != null && picture.sprite.bounds.size.y > 0)
                    go.transform.localScale = Vector3.one * (MineSize / picture.sprite.bounds.size.y);
            }
            return new View(root, disc, picture, null, false);
        }

        private SpriteRenderer Disc(Transform parent, float radius, Color color, int order)
        {
            var go = new GameObject("Disc");
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * (radius * 2);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = _disc ??= CreateDisc();
            renderer.color = color;
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = order;
            return renderer;
        }

        /// <summary>A white disc one unit across with a soft edge.</summary>
        private static Sprite CreateDisc()
        {
            var texture = new Texture2D(DiscPixels, DiscPixels, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[DiscPixels * DiscPixels];
            float half = DiscPixels / 2f;
            for (int y = 0; y < DiscPixels; y++)
            for (int x = 0; x < DiscPixels; x++)
            {
                float distance = new Vector2(x + 0.5f - half, y + 0.5f - half).magnitude / half;
                byte alpha = (byte)(Mathf.Clamp01((1 - distance) * 8) * 255);
                pixels[y * DiscPixels + x] = new Color32(255, 255, 255, alpha);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, DiscPixels, DiscPixels), new Vector2(0.5f, 0.5f), DiscPixels);
        }

        private static void Destroy(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }

        private readonly struct View
        {
            public readonly GameObject Root;
            public readonly SpriteRenderer Disc;
            public readonly SpriteRenderer Picture;
            public readonly SpriteRenderer Gun;
            /// <summary>The picture is art, not a tinted box.</summary>
            public readonly bool Drawn;
            /// <summary>A boss's clips; null for anything else.</summary>
            public readonly BossView Boss;

            public View(GameObject root, SpriteRenderer disc, SpriteRenderer picture, SpriteRenderer gun, bool drawn,
                BossView boss = null)
            {
                Root = root; Disc = disc; Picture = picture; Gun = gun; Drawn = drawn; Boss = boss;
            }
        }
    }
}
