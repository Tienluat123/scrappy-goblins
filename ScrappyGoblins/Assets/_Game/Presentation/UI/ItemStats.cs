using System.Collections.Generic;
using System.Globalization;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Presentation.UI
{
    /// <summary>The few numbers of a weapon or skill a player compares, read from the match's own data.</summary>
    public static class ItemStats
    {
        public static string Of(FirstPlayableGameData data, string itemId)
        {
            var parts = new List<string>();
            if (itemId == AbilityIds.ScrapTurret && data.Abilities.ScrapTurret != null)
            {
                ScrapTurretProfile turret = data.Abilities.ScrapTurret;
                Add(parts, "DAMAGE", turret.Shot.DamagePerHit);
                Add(parts, "RANGE", turret.Range);
                Add(parts, "HEALTH", turret.Health);
            }
            else if (itemId == AbilityIds.ShieldWall && data.Abilities.ShieldWall != null)
                Add(parts, "HEALTH", data.Abilities.ShieldWall.Health);
            foreach (WeaponDefinition weapon in data.Weapons)
            {
                if (weapon.WeaponId != itemId) continue;
                if (weapon.Blast != null)
                {
                    Add(parts, "DAMAGE", weapon.Blast.Damage);
                    Add(parts, "RANGE", weapon.Blast.Range.Max);
                }
                if (weapon.Hook != null) Add(parts, "RANGE", weapon.Hook.Range);
                int count = weapon.ProjectilesPerShot;
                ProjectileDefinition projectile = Projectile(data, weapon.ProjectileDefinitionId);
                if (projectile?.Submunitions != null)
                {
                    count = projectile.Submunitions.Count;
                    projectile = projectile.Submunitions.Projectile;
                }
                if (projectile == null) continue;
                if (projectile.DamagePerHit > 0)
                    parts.Add("DAMAGE " + (count > 1 ? count + " × " : "") + projectile.DamagePerHit);
                if (projectile.DamageApplication == DamageApplication.Explosion) Add(parts, "BLAST", projectile.DamageRadius);
                if (projectile.Zone != null) Add(parts, "AREA", projectile.Zone.Radius);
            }
            return string.Join("   ", parts);
        }

        private static ProjectileDefinition Projectile(FirstPlayableGameData data, string id)
        {
            foreach (ProjectileDefinition projectile in data.Projectiles)
                if (projectile.ProjectileDefinitionId == id) return projectile;
            return null;
        }

        private static void Add(List<string> parts, string name, float value)
        {
            if (value > 0) parts.Add(name + " " + value.ToString("0.#", CultureInfo.InvariantCulture));
        }
    }
}
