# Base scenes and development sandboxes

Step 2.8 follows the team agreement of 2026-12-10. Use Unity **6000.6.12f1**,
project folder `ScrappyGoblins/`, and branch `chore/SET-003-unity-setup`.
These scenes contain technical placeholders; they do not implement the game
flow, gameplay, authentication, networking, or a match server.

## Scene ownership and entry points

All scenes below are under `ScrappyGoblins/Assets/_Game/Scenes/`.

| Scene path | Purpose | Owner |
| --- | --- | --- |
| Bootstrap/Bootstrap.unity | Application/service entry-point placeholders | Luật, coordinating service work with Khôi |
| Menus/Login.unity | Login UI placeholder | Luật |
| Menus/MainMenu.unity | Main menu UI placeholder | Luật |
| Menus/Lobby.unity | Lobby UI placeholder | Luật, coordinating network work with Khôi |
| Arenas/Arena_Prototype.unity | Shared arena for integrating accepted systems | Luật is integration owner; team contributes |
| Menus/Results.unity | Results UI placeholder | Luật |
| Sandbox/Sandbox_Movement.unity | Movement, physics, pickup and future Energy/input work | Khoa |
| Sandbox/Sandbox_Combat.unity | Projectile physics and future aiming/damage work | Khoa |
| Sandbox/Sandbox_Terrain.unity | Terrain/collider prototype workspace | Khoa |
| Sandbox/Sandbox_Network.unity | Client/server synchronization workspace | Khôi |
| Sandbox/Sandbox_UI.unity | HUD, backpack, crafting and pause UI workspace | Luật |

Open the relevant sandbox directly for feature development. Coordinate before
editing a shared scene or prefab. Work in task branches and review changes
before Luật integrates a system into Arena_Prototype. Ownership does not
introduce new tasks, scope, or a deadline change; submission remains
**2026-12-23**.

## Common scene configuration

Each scene has one Main Camera tagged MainCamera, with an orthographic
projection, position (0,0,-10), size 10, and background #A8B9C5. Each has one
Global Light 2D: white, intensity 1, blend style 0, targeting Default plus all ten
custom sorting layers. The camera uses the existing URP Renderer2D settings.

Square and circle placeholder sprites live in `Content/Arenas/Shared/`.
Their importer uses 64 pixels per unit, so a unit-scale sprite is one world
unit. World sprites use URP's existing Sprite-Lit-Default material. There is no
production art or pixel-perfect camera setup.

Terrain/pickup body placeholders use BoxCollider2D; projectiles use
CircleCollider2D. Player-layer test characters use vertical CapsuleCollider2D
(size 0.8×1.2) with PlayerNoFriction (friction 0, bounce 0) from
`Settings/Physics/PlayerNoFriction.physicsMaterial2D`. This is a movement
prototype starting point; Khoa will tune it with the movement controller.

TestPlayer, TestShooter, and TestTarget keep their root scale at (1,1,1).
Their SpriteRenderer is on a child named Visual, scaled to preserve the original
appearance. Collider dimensions are set explicitly on the root; FirePoint is a
sibling of Visual, so its future aiming/weapon children inherit no nonuniform
root stretch. FirePoint's existing world position is preserved. Dynamic test objects have mass 1, gravity scale 1,
interpolation enabled, and frozen Z rotation. Projectiles use continuous
collision detection; players and pickups use discrete detection.

## Base scenes

Bootstrap contains `[Application]/AppRoot` and `[Services]/SessionService`,
`NakamaService`, and `SceneLoader`. These are empty organizational GameObjects.
No persistent services, scene transitions, or DontDestroyOnLoad behavior are
implemented. Starting Bootstrap therefore does not advance to Login yet.

