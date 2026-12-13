# Scrappy Goblins

Scrappy Goblins is a 2D multiplayer turn-based artillery game developed by
GoblinTrio. Players control individual goblins, collect Scrap, craft weapons,
and compete in destructible arenas with simultaneous team actions.

## Technology stack

| Component | Technology |
| --- | --- |
| Game engine | Unity 6.3 LTS — **6000.3.30f1** |
| Rendering | Universal 2D / Universal Render Pipeline (URP) |
| Language | C# |
| Game networking | Netcode for GameObjects + Unity Transport |
| Backend SDK | Nakama |
| Match server target | Unity Dedicated Server on Linux |
| Version control | Git, GitHub, Git LFS |

## Development environment

- Unity Editor **6000.3.30f1**. All team members must use this exact patch version.
- Universal 2D / Universal Render Pipeline (URP).
- Git and Git LFS **3.8.1 or newer**.
- VS Code with C# / Unity support, or Rider.

The shared Unity project is in `ScrappyGoblins/`. It will be used for both the
game client and the dedicated match server.

## Open the project from a fresh clone

Install Git LFS before cloning so its filters are available:

```sh
git lfs install
git clone https://github.com/Tienluat123/scrappy-goblins.git
cd scrappy-goblins
git switch develop
git pull --ff-only origin develop
git lfs pull
```

In Unity Hub, add the existing `ScrappyGoblins/` folder and open it with
**6000.3.30f1**. Let Unity resolve packages and finish importing before entering
Play Mode. Unity 6.3 migration was merged in PR #18; use `develop` for the
accepted baseline. Record the exact commit and results in
[SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7).

For Linux server builds, install Linux Dedicated Server Build Support and the
Linux build module for the selected scripting backend. Windows Build Support
(Mono) can be added when building Windows clients from macOS.

## Package baseline

The manifest targets Unity **6000.3.30f1** and Package Manager has regenerated
its lock file in that Editor. Keep both `ScrappyGoblins/Packages/manifest.json`
and `ScrappyGoblins/Packages/packages-lock.json` in version control.
Dated Scene/Play Mode and team acceptance evidence is tracked in SET-007.

| Package | Version | Purpose |
| --- | --- | --- |
| Universal RP | 17.3.0 | 2D rendering and lighting |
| Input System | 1.20.1 | Keyboard/mouse input and gameplay actions |
| Cinemachine | 3.1.8 | Character/projectile cameras and arena framing |
| 2D Animation | 13.0.6 | 2D character animation tooling |
| 2D Sprite | 1.0.0 | Sprite importing and sprite-sheet editing |
| Unity UI | 2.0.0 | Menus, HUD, backpack, and crafting interfaces |
| Netcode for GameObjects | 2.14.0 | Authoritative GameObject networking, RPCs, and state replication |
| Unity Transport | 2.6.0 | Client/dedicated-server transport |
| Multiplayer Play Mode | 2.0.2 | Multiple local players for development |
| Multiplayer Tools | 2.2.13 | Network diagnostics and simulation tools |
| Dedicated Server | 2.0.2 | Client/server content and development workflow |
| Nakama Unity SDK | 3.23.0 | Backend authentication, lobby/matchmaking integration, and player data |
| Test Framework | 1.6.0 | Edit Mode and Play Mode test tooling |

Nakama is installed from the official Git package URL pinned to release tag
`v3.23.0`:

```text
https://github.com/heroiclabs/nakama-unity.git?path=/Packages/Nakama#v3.23.0
```

The regenerated lock records Nakama commit
`704f5da244a49d942f383965f5549420522eb8e0`. Earlier scene verification results
remain in the verification record with their original Editor version; current
Unity 6.3 scene and team acceptance evidence is tracked in SET-007. Networking
sandbox verification is documented separately in NET-001; gameplay systems remain
unimplemented. See
[local Nakama and PostgreSQL setup](docs/technical-design/unity/backend-nakama-setup.md)
for starting, checking, and persisting the local backend services (`BE-001`).

## Project organization

```text
scrappy-goblins/
├── ScrappyGoblins/       Shared Unity project: Assets, Packages, ProjectSettings
├── backend/             Reserved for Nakama configuration and server modules
├── docs/                Design, technical guides, specifications, and verification
├── scripts/             Reserved for build/deployment scripts
├── .github/             Reserved for workflows
├── .gitignore
├── .gitattributes
└── README.md
```

Game code and content live under `ScrappyGoblins/Assets/_Game/`, organized into
Core, Gameplay, Online, Presentation, Content, Scenes, Settings, and Tests.
`Assets/ThirdParty/` is reserved for manually imported external assets; Package
Manager dependencies stay in Packages. See
[project structure and naming conventions](docs/technical-design/unity/project-structure.md)
for the directory map, ownership, namespaces, and empty-folder conventions.

The template Welcome content has been removed. Existing template scenes,
URP settings and NGO's default prefab-list asset remain in place. The shared
Input Actions asset is configured under `_Game/Settings/Input/`. UI modules
reference it explicitly; it is not registered as globally auto-enabled actions.
Future gameplay controllers must own and switch input contexts as documented
in the Project Settings guide.

## Kiến trúc hệ thống

Xem [kiến trúc DES-001](docs/technical-design/architecture/architecture.md) bằng
tiếng Việt: ranh giới Client/Match Server/Nakama, danh mục module logic, nguyên
tắc phối hợp và các quyết định cần cả nhóm review. Đây là tài liệu thiết kế,
chưa phải code gameplay hoặc interface đã chốt.

