# Scene setup verification — step 2.8

Verified locally on 2026-12-10 in Unity **6000.6.12f1** on Luật's macOS machine.
The completed Editor/Play Mode verification recorded **117 unique passing
checks**, with no remaining failures or recorded runtime errors. Saved-file
checks also passed. No client/server executable was built.

## Scene and asset checks

- All 11 scenes exist at the paths in the [scene guide](../technical-design/scene-setup.md),
  each with Unity-generated `.unity.meta`; asset GUIDs are unique.
- Every scene opens and starts in Play Mode with one orthographic Main Camera
  and one Global Light 2D covering Default plus the ten custom sorting layers.
- No saved GameObject has a missing script or a reference to the temporary
  authoring/smoke-test scripts.
- The five UI scenes each have one EventSystem, a correctly configured Canvas
  Scaler, and persistent UI action references to GameInputActions.
- The global scene list contains six base scenes with Bootstrap at index 0.
  Three client profiles inherit it. Server_Linux overrides it with only
  Arena_Prototype. Sandbox scenes and SampleScene are excluded.
- The four profiles retain their previous Player Settings/backend overrides.
  Physics, Time, Tags/Layers, rendering, and Player configuration from step 2.7
  remain unchanged.

## Physics and pickup results

Checks ran against the saved Movement/Combat scenes in Play Mode. Objects were
repositioned temporarily during the run; those changes and probes were not
saved into the scenes.

| ID | Runtime observation | Result |
| --- | --- | --- |
| CFG-01 | TestPlayer falls onto Ground; contact is reported and its resting height matches the collider surfaces. | Pass |
| CFG-02 | Repositioned TestPlayer falls onto Platform and rests at the expected height. | Pass |
| CFG-03 | A test copy of the projectile falls onto Ground and reports contact. | Pass |
| CFG-04 | The scene's TestProjectile falls onto TestTarget and reports contact. | Pass |
| CFG-05 | Two overlapping projectile copies remain coincident without a contact or separation response. | Pass |
| CFG-06 | TestPlayer passes through a temporary Decoration-layer collider and reaches Ground without Decoration contact. | Pass |
| CFG-07 | TestPlayer passes the pickup body without a blocking collision. | Pass |
| CFG-08 | TestPickup falls onto Ground and rests on it with a physical contact. | Pass |
| Pickup trigger | CollectTrigger receives OnTriggerEnter2D with a Player while the pickup body does not block that Player. | Pass |

For manual reproduction, open Sandbox_Movement or Sandbox_Combat and use Play
Mode. Reposition the relevant Rigidbody2D above the target collider for each
case. Do not save Play Mode verification positions as the scene's initial
layout. Contact/trigger callback probes are temporary verification tools, not
collection, damage, movement, or explosion implementations.

## Input and UI results

Gameplay binding checks used an isolated copy of GameInputActions with
synthetic Keyboard/Mouse devices. Queued input events were processed by Unity's
Input System. The source asset and UI definitions were not rewritten.

- Move: A = -1, D = +1.
- Aim: Up = +1, Down = -1.
- Jump, Dig, Ability, Backpack, Crafting, EndTurn, and Pause respond to their
  agreed keyboard bindings.
- Fire receives one performed event on the Space press and one canceled event
  on its release. No charge-power logic is implemented or tested.
- PointerPosition, PointerDelta, middle-button CameraPan, and scroll-Y
  CameraZoom return their expected values.

Login, MainMenu, Lobby, Results, and Sandbox_UI were each checked through their
actual EventSystem/InputSystemUIInputModule: move the synthetic pointer onto
PrimaryButton, press/release the left button, navigate to SecondaryButton using
the keyboard, and press Enter. Temporary onClick listeners confirmed mouse and
keyboard activation; the listeners are absent from the saved scenes.

The initial UI test reused an unchanged pointer position between identically
positioned menu buttons and failed three clicks. Repeating the test with an
explicit pointer move into each new scene's button passed all five scenes. No
scene configuration or gameplay handler was changed for that retry.

This verifies the configured actions and UI event path with simulated devices.
It does not replace testing with real hardware or on Khoa's/Khôi's computers.

## Rendering results

The active URP camera rendered the prototype arena into a render texture.
Temporary overlapping SpriteRenderers with the real Sprite-Lit-Default
material verified the order Background → Terrain → Characters → Effects →
WorldUI using sampled rendered colors. Turning Global Light 2D intensity from
1 to 0 darkened the lit sprite as expected; intensity was restored afterward.
Temporary rendering objects were not saved.

Arena and Sandbox_UI captures were visually inspected locally. They show the
requested terrain geometry and placeholder HUD without missing materials or
unintended panel overlap. These previews and raw machine reports remain outside
the repository; the actual source assets and this verification record are kept.

## Cleanup and limits

Temporary scene-authoring, contact/trigger, input, and UI verification code is
removed with its `.meta` files after verification. No temporary components were
serialized into scenes. Filled scene/content folders no longer need their
`.gitkeep` placeholder. Unity-generated Logs/Library files stay ignored.

The arena boundary is a 100×1 trigger at (0,-9,0), with no kill handler. Scene
transition logic, character controls, destructible terrain, firing/explosions,
collection rewards, backend sessions, and server authority remain later tasks.
The Server_Linux scene entry point remains provisional for NET-002.

Publication/review is step 2.9; clean-clone and three-machine verification is
step 2.10. No extra task or deadline change was introduced.

## Khoa review corrections — 2026-12-10

The follow-up run passed **83 Editor/Play Mode checks**, with no remaining
failures or recorded runtime errors. All 11 scenes started; all five UI scenes
passed mouse click, keyboard navigation, and Submit checks using synthetic
devices after Project-wide Actions registration was removed. Gameplay remained
disabled at startup in every scene, while explicit UI bindings still worked.
The shared action definition, GUID, and bindings are unchanged; the first
gameplay controller must explicitly own and switch input contexts.

The four Player-layer test characters across Movement, Combat, and Terrain now
have unit-scale roots, separate Visual children, and 0.8×1.2 vertical capsules
with zero-friction/zero-bounce material. FirePoint's world position is preserved
and its root no longer applies nonuniform stretch. These are prototype collider
defaults, not a completed movement or aiming implementation.

CFG-01–08 and the pickup Player callback passed again with the revised character
colliders. CollectTrigger did not report Terrain or a temporary Boundary trigger
while the pickup fell/rested on Ground; its contact and callback filters are
limited to Player. A Terrain-layer raycast skipped the pickup and boundary
triggers. The global Queries Hit Triggers flag remains enabled. Future queries
must use an explicit target mask/contact filter.

An additional wall test applied a horizontal force of 50 to TestPlayer while
touching Wall. The capsule contacted Wall, slid down, and reached Ground rather
than hanging on the wall. This checks the prototype collider/material behavior;
it is not a substitute for tuning movement on slopes, seams, corners, or over
the network.

Rendered sorting order and Lit response passed again. The global layer matrix
was not changed: same-layer policies must be revisited and tested before adding
moving debris, stacking crates, or moving hazard interactions, as documented in
the Project Settings guide. No new feature task or gameplay controller was added.

Temporary review setup/contact/input/UI scripts and metadata were removed again;
no helper component was saved into a scene. The original 117-check result above
records the initial foundation; this 83-check follow-up validates the changed
configuration and relevant regressions.