Login, MainMenu, Lobby, and Results have one Canvas and one EventSystem each.
Canvas uses Screen Space Overlay and Scale With Screen Size at 1920×1080,
Match Width Or Height 0.5, reference pixels per unit 100. Each EventSystem uses
InputSystemUIInputModule with persistent references to the shared
`GameInputActions` UI map. The asset is not globally auto-enabled; UI modules
enable their explicit UI actions, while Gameplay remains off until a controller
owns its input context (see [input policy](project-settings.md#input-context-ownership-khoas-review)). The prototype buttons have no permanent click
handlers; temporary verification listeners are not saved.

Arena_Prototype contains:

```text
Main Camera
Global Light 2D
[World]
  Terrain
    Ground_Left
    Ground_Right
    Ground_Center
    Platform_Center
[SpawnPoints]
  Spawn_A1
  Spawn_A2
  Spawn_B1
  Spawn_B2
[Boundaries]
  KillBoundary_Bottom
[Gameplay]
  Characters
  Projectiles
  Pickups
  Interactables
  Hazards
[Presentation]
  VFX
```

| Terrain object | Position | Scale |
| --- | --- | --- |
| Ground_Left | (-10,-5,0) | (12,4,1) |
| Ground_Right | (10,-5,0) | (12,4,1) |
| Ground_Center | (0,-6,0) | (8,2,1) |
| Platform_Center | (0,0,0) | (8,1,1) |

Terrain is tagged Terrain and uses Terrain physics/sorting layers, color
#927C60, and static, non-trigger colliders. It is not destructible yet.
Spawn positions are A1 (-13,-2,0), A2 (-7,-2,0), B1 (13,-2,0), B2 (7,-2,0).
No characters are spawned by the arena.

The bottom boundary is at (0,-9,0), physics layer Boundary, with a 100×1
BoxCollider2D trigger. It extends beyond both sides of the placeholder terrain.
There is no death/cleanup handler yet. A finite trigger does not define the
final out-of-bounds rule for arbitrarily distant objects.

## Sandboxes

- Movement: TestPlayer, Ground, Wall, Platform, TestPickup with CollectTrigger,
  and PlayerSpawn. TestPlayer falls naturally; there is no movement controller.
- Combat: TestShooter with child FirePoint, TestTarget, Ground, Wall, and a
  dynamic TestProjectile. The initial projectile drops onto TestTarget; there
  is no firing, damage, or explosion handler.
- Terrain: static TestTerrain, a dynamic TestPlayer, and TestProjectile. No
  texture mask, terrain destruction, digging, or collider regeneration exists.
- Network: Ground, four spawn points, and empty NetworkManager/ServerBootstrap
  objects. No NGO components, IP/port settings, Nakama connection, or server
  startup behavior is attached.
- UI: HUD with PlayerHealthPanel, RoundTimerPanel, WindIndicator, EnergyBar,
  PowerBar, ScrapCounter, WeaponSlots; plus BackpackPanel, CraftingPanel, and
  PausePanel. The three overlay panels start inactive. Values and buttons are
  visual placeholders and do not read or change gameplay state.

### Pickup collision setup

TestPickup has a Dynamic Rigidbody2D and non-trigger BoxCollider2D on the
Pickup layer. Only that BoxCollider2D excludes Player via its Layer Overrides.
CollectTrigger is a child on Pickup with CircleCollider2D.isTrigger enabled;
it has no separate Rigidbody2D. Its collider excludes every layer except Player,
with callback/capture masks limited to Player and layer-override priority 1. The root body
therefore rests on Terrain without physically blocking Player, while the child
trigger can detect Player. No collection or Scrap rewards are implemented.

## Build Scene Lists

The global list is the shared client list, with all six scenes enabled:

| Index | Scene |
| --- | --- |
| 0 | Bootstrap |
| 1 | Login |
| 2 | MainMenu |
| 3 | Lobby |
| 4 | Arena_Prototype |
| 5 | Results |

Client_Windows, Client_macOS, and Client_Linux have their scene-list override
disabled and inherit this list. Server_Linux overrides the list with only
Arena_Prototype at index 0. The server entry point is provisional pending
NET-002; there is no automatic server initialization in this scene.

Existing backend choices and Player Settings overrides remain unchanged:
Windows/macOS clients use Mono, Linux client uses IL2CPP, and Linux server uses
Mono. Sandbox scenes are excluded from all four shipping profile lists.
SampleScene remains as an unused template asset outside `_Game/Scenes`, but is
removed from the global/profile scene lists. URP template assets stay intact.
No executable is built or deployed during this step.

## Verification and publication

See [scene verification evidence](../testing/scene-setup-verification.md) for
runtime checks, results, and their limits. Temporary authoring and smoke-test
scripts are removed after verification. No temporary component should remain
in the saved scene files.

Scene assets, `.unity.meta`, sprite assets/metadata, Build Profile changes, and
documentation are published together in step 2.9. SET-003 through SET-006 stay
In Progress until that review stage; SET-007 covers subsequent team/fresh-clone
verification.