Baseline Editor là Unity **6000.3.30f1 LTS**, đã được merge trong PR #18.
Xem [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7) để đối chiếu
báo cáo kiểm tra trên máy từng thành viên.

## Shared settings

See [Project Settings baseline](docs/technical-design/unity/project-settings.md) for
the Player/Editor/Physics configuration, layers, controls, rendering, and build
profiles. See [Networking environment](docs/technical-design/unity/networking-environment.md)
for the NGO/Unity Transport setup, configurable endpoints, `Sandbox_Network`
diagnostics, Nakama boundary, and multi-client / 150 ms RTT simulation workflow,
and [Dedicated Server setup](docs/technical-design/unity/dedicated-server-setup.md)
for building and running the headless match server (`NET-002`). See
[Match session](docs/technical-design/unity/match-session.md) for the
`MatchSessionManager` modes and lifecycle (`NET-003`), and
[Command routing](docs/technical-design/unity/command-routing.md) for how player
requests reach gameplay authority (`NET-004`).
The [projectile interaction decisions](docs/game-design/projectile-interactions.md)
record the team's agreed behavior for future gameplay implementation.

## Scenes and development ownership

See [base scenes and sandboxes](docs/technical-design/unity/scene-setup.md) for all 11
scene paths, scene editing ownership, placeholder behavior, and the shared client
versus dedicated-server scene lists. Luật owns Arena_Prototype integration; Khoa
uses the gameplay sandboxes and Khôi uses Sandbox_Network.

| Scene | Current foundation purpose |
| --- | --- |
| Bootstrap | Application/service entry-point placeholders |
| Login | Authentication UI placeholder |
| MainMenu | Main menu UI placeholder |
| Lobby | Lobby UI placeholder |
| Arena_Prototype | Shared gameplay integration arena |
| Results | Match results UI placeholder |
| Sandbox_Movement | Character physics and pickup experiments |
| Sandbox_Combat | Combat/projectile experiments |
| Sandbox_Terrain | Terrain prototype workspace |
| Sandbox_Network | Multiplayer prototype workspace |
| Sandbox_UI | HUD, backpack, crafting, and pause UI placeholders |

| Member | Primary responsibility |
| --- | --- |
| Nguyễn Tiến Luật | UI, game design, arena integration, and coordination |
| Trần Anh Khoa | Gameplay, movement, combat, and terrain |
| Lương Linh Khôi | Networking, backend, and dedicated server |

Develop and test in the assigned sandbox. Coordinate changes to shared scenes,
particularly Arena_Prototype, with the integration owner before editing.

The [scene verification record](docs/testing/scene-setup-verification.md) documents
117 passing local Editor/Play Mode checks on the previous Unity 6.6 baseline,
including physics, pickup triggers,
simulated input/UI events, sorting, and lighting. Three-machine/fresh-clone
verification on the accepted Unity 6.3 baseline is recorded in SET-007; older
evidence retains its original Editor version.

## Version control

- Create task branches from `develop`; submit pull requests back to `develop`.
- Commit `Assets/` with its `.meta` files, `Packages/` (including the lock file),
  and `ProjectSettings/`.
- Root `.gitignore` excludes Unity-generated content under `ScrappyGoblins/`,
  repository build artifacts, local IDE/OS files, backend runtime data, and local
  environment/key files. Example environment files remain eligible for Git.
- Root `.gitattributes` uses Git LFS for the listed artwork/source-animation,
  audio, video, and font extensions; use lowercase file extensions. Small PNG
  sprites and UI images stay in normal Git.
- Scenes, prefabs, serialized settings, source code, and `.meta` files stay in
  normal Git. After pulling changes, retrieve any missing binary assets with
  `git lfs pull`.

| Branch prefix | Use |
| --- | --- |
| main | Stable demos and releases |
| develop | Development and integration |
| feature/* | New functionality |
| fix/* | Bug fixes |
| chore/* | Setup and maintenance |
| docs/* | Documentation |

Use `type/task-id-task-name`, for example `feature/GP-001-goblin-movement`,
and reference the task in commits, for example
`feat(GP-001): implement goblin movement`. Review and test changes through a pull
request into `develop` before merging. Keep the agreed Editor patch, folder
structure, metadata, and naming conventions. Never commit generated content or
credentials.

## Project management and current stage

Tasks, milestones, and acceptance criteria are maintained in
[GitHub Issues](https://github.com/Tienluat123/scrappy-goblins/issues) and
[Scrappy Goblins — Development](https://github.com/users/Tienluat123/projects/1).
Current stage: **M-01 — Concept & Technical Setup**. The shared Unity foundation
is prepared for gameplay, networking, and backend implementation.

Scenes, controls, and data values are placeholders. Scene transitions, character
controllers, firing/explosions, destructible terrain and collection rewards have
not been implemented. Nakama and dedicated-server work is tracked separately in
BE-001 and NET-002. Bootstrap
does not automatically advance to Login; open a sandbox directly for experiments.
Build profiles are saved. Server validation on the pinned Editor is tracked in
[NET-002](https://github.com/Tienluat123/scrappy-goblins/issues/13); existing runtime
evidence uses a different Unity 6.3 patch.

## Team

**GoblinTrio** — Faculty of Information Technology, University of Science,
VNU-HCM.
