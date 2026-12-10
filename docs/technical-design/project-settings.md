# Shared Unity project settings

Baseline for step 2.7, agreed on 2026-12-10. Use Unity **6000.6.12f1** and
open the project in `ScrappyGoblins/`. Commit these settings with their assets
and metadata during step 2.9. Physics values and controls are prototype defaults
that can be tuned after gameplay experiments.

## Player, Editor, Time, and Physics 2D

| Setting | Value |
| --- | --- |
| Company / product / version | GoblinTrio / Scrappy Goblins / 0.1.0 |
| Desktop presentation | Windowed, 1280 × 720, resizable, run in background |
| Input handling | Input System Package (New) |
| Unsafe code | Off |
| Color space / API compatibility | Preserve template configuration |
| Serialization / metadata | Force Text / Visible Meta Files |
| Editor behavior / script line endings | 2D / Unix LF |
| Enter Play Mode | Domain reload and scene reload enabled |
| Fixed timestep | 0.02 s (50 physics steps per simulated second) |
| Maximum timestep / time scale / particle timestep | 0.3333333 s / 1 / 0.03 s |
| Physics 2D gravity | (0, -9.81) |
| Velocity / position iterations | 8 / 3 |
| Simulation mode / default material | Fixed Update / None |
| Queries hit triggers / start in colliders | On / On |
| Reuse collision callbacks / auto sync transforms | On / Off |

The template had domain reload disabled. The shared baseline explicitly enables
both reloads to avoid carrying static state between Play sessions. Physics tick
and network tick are separate; the network tick rate remains a networking task.
HUD reference resolution is planned as 1920 × 1080 (16:9); no HUD Canvas is
created during this settings step.

## Tags, physics layers, and collision policy

Keep Unity's built-in `Player` tag. Custom tags are `Terrain`, `Projectile`,
`Pickup`, `Hazard`, and `Interactable`. Team identity belongs in gameplay data,
not in separate physics layers or tags.

| Index | Physics layer | Intended objects |
| --- | --- | --- |
| 8 | Player | Goblin bodies |
| 9 | Terrain | Ground and destructible terrain |
| 10 | Projectile | Fired projectiles, rockets, and bombs |
| 11 | Pickup | Scrap and collectible loot |
| 12 | Hazard | Boss, meteor, and danger-zone colliders |
| 13 | Interactable | Supply crates and gold chests |
| 14 | Boundary | Arena bounds and fall/kill zones |
| 15 | Decoration | Nonphysical decoration |

The matrix is symmetric. The following 17 unordered pairs are enabled:

| Layer | Enabled partners, listing each pair once |
| --- | --- |
| Player | Player, Terrain, Projectile, Pickup, Hazard, Interactable, Boundary |
| Terrain | Projectile, Pickup, Hazard, Interactable |
| Projectile | Hazard, Interactable, Boundary |
| Pickup | Boundary |
| Hazard | Boundary |
| Interactable | Boundary |

All other pairs among layers 8–15 are disabled. Decoration ignores all 32
physics layers. Other interactions involving built-in or unused layers retain
the previous defaults.

Terrain–Terrain, Hazard–Hazard, and Interactable–Interactable remain disabled
for the current static placeholders. This is not a blanket rule for future
moving objects. Before introducing dynamic terrain debris, define whether it
uses a separate debris layer or enable/test Terrain–Terrain contacts. Before
stacking crates, enable/test Interactable–Interactable contacts or use a more
specific layer policy. Decide moving hazard interactions from their gameplay
rules. Validate collision, resting/stacking, spawn overlap, and server physics
in the corresponding prototypes before changing the shared matrix. No moving
debris, stacked crates, or new physics layers are introduced in this PR.

The matrix permits contact; it does not implement damage, collection, chest
rules, or friendly fire. See the
[agreed projectile interactions](../game-design/projectile-interactions.md).

The Movement sandbox pickup has a physical collider that rests on terrain and
excludes Player, plus a CollectTrigger that excludes every layer except Player
and captures/calls back only Player contacts. Filtering is per collider, not on
the shared Rigidbody2D, so the body can still contact Terrain and Boundary.
Future collection handlers should additionally verify the Player/team/component
identity before awarding loot.

Queries Hit Triggers remains enabled globally. Every gameplay raycast/overlap
must supply its intended LayerMask; ground/terrain queries use Terrain and a
ContactFilter2D with useTriggers=false where needed. Do not use unmasked queries
for ground/aim tests or toggle the global query flag around individual queries.
Pickup triggers and boundary triggers are not physical terrain targets.
Projectile filtering must distinguish solid hazards from effect-zone triggers.
No colliders, collision handlers, or damage systems are created in step 2.7.

## Sorting and rendering

Preserve `Default` with ID 0, then append these sorting layers in order:

```text
Background
BackgroundDetails
Terrain
WorldObjects
Characters
Weapons
Projectiles
Effects
Foreground
WorldUI
```

Sorting layers control drawing order and are independent of physics layers.
The main HUD can use a separate Canvas.

Keep the template URP assets in `Assets/Settings/`. All six quality levels
reference the existing Universal Render Pipeline asset, which uses Renderer2D.
The global Graphics pipeline slot can remain empty because the quality-level
pipeline override supplies URP. The template camera is orthographic.

Do not add Pixel Perfect Camera or change HDR/post-processing for this baseline.
New scenes in step 2.8 must configure their Global Light 2D target sorting layers;
the template light's Default-only mask does not automatically light new layers.

## Shared Input Actions

The template Input Actions asset is moved with its existing `.meta` to:

```text
Assets/_Game/Settings/Input/GameInputActions.inputactions
```

