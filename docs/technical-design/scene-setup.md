# Base Scenes và Sandbox Scenes

Bước 2.8 theo quyết định nhóm ngày 10/12/2026, ban đầu tạo trên Unity 6000.6.12f1, nay chuyển mục tiêu sang **6000.3.30f1 LTS**, project `ScrappyGoblins/` và branch setup `chore/SET-003-unity-setup`. Các scene mới có đối tượng mẫu để chuẩn bị phát triển, chưa triển khai luồng game, gameplay, đăng nhập, networking hoặc match server.

Cả 11 scene và GUID được giữ nguyên, xác nhận lại trên Unity 6.3 tiếp tục theo [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7).

## Phân công và cách mở scene

Cả 11 scene nằm trong `ScrappyGoblins/Assets/_Game/Scenes/`:

| Đường dẫn scene | Mục đích | Phụ trách |
| --- | --- | --- |
| Bootstrap/Bootstrap.unity | Chuẩn bị điểm khởi chạy ứng dụng và dịch vụ | Luật, phối hợp với Khôi về dịch vụ |
| Menus/Login.unity | Giao diện đăng nhập mẫu | Luật |
| Menus/MainMenu.unity | Menu chính mẫu | Luật |
| Menus/Lobby.unity | Giao diện lobby mẫu | Luật, phối hợp với Khôi về mạng |
| Arenas/Arena_Prototype.unity | Arena chung để tích hợp hệ thống đã được review | Luật phụ trách tích hợp, cả nhóm đóng góp |
| Menus/Results.unity | Giao diện kết quả mẫu | Luật |
| Sandbox/Sandbox_Movement.unity | Thử movement, vật lý, pickup và bổ sung Energy/input sau này | Khoa |
| Sandbox/Sandbox_Combat.unity | Thử vật lý đạn, sau đó bổ sung ngắm và sát thương | Khoa |
| Sandbox/Sandbox_Terrain.unity | Thử địa hình và collider | Khoa |
| Sandbox/Sandbox_Network.unity | Thử đồng bộ Client/Server | Khôi |
| Sandbox/Sandbox_UI.unity | Thử HUD, backpack, crafting và pause UI | Luật |

Khi phát triển tính năng, mở trực tiếp sandbox tương ứng. Trước khi sửa scene hoặc prefab chung cần trao đổi, làm trên task branch và review rồi phối hợp để Luật tích hợp vào Arena_Prototype. Phân công này không thêm task hay đổi phạm vi, deadline nộp vẫn là **23/12/2026**.

## Cấu hình chung

Mỗi scene có một Main Camera với tag MainCamera, chế độ Orthographic, vị trí (0,0,-10), Size 10 và màu nền #A8B9C5. Global Light 2D có màu trắng, Intensity 1, Blend Style 0, chiếu sáng Default cùng cả mười Sorting Layer tùy chỉnh. Camera dùng Renderer2D hiện có của URP.

Sprite vuông và tròn mẫu nằm trong `Content/Arenas/Shared/`, import ở 64 Pixels Per Unit để sprite có scale 1 tương ứng một đơn vị thế giới. Sprite trong thế giới dùng Sprite-Lit-Default của URP, chưa có art chính thức hoặc Pixel Perfect Camera.

Terrain và thân pickup dùng BoxCollider2D, đạn dùng CircleCollider2D. Nhân vật thử trên layer Player dùng CapsuleCollider2D thẳng đứng kích thước 0.8×1.2 với vật liệu PlayerNoFriction tại `Settings/Physics/PlayerNoFriction.physicsMaterial2D`, Friction 0 và Bounce 0. Đây là cấu hình khởi đầu để Khoa điều chỉnh cùng movement controller.

TestPlayer, TestShooter và TestTarget giữ root scale (1,1,1), SpriteRenderer chuyển vào object con Visual và được chỉnh scale để giữ hình dáng cũ. Collider đặt kích thước trực tiếp trên root. FirePoint cùng cấp với Visual, giữ vị trí thế giới cũ và tránh truyền scale không đều sang phần ngắm hoặc vũ khí sau này. Các đối tượng Dynamic có Mass 1, Gravity Scale 1, bật Interpolation và khóa xoay Z. Đạn dùng Continuous Collision Detection, Player và Pickup dùng Discrete.

## Base Scenes

Bootstrap có `[Application]/AppRoot` cùng `[Services]/SessionService`, `NakamaService`, `SceneLoader`. Đây là GameObject trống để tổ chức scene, chưa có dịch vụ chạy xuyên scene, chuyển scene hay DontDestroyOnLoad. Chạy Bootstrap hiện chưa tự chuyển sang Login.

Login, MainMenu, Lobby và Results mỗi scene có một Canvas và một EventSystem. Canvas dùng Screen Space Overlay, Scale With Screen Size ở 1920×1080, Match Width Or Height 0.5 và Reference Pixels Per Unit 100. EventSystem dùng InputSystemUIInputModule với tham chiếu đã lưu tới map UI của `GameInputActions`.

