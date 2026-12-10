# Agreed projectile interactions

Team decision for the initial prototype, 2026-12-10. These are gameplay rules
for later implementation. Step 2.7 configures the physics matrix and input;
it does not create projectile behavior or damage code.

| Target | Agreed projectile response |
| --- | --- |
| Player | Solid contact can trigger the projectile impact/explosion; team damage rules are handled separately. |
| Terrain | Impact/explosion, with terrain destruction controlled by weapon/gameplay rules. |
| Another projectile | Pass through; projectile–projectile collision is disabled. |
| Boss body | Impact/explosion against the solid boss collider. |
| Physical meteor | Impact/explosion against the solid meteor collider. Meteor destruction is not required by this initial rule. |
| Effect zone, such as a power ring | Pass through the zone trigger; do not detonate just because it was entered. |
| Supply crate | Can be destroyed and spill its loot. A crate may release its loot only once. |
| Gold chest | Cannot be destroyed or opened by projectiles. Players must approach and interact to obtain its contents. |
| Scrap or other collectible loot | Pass through; no direct projectile collision with pickups. |
| Arena boundary | Permit boundary contact so future projectile lifetime/cleanup logic can handle it. |

A protected gold chest does not block explosions from affecting nearby terrain
or players. Whether a shot impacts the chest collider or passes through it must
be specified in the weapon/collider implementation; chest invulnerability must
not suppress the rest of the explosion. The layer matrix permits
Projectile–Interactable contact for both crate types; components and collider
filters implement the distinction.

Likewise, Projectile–Hazard contact is enabled at layer level to support solid
boss/meteor hits. An effect-zone trigger must be filtered or ignored by the
projectile impact handler. A generic "explode on every collider/trigger"
implementation would violate the agreed rule.

One projectile may resolve its explosion only once, even if several collisions
arrive during the same physics step. The authoritative match server decides
impact, damage, terrain changes, and crate loot. Client effects reflect the
server result. Implementation details and acceptance tests belong to the
combat, environment, interactable, and networking tasks.