The GUID stays `2bcd2660ca9b64942af0de543d8d7100`; explicit UI Input Module
references continue to resolve. There is one shared actions definition asset. The former
Player map becomes Gameplay. The template UI map and control schemes are
preserved. Gameplay currently targets keyboard and mouse.

| Gameplay action | Type | Binding |
| --- | --- | --- |
| Move | Value / Axis | 1D Axis: A negative, D positive |
| Jump | Button | W |
| Aim | Value / Axis | 1D Axis: Down negative, Up positive |
| Fire | Button | Space |
| Dig | Button | F |
| Ability | Button | Q |
| Backpack | Button | B |
| Crafting | Button | C |
| EndTurn | Button | Enter |
| CameraPan | Button | Middle mouse button |
| CameraZoom | Value / Axis | Mouse scroll Y |
| Pause | Button | Escape |
| PointerPosition | Value / Vector2 | Mouse position |
| PointerDelta | Value / Vector2 | Mouse delta |

Fire has no Hold interaction. Gameplay will measure press duration and fire on
release so a short tap can still produce a low-power shot. CameraPan is the
pan activation button; PointerDelta supplies motion. These are bindings only;
no movement, aiming, charge, or camera controller is implemented here.

### Input context ownership (Khoa's review)

GameInputActions is deliberately **not registered as Project-wide Actions**.
Registering it there auto-enables every map at startup in this Input System
version, allowing the same Enter/Escape/W/A/D input to reach gameplay and UI.
`InputSystem.actions` is therefore null by design; obtain the asset through an
explicit serialized reference or a configured PlayerInput. The asset GUID and
all bindings are unchanged. Existing UI Input Modules reference the asset and
UI actions directly, so menus work without global registration. Gameplay stays
disabled in all foundation scenes until an actual input owner enables it.

The first input controller must own the context before accepting commands:

| Context | Gameplay | Interactive UI |
| --- | --- | --- |
| Login, menus, lobby, results | Disabled | UI module/map enabled |
| Active character control | Enabled | Menu navigation/Submit disabled; HUD may remain visible |
| Pause, backpack, crafting, text entry | Disabled | UI module/map enabled; UI/Cancel available |
| Server / no local input owner | Disabled | No local interactive UI input |

Use a single coordinator to switch these contexts. In character-control context,
disable the menu UI module/map (or explicitly gate its interactive actions);
rendering the HUD does not require accepting menu input. In menu context, enable
UI before waiting for Cancel. Escape must have one context-dependent handler:
Pause opens UI during gameplay; UI/Cancel closes it while gameplay is disabled.
A map cancellation caused by disabling a context is not a shot-release command;
abort/reset charging on a context change instead of firing.

Do not call Enable on the whole shared asset, or let separate controllers
independently toggle it. A future local-player controller should own an input
instance and coordinate its UI module with the same instance, rather than
disabling an asset still used by another UI owner. There is no input controller,
scene transition, or pause/backpack implementation in this foundation PR.

UI retains the template's Navigate, Submit, Cancel, Point, Click, ScrollWheel,
MiddleClick, RightClick, TrackedDevicePosition, and TrackedDeviceOrientation
actions. Future controllers must gate Gameplay while typing or interacting
with menus. UI/Cancel must remain available when Gameplay is disabled so that
Escape can still close the UI. Existing gamepad/touch/XR control schemes do not
yet imply gameplay support for those devices.

## Build Profiles

Profiles are stored in `Assets/_Game/Settings/BuildProfiles/` and have their own
Player Settings overrides. Updating global Player Settings later requires
checking these profile overrides as well.

| Profile | Platform | Initial scripting backend |
| --- | --- | --- |
| Client_Windows | Windows desktop | Mono |
| Client_macOS | macOS desktop | Mono |
| Client_Linux | Linux desktop | IL2CPP |
| Server_Linux | Linux Dedicated Server | Mono |

These choices match the installed build modules on the setup machine. In
particular, Linux client support is installed for IL2CPP; Windows support is
installed for Mono. Teammates building a profile must install its matching
module and any platform compiler/toolchain requirements.

The active macOS target remains unchanged. Step 2.8 now configures the global
list with six base scenes and lets all three clients inherit it; Server_Linux
overrides it with Arena_Prototype only. Sandbox scenes and SampleScene are
excluded. See [scene setup](scene-setup.md). No player/server build, backend
startup, or deployment is performed during foundation setup;
creating Server_Linux does not implement an authoritative server. Unity enables
Multiplayer Roles when preparing the client/server profiles; both role stripping
lists remain empty, so no game components are stripped by custom rules yet.

## Verification and remaining work

On 2026-12-10, native Editor verification passed for product identity, desktop
presentation, Editor/Time/Physics settings, tags/layers, all collision pairs,
sorting order, Input Actions, URP, and four profile assets. The saved per-profile
Player Settings deserialized correctly. SampleScene entered and exited Play Mode
with URP active and no errors recorded by the verification session. The UI map
and control schemes are unchanged, the moved input GUID is intact, serialized
collision masks match the policy, and unrelated URP/scene assets are unchanged.

This verifies the configuration and template-scene startup. Actual collision
behavior, input consumers, new-scene lighting, server/client builds, and tests
on all three computers require the later scene, prototype, and environment
verification tasks. Temporary setup scripts are removed from Assets afterward.

## References

- [Unity 6000.6: creating Build Profiles](https://docs.unity.com/en-us/engine/6000.6/script-reference/unityeditor/build/profile/buildprofile/createbuildprofile)
- [Unity: Physics 2D settings](https://docs.unity3d.com/6000.0/Documentation/Manual/class-Physics2DManager.html)
