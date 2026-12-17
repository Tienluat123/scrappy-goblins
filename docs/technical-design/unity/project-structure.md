# Cấu trúc project và quy ước đặt tên

Cấu trúc thư mục hiện có và quy ước đặt tên của Scrappy Goblins. [Ranh giới assembly](../architecture/module-dependencies.md) phân biệt cấu trúc code dự kiến với folder hiện tại.

## Cấu trúc repository

```text
scrappy-goblins/
├── ScrappyGoblins/          Unity Project cho Client và Dedicated Match Server
│   ├── Assets/
│   ├── Packages/
│   └── ProjectSettings/
├── backend/
│   ├── nakama/              Cấu hình dịch vụ backend
│   └── modules/             Module chạy phía Nakama server
├── docs/
│   ├── game-design/
│   ├── technical-design/
│   │   ├── architecture/    Kiến trúc, trách nhiệm và dependency
│   │   ├── contracts/       Quy ước, schema và interface contracts
│   │   ├── unity/           Cấu trúc project, settings và scene
│   │   └── reviews/         Biên bản review kỹ thuật
│   ├── specifications/
│   ├── asset-list/
│   └── testing/
├── scripts/
│   ├── build/
│   └── deployment/
└── .github/workflows/       Dành cho automation sau này, chưa thêm workflow
```

Unity Project nằm trong `ScrappyGoblins/`, dùng Editor **6000.3.30f1 LTS** và package theo manifest/lock.

## Cấu trúc Assets

```text
Assets/
├── _Game/
│   ├── Shared/             Kiểu dữ liệu và interface dùng chung
│   ├── Bootstrap/          Ghép và giải phóng implementation theo chế độ chạy
│   ├── Core/
│   │   ├── Match/          MatchSettings.cs
│   │   ├── Turn/
│   │   ├── Round/
│   │   └── Common/
│   ├── Gameplay/
│   │   ├── Characters/, Energy/, Weapons/   Cấu hình thuộc từng tính năng
│   │   ├── Configuration/ PrototypePhysicsSettings.cs
│   │   └── Combat/, Terrain/, Inventory/, Crafting/, Abilities/, Environment/, AI/
│   ├── Online/
│   │   └── Networking/, MatchServer/, Nakama/
│   ├── Presentation/
│   │   └── Input/, UI/, Camera/, Environment/, Animation/, Audio/, VFX/
│   ├── Content/
│   │   ├── Characters/     Bruiser/, Tinkerer/, Sneak/, Shared/
│   │   │                  Digger/ (dự kiến)
│   │   ├── Weapons/        Light/, Heavy/, Tools/
│   │   ├── Arenas/         Shared/, Prototype/, Desert/, Sea/, Volcano/, Training/, Sandbox/
│   │   ├── Items/          Scrap/, SupplyCrate/, GoldChest/
│   │   │                  Materials/ (dự kiến cho MAT-02–07)
│   │   ├── Environment/    Boss/, Meteor/, PowerRing/
│   │   │                  TerrainCollapse/ (dự kiến)
│   │   ├── Cosmetics/      Hats/, Gravestones/
│   │   ├── UI/             Icons/, Cards/, Fonts/, Textures/, Prefabs/
│   │   ├── Audio/          Music/, SFX/
│   │   ├── VFX/
│   │   └── GameData/       Characters/, Weapons/, Projectiles/, Energy/, Physics/,
│   │                      Match/, Resources/, Recipes/, Events/
│   ├── Scenes/
│   │   └── Bootstrap/, Menus/, Arenas/, Sandbox/
│   ├── Settings/
│   │   └── Input/, Rendering/, Networking/, BuildProfiles/, Physics/
│   └── Tests/
│       └── EditMode/, PlayMode/
├── ThirdParty/
├── Scenes/                 Scene template chưa dùng, không nằm trong danh sách build
├── Settings/               URP asset của template, input đã chuyển vào _Game/Settings/Input
└── DefaultNetworkPrefabs.asset
```

