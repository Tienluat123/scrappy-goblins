# Project structure and naming conventions

This is the agreed source/content organization for Scrappy Goblins. It is not
the final module dependency graph. Interface contracts and assembly boundaries
will be designed in step 3; no gameplay skeletons or `.asmdef` files are needed
for this folder setup.

## Repository layout

```text
scrappy-goblins/
├── ScrappyGoblins/          Unity project for client and dedicated match server
│   ├── Assets/
│   ├── Packages/
│   └── ProjectSettings/
├── backend/
│   ├── nakama/              Backend service configuration
│   └── modules/             Nakama server-side modules
├── docs/
│   ├── game-design/
│   ├── technical-design/
│   ├── specifications/
│   ├── asset-list/
│   └── testing/
├── scripts/
│   ├── build/
│   └── deployment/
└── .github/workflows/       Reserved for later automation; no workflow added
```

Keep the accepted Unity folder name `ScrappyGoblins/`. Paths using `game/` or
`~/Developer/` in earlier examples are illustrative; use the actual clone path.
All developers use Unity **6000.6.12f1** and the pinned package baseline in the
manifest and lock file.

## Unity Assets layout

```text
Assets/
├── _Game/
│   ├── Core/
│   │   ├── Match/
│   │   ├── Turn/
│   │   ├── Round/
│   │   └── Common/
│   ├── Gameplay/
│   │   └── Characters/, Energy/, Combat/, Weapons/, Terrain/, Inventory/,
│   │       Crafting/, Abilities/, Environment/, AI/
│   ├── Online/
│   │   └── Networking/, MatchServer/, Nakama/
│   ├── Presentation/
│   │   └── UI/, Camera/, Animation/, Audio/, VFX/
│   ├── Content/
│   │   ├── Characters/     Bruiser/, Tinkerer/, Sneak/, Shared/
│   │   ├── Weapons/        Light/, Heavy/, Tools/
│   │   ├── Arenas/         Shared/
│   │   ├── Items/          Scrap/, SupplyCrate/, GoldChest/
│   │   ├── Environment/    Boss/, Meteor/, PowerRing/
│   │   ├── UI/             Icons/, Fonts/, Textures/, Prefabs/
│   │   ├── Audio/          Music/, SFX/
│   │   ├── VFX/
│   │   └── GameData/       Characters/, Weapons/, Recipes/, Match/, Events/
│   ├── Scenes/
│   │   └── Bootstrap/, Menus/, Arenas/, Sandbox/
│   ├── Settings/
│   │   └── Input/, Rendering/, Networking/, BuildProfiles/
│   └── Tests/
│       └── EditMode/, PlayMode/
├── ThirdParty/
├── Scenes/                 Unused template scene; excluded from build lists
├── Settings/               Existing URP assets; input moved into _Game/Settings/Input
└── DefaultNetworkPrefabs.asset
```

## Responsibilities and placement

| Area | Responsibility | Main owner |
| --- | --- | --- |
| Core | Match, turn, round, and game-flow coordination | Khoa; Luật defines/reviews the game rules |
| Gameplay | Character mechanics, combat, Energy, terrain, inventory/crafting, abilities, AI | Khoa |
| Online | Network adapters/synchronization, match-server bootstrap, Nakama client integration | Khôi |
| Presentation | UI/camera controllers and visual/audio feedback code | Luật and team |
| Content | Prefabs, sprites, clips, audio, effects assets, and configuration data assets | Team |
| Scenes | Application/menu/arena scenes and integration sandboxes | Luật and team |
| Settings | Shared technical configuration assets | Team |
| Tests | Edit Mode and Play Mode test code when implementation starts | Team |
| ThirdParty | Manually imported external assets/plugins | Team |

- Keep gameplay logic in its feature folder. Put network synchronization code
  in Online and visual/audio response code in Presentation.
- Store character/weapon prefab, sprite, and animation-clip assets in Content;
  store their controlling code in Gameplay or Presentation as appropriate.
- `Content/GameData/` holds data assets. Their C# definitions belong to the
  feature that owns them.
- Keep `Core/Common/` limited to small shared types/contracts. Do not turn it
  into a general collection of managers or unrelated helpers.
- Nakama Unity SDK and other Package Manager dependencies remain in Packages;
  do not copy a second SDK into ThirdParty.
- Create folders for specific weapons, arenas, or events when their design is
  agreed. The current folders are organizational placeholders, not implemented
  systems or a finalized assembly architecture.
- Agree on one active editor for a shared scene/prefab at a time. Develop
  isolated features in sandboxes and integrate through task branches and PRs.
  Assign the concrete base/sandbox scene owners when those scenes are created
  at step 2.8.

## Naming and namespaces

PascalCase applies to Unity folders, with the intentional `_Game` root exception.
Repository infrastructure folders retain their lowercase/kebab-case names.

| Item | Convention | Example |
| --- | --- | --- |
| Unity folder | PascalCase | `MatchServer` |
| C# file and class | PascalCase; matching names for Unity components | `GoblinMovement.cs`, `GoblinMovement` |
| Method | PascalCase | `ConsumeEnergy()` |
| Private field | `_camelCase` | `_currentEnergy` |
| Scene | PascalCase segments; underscore may qualify purpose | `Arena_Prototype` |
| Prefab | PascalCase segments for type and identity | `Goblin_Bruiser.prefab` |
| Sprite | Object, state, optional frame | `Bruiser_Idle_01.png` |
| Animation clip | Object and action | `Bruiser_Jump.anim` |
| Audio | Type and effect | `SFX_Explosion.wav` |
| ScriptableObject asset | Data type and identity | `Weapon_Rocket.asset` |

Use lowercase file extensions to match the agreed LFS patterns. Use
`ScrappyGoblins` as the root namespace, followed by the code's responsibility:

```text
ScrappyGoblins.Core
ScrappyGoblins.Gameplay.Characters
ScrappyGoblins.Gameplay.Combat
ScrappyGoblins.Gameplay.Terrain
ScrappyGoblins.Online.Networking
ScrappyGoblins.Online.MatchServer
ScrappyGoblins.Online.Nakama
ScrappyGoblins.Presentation.UI
ScrappyGoblins.Presentation.Camera
```

Namespaces are a convention for future code; folders do not assign them
automatically. Prefer descriptive class names such as `GoblinCameraController`
over generic names that overlap with Unity or SDK types. If a namespace
overlaps with an SDK namespace, use an explicit alias or `global::` qualification
when implementing the affected code. Final assembly/dependency decisions remain
part of Module & Interface Contract.

## Metadata and empty folders

Let Unity generate folder `.meta` files and commit them with the folders' real
contents. Keep existing GUIDs when moving assets by using the Unity Editor or
moving each asset together with its metadata.

Place an empty `.gitkeep` in each empty leaf folder so Git can recreate the
directory on clone. This is a placeholder convention, not a script or a special
Git feature. Remove that placeholder when the directory gets real content.
Parent folders with tracked descendants do not need extra placeholders.

The initial setup intentionally does not add global Scripts, Managers, Misc,
Resources, Plugins, or StreamingAssets folders. Add specialized locations only
when a concrete feature needs them.

## References

- [Unity: organizing your project](https://unity.com/how-to/organizing-your-project)
- [Unity: asset metadata, GUIDs, and empty folders](https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/import-assets/asset-metadata)