Asset input không tự bật toàn cục. UI module bật các UI actions được gán riêng, Gameplay vẫn tắt cho đến khi có controller điều phối theo [quyền điều phối input](project-settings.md#quyền-điều-phối-input). Button mẫu chưa gán xử lý click cố định, listener kiểm tra tạm không được lưu vào scene.

Arena_Prototype có cấu trúc:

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

| Terrain Object | Position | Scale |
| --- | --- | --- |
| Ground_Left | (-10,-5,0) | (12,4,1) |
| Ground_Right | (10,-5,0) | (12,4,1) |
| Ground_Center | (0,-6,0) | (8,2,1) |
| Platform_Center | (0,0,0) | (8,1,1) |

Terrain dùng tag Terrain, Physics Layer và Sorting Layer Terrain, màu #927C60, collider Static không phải trigger. Địa hình chưa phá hủy được. Spawn_A1 ở (-13,-2,0), A2 ở (-7,-2,0), B1 ở (13,-2,0), B2 ở (7,-2,0), arena chưa tự sinh nhân vật.

KillBoundary_Bottom ở (0,-9,0), dùng layer Boundary và BoxCollider2D dạng trigger kích thước 100×1, mở rộng qua hai bên địa hình mẫu. Chưa có handler xử lý chết hoặc dọn đối tượng. Trigger có giới hạn này chưa phải luật hoàn chỉnh cho mọi trường hợp đi quá xa bản đồ.

## Sandbox Scenes

| Sandbox | Nội dung hiện có | Phần chưa triển khai |
| --- | --- | --- |
| Movement | TestPlayer, Ground, Wall, Platform, TestPickup cùng CollectTrigger, PlayerSpawn; TestPlayer rơi tự nhiên | Movement controller |
| Combat | TestShooter với FirePoint, TestTarget, Ground, Wall và TestProjectile Dynamic rơi vào TestTarget | Bắn, sát thương và nổ |
| Terrain | TestTerrain Static, TestPlayer Dynamic và TestProjectile | Texture mask, phá địa hình, đào và tái tạo collider |
| Network | Ground, bốn spawn point, GameObject trống NetworkManager và ServerBootstrap | NGO component, IP/port, kết nối Nakama và khởi chạy server |
| UI | HUD gồm PlayerHealthPanel, RoundTimerPanel, WindIndicator, EnergyBar, PowerBar, ScrapCounter, WeaponSlots; thêm BackpackPanel, CraftingPanel và PausePanel | Đọc hoặc thay đổi gameplay state |

Ba panel Backpack, Crafting và Pause ban đầu tắt. Giá trị và button trong Sandbox_UI đều là giao diện mẫu.

### Collider của pickup

TestPickup có Rigidbody2D Dynamic và BoxCollider2D không phải trigger trên layer Pickup. Chỉ BoxCollider2D này loại Player bằng Layer Overrides. Object con CollectTrigger cũng dùng Pickup với CircleCollider2D bật Is Trigger và không có Rigidbody2D riêng.

CollectTrigger loại mọi layer trừ Player, giới hạn Contact Capture và Callback Layer ở Player, Layer Override Priority 1. Nhờ vậy thân pickup nằm trên Terrain mà không cản Player, còn trigger con phát hiện Player đi vào. Chưa có xử lý nhặt đồ hoặc cộng Scrap.

## Danh sách scene trong bản build

Global Scene List là danh sách chung cho Client, cả sáu scene đều bật:

| Index | Scene |
| --- | --- |
| 0 | Bootstrap |
| 1 | Login |
| 2 | MainMenu |
| 3 | Lobby |
| 4 | Arena_Prototype |
| 5 | Results |

Client_Windows, Client_macOS và Client_Linux tắt Override Global Scene List để dùng danh sách chung. Server_Linux bật override và chỉ có Arena_Prototype ở index 0. Server_Linux khởi động qua `DedicatedServerBootstrap` (NET-002, xem [dedicated-server-setup.md](dedicated-server-setup.md)) mà không sửa scene arena.

Giữ Player Settings override và backend đã chọn: Client Windows/macOS dùng Mono, Client Linux dùng IL2CPP, Server Linux dùng Mono. Năm sandbox không nằm trong danh sách build của cả bốn profile. SampleScene vẫn là asset template ngoài `_Game/Scenes` nhưng đã bỏ khỏi các danh sách build, URP asset của template giữ nguyên. Bước này chưa build hoặc triển khai executable.

## Kiểm tra và đưa lên GitHub

[Biên bản kiểm tra scene](../testing/scene-setup-verification.md) ghi kết quả chạy và giới hạn kiểm thử. Các script tạo scene, smoke test và `.meta` tạm đã được xóa sau kiểm tra, không giữ component tạm trong scene đã lưu.

Scene asset, `.unity.meta`, sprite cùng metadata, Build Profile và tài liệu được đưa chung lên GitHub ở bước 2.9. SET-003 đến SET-006 chỉ được nghiệm thu sau review và merge, còn SET-007 theo dõi việc kiểm tra bản clone trên máy cả nhóm ở bước 2.10.