Các dòng ghi dự kiến chưa tồn tại trong checkout. `Shared`, `Bootstrap` và 6 runtime `.asmdef` được tạo ở DEV-001 theo [thiết kế assembly](../architecture/module-dependencies.md#vị-trí-assembly-và-trạng-thái). `Items/Scrap/` chứa MAT-01; không tạo thêm một loại tiền Scrap.

`Gameplay/Configuration/` chỉ gom profile vật lý dùng chung cho First Playable: điều khiển, ngắm/nạp, gió, đào và Fall Damage; không nhận quyền sở hữu state của các module đó. Cấu hình riêng của Match, Character, Energy, Weapon/Projectile nằm trong folder tính năng tương ứng. Asset đặt theo mẫu `Character_Bruiser`, `Weapon_Slingshot`, `Projectile_Slingshot`, `Match_FirstPlayable`; catalog Resources là `ScrappyGoblins/GameData_FirstPlayable`.

## Đặt code và tài nguyên ở đâu

| Khu vực | Nội dung | Phụ trách chính |
| --- | --- | --- |
| Shared | Kiểu dữ liệu, command, result và interface qua ranh giới module | Luật, Khoa và Khôi review |
| Bootstrap | Ghép implementation online/offline, quản lý vòng đời composition | Luật |
| Core | Điều phối match, turn, round và luồng trận | Khoa, Luật định nghĩa và review luật |
| Gameplay | Nhân vật, combat, Energy, địa hình, inventory, crafting, ability và AI | Khoa |
| Online | Adapter mạng, đồng bộ, khởi tạo match server và tích hợp Nakama client | Khôi |
| Presentation | Code UI, camera, animation, âm thanh và hiệu ứng | Luật và cả nhóm |
| Content | Prefab, sprite, animation clip, audio, VFX và asset dữ liệu cấu hình | Cả nhóm |
| Scenes | Scene ứng dụng, menu, arena và sandbox tích hợp | Luật và cả nhóm |
| Settings | Asset cấu hình kỹ thuật dùng chung | Cả nhóm |
| Tests | Code kiểm thử Edit Mode và Play Mode khi bắt đầu triển khai | Cả nhóm |
| ThirdParty | Tài nguyên hoặc plugin ngoài được import thủ công | Cả nhóm |

Code gameplay nằm trong folder tính năng tương ứng, code đồng bộ nằm ở Online, code phản hồi hình ảnh và âm thanh nằm ở Presentation. Prefab, sprite và clip của nhân vật hoặc vũ khí nằm trong Content, còn code điều khiển thuộc Gameplay hoặc Presentation tùy trách nhiệm. `Content/GameData/` giữ asset dữ liệu, định nghĩa C# thuộc tính năng sở hữu dữ liệu đó.

`Core/Common/` hiện chỉ dành cho kiểu dữ liệu và contract nhỏ dùng chung, tránh gom mọi manager hoặc helper vào đây. Định nghĩa dùng chung sẽ chuyển sang Shared theo ranh giới assembly, không giữ hai bản. Nakama Unity SDK và các dependency từ Package Manager giữ trong Packages, không chép thêm bản SDK vào ThirdParty.

Chỉ tạo folder cho vũ khí, arena hoặc sự kiện cụ thể khi thiết kế đã thống nhất. Khi sửa scene hoặc prefab chung, nhóm trao đổi để mỗi thời điểm có một người chỉnh sửa. Thành viên phát triển trong sandbox, đưa thay đổi qua task branch và PR rồi phối hợp tích hợp theo [phân công scene](scene-setup.md).

**Folder dữ liệu dự kiến:** `Content/GameData/Abilities/` và `Content/GameData/Loot/` bổ sung cấu hình kỹ năng và loot. Mỗi cấu hình có một nguồn dùng chung cho authority và dữ liệu Client được phép đọc; UI không giữ bản cost/balance có quyền sửa riêng. Schema đề xuất tại [Shared Data Models](../contracts/shared-data-models.md#dữ-liệu-cấu-hình-cần-trao-đổi).

## Đặt tên và namespace

Folder Unity dùng PascalCase, ngoại trừ root `_Game` đã thống nhất. Folder hạ tầng của repository giữ cách đặt tên chữ thường hoặc kebab-case.

| Thành phần | Quy ước | Ví dụ |
| --- | --- | --- |
| Folder Unity | PascalCase | `MatchServer` |
| File và class C# | PascalCase, tên trùng nhau đối với Unity component | `GoblinMovement.cs`, `GoblinMovement` |
| Method | PascalCase | `ConsumeEnergy()` |
| Private field | `_camelCase` | `_currentEnergy` |
| Scene | Các phần tên dùng PascalCase, có thể thêm dấu gạch dưới để phân biệt mục đích | `Arena_Prototype` |
| Prefab | Loại đối tượng và tên định danh | `Goblin_Bruiser.prefab` |
| Sprite | Đối tượng, trạng thái và frame nếu có | `Bruiser_Idle_01.png` |
| Animation clip | Đối tượng và hành động | `Bruiser_Jump.anim` |
| Audio | Loại âm thanh và hiệu ứng | `SFX_Explosion.wav` |
| ScriptableObject asset | Loại dữ liệu và tên định danh | `Weapon_Rocket.asset` |

Đuôi file viết thường để khớp các pattern Git LFS. Namespace bắt đầu bằng `ScrappyGoblins`, sau đó là nhóm trách nhiệm của code:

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

Đây là quy ước cho code sau này, Unity không tự gán namespace theo folder. Dùng tên rõ nghĩa như `GoblinCameraController` để tránh trùng kiểu của Unity hoặc SDK. Nếu namespace trùng với SDK, dùng alias hoặc `global::` khi triển khai. Tham chiếu giữa các nhóm theo [Module Dependencies](../architecture/module-dependencies.md).

## File .meta và folder trống

Để Unity tạo `.meta` và commit cùng nội dung thật của folder. Khi chuyển asset, dùng Unity Editor hoặc chuyển cả asset lẫn `.meta` để giữ GUID và tránh mất tham chiếu.

Mỗi folder lá còn trống giữ một `.gitkeep` để Git tái tạo folder khi clone. Đây chỉ là file giữ chỗ theo quy ước, không phải script hay tính năng đặc biệt của Git. Xóa `.gitkeep` khi folder có nội dung thật, folder cha đã có nội dung được track không cần thêm file giữ chỗ.

Chỉ bổ sung folder Scripts, Managers, Misc, Resources, Plugins hoặc StreamingAssets khi có tính năng cụ thể cần dùng.

## Tài liệu tham khảo

- [Unity: tổ chức project](https://unity.com/how-to/organizing-your-project)
- [Unity: metadata, GUID và folder trống](https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/import-assets/asset-metadata)
