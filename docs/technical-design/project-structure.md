# Cấu trúc project và quy ước đặt tên

Tài liệu này mô tả cách nhóm tổ chức code và tài nguyên trong Scrappy Goblins. Cấu trúc thư mục đã setup ở bước 2.6, còn [ranh giới assembly của DES-001](https://github.com/Tienluat123/scrappy-goblins/issues/8) đang là thiết kế Draft của bước 3. Thư mục hiện có chưa đồng nghĩa với hệ thống đã được lập trình hoặc đã tạo `.asmdef`.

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
│   ├── specifications/
│   ├── asset-list/
│   └── testing/
├── scripts/
│   ├── build/
│   └── deployment/
└── .github/workflows/       Dành cho automation sau này, chưa thêm workflow
```

Giữ tên Unity Project là `ScrappyGoblins/`, dùng đúng vị trí clone thực tế. Các đường dẫn `game/` hoặc `~/Developer/` trong hướng dẫn cũ chỉ là minh họa. Cả nhóm dùng Unity **6000.3.30f1 LTS** và cùng package trong manifest. Unity 6.3 đã tạo lock file mới, xác nhận scene và môi trường cả nhóm tiếp tục theo [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7).

## Cấu trúc Assets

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
├── Scenes/                 Scene template chưa dùng, không nằm trong danh sách build
├── Settings/               URP asset của template, input đã chuyển vào _Game/Settings/Input
└── DefaultNetworkPrefabs.asset
```

Các folder trên là cấu trúc từ bước 2.6. Bước 2.8 đã bổ sung `Settings/Physics/` cho Physics Material của nhân vật mẫu. `Shared` và `Bootstrap` trong thiết kế assembly vẫn là đề xuất, chưa tạo thêm folder hay code theo thiết kế đó.

## Đặt code và tài nguyên ở đâu

| Khu vực | Nội dung | Phụ trách chính |
| --- | --- | --- |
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

`Core/Common/` hiện chỉ dành cho kiểu dữ liệu và contract nhỏ dùng chung, tránh gom mọi manager hoặc helper vào đây. Thiết kế Shared riêng sẽ được review trong bước 3 trước khi điều chỉnh cấu trúc. Nakama Unity SDK và các dependency từ Package Manager giữ trong Packages, không chép thêm bản SDK vào ThirdParty.

Chỉ tạo folder cho vũ khí, arena hoặc sự kiện cụ thể khi thiết kế đã thống nhất. Khi sửa scene hoặc prefab chung, nhóm trao đổi để mỗi thời điểm có một người chỉnh sửa. Thành viên phát triển trong sandbox, đưa thay đổi qua task branch và PR rồi phối hợp tích hợp theo [phân công scene](scene-setup.md).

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

Đây là quy ước cho code sau này, Unity không tự gán namespace theo folder. Dùng tên rõ nghĩa như `GoblinCameraController` để tránh trùng kiểu của Unity hoặc SDK. Nếu namespace trùng với SDK, dùng alias hoặc `global::` khi triển khai. Ranh giới assembly cuối cùng vẫn cần review ở bước Module & Interface Contract.

## File .meta và folder trống

Để Unity tạo `.meta` và commit cùng nội dung thật của folder. Khi chuyển asset, dùng Unity Editor hoặc chuyển cả asset lẫn `.meta` để giữ GUID và tránh mất tham chiếu.

Mỗi folder lá còn trống giữ một `.gitkeep` để Git tái tạo folder khi clone. Đây chỉ là file giữ chỗ theo quy ước, không phải script hay tính năng đặc biệt của Git. Xóa `.gitkeep` khi folder có nội dung thật, folder cha đã có nội dung được track không cần thêm file giữ chỗ.

Chưa tạo folder chung Scripts, Managers, Misc, Resources, Plugins hoặc StreamingAssets. Chỉ bổ sung khi có tính năng cụ thể cần dùng.

## Tài liệu tham khảo

- [Unity: tổ chức project](https://unity.com/how-to/organizing-your-project)
- [Unity: metadata, GUID và folder trống](https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/import-assets/asset-metadata)
