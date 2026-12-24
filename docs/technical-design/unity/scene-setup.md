# Base Scenes và Sandbox Scenes

Cấu hình 7 base scene và 5 sandbox trong `ScrappyGoblins/`, dùng Unity **6000.3.30f1 LTS**. Các scene nền tảng chứa UI và đối tượng mẫu.

## Phân công và cách mở scene

Cả 12 scene nằm trong `ScrappyGoblins/Assets/_Game/Scenes/`:

| Đường dẫn scene | Mục đích | Phụ trách |
| --- | --- | --- |
| Bootstrap/Bootstrap.unity | Chuẩn bị điểm khởi chạy ứng dụng và dịch vụ | Luật, phối hợp với Khôi về dịch vụ |
| Menus/Login.unity | Giao diện đăng nhập mẫu | Luật |
| Menus/MainMenu.unity | Menu chính mẫu | Luật |
| Menus/Lobby.unity | Giao diện lobby mẫu | Luật, phối hợp với Khôi về mạng |
| Arenas/Arena_Prototype.unity | Arena chung để tích hợp hệ thống đã được review | Luật phụ trách tích hợp, cả nhóm đóng góp |
| Arenas/Arena_Desert.unity | Màn 1, Sa mạc; màn mặc định và là màn duy nhất Dedicated Server đang dùng | Luật |
| Arenas/Arena_Sea.unity | Màn 2, Biển; chọn được khi chơi local | Luật |
| Arenas/Arena_Volcano.unity | Màn 3, Núi lửa; chọn được khi chơi local | Luật |
| Arenas/Arena_Tutorial.unity | Bãi tập của phần hướng dẫn, mở bằng nút TUTORIAL; không nằm trong danh sách màn | Luật |
| Menus/Results.unity | Giao diện kết quả mẫu | Luật |
| Sandbox/Sandbox_Movement.unity | Thử movement, vật lý, pickup và bổ sung Energy/input sau này | Khoa |
| Sandbox/Sandbox_Combat.unity | Thử vật lý đạn, sau đó bổ sung ngắm và sát thương | Khoa |
| Sandbox/Sandbox_Terrain.unity | Thử địa hình và collider | Khoa |
| Sandbox/Sandbox_Network.unity | Thử đồng bộ Client/Server | Khôi |
| Sandbox/Sandbox_UI.unity | Thử HUD, backpack, crafting và pause UI | Luật |

Khi phát triển tính năng, mở trực tiếp sandbox tương ứng. Trước khi sửa scene hoặc prefab chung cần trao đổi, làm trên task branch và review rồi phối hợp để Luật tích hợp vào Arena_Prototype.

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

## Dựng và kiểm tra một màn

Mỗi màn là một scene trong `Scenes/Arenas/`, tên scene trùng `Arena ID` của hai installer trên `[Gameplay]`. Hình do [scripts/levels](../../../scripts/levels/README.md) vẽ ra.

`TerrainAuthoring` trên terrain của màn nhận:

- `Shape`: hình dùng cho luật. 1 pixel là một ô đất (16 px/u), trong suốt là không khí, đúng màu RGB (48,44,56) là đất bất hoại, màu khác là đất phá được.
- `Colors`: hình người chơi thấy, kích thước là bội số nguyên của `Shape` và phải bật Read/Write. Đổi hình này không đổi luật.
- `Blast Scale`: độ mềm của đất, nhân bán kính phá đất của vụ nổ. Sa mạc dùng 1,4, Biển 1, Núi lửa 0,7.

Nền nhiều lớp dùng `ParallaxLayer`, `Distance` càng lớn thì lớp càng xa. `SkyDrift` cho mây và mặt trời trôi dần, `AmbientMotion` lặp lại một chuyển động nhẹ như sóng, đèn hải đăng hay ánh dung nham; cả hai chỉ để nhìn. Lớp cát lún, nước và dung nham nằm ở Sorting Layer Foreground, che chân đất và vực. Khi thủy triều dâng, phần Environment nâng `Foreground_Water`; vực giữ nguyên chỗ vì nước chỉ làm mất máu.

Thời tiết nằm trong `[World]/Weather`, mỗi màn một prefab `Weather_Desert`, `Weather_Sea` hoặc `Weather_Volcano`; trong scene chỉ gán thêm `Camera`. `WeatherView` nhận round và gió từ `ClientPresentationRoot`: ô X, Y, Z của `Density` và `Drift` là mức nhẹ, vừa, mạnh, `Stage Rounds` là round bắt đầu mức vừa và mạnh. Phần này chỉ để nhìn, không đổi gió hay damage, và không chạy trên Dedicated Server.

Riêng `Arena_Tutorial` chỉ chơi offline nên không có `OnlineArenaInstaller`, thời tiết và `[Level]`. `TutorialDirector` trên `[Gameplay]` giữ chỗ đứng của từng bài trong `[Lessons]`; thứ tự và lời hướng dẫn nằm ở `TutorialLessons.cs`. Số `Stage` là số được lưu trong `TutorialProgressData`, nên không đổi số của bài đã có. `Stage` 3 (nhặt đồ) và 4 (chế tạo) đang để trống, chờ #47 và #48.

Nút TRAINING mở màn luyện tập trên chính ba màn chơi. `OfflineArenaInstaller` thêm `TrainingDirector` khi phiên là `Training`: người chơi có mọi vũ khí và Energy không cạn, bia đứng yên, mất máu nhưng không chết và tự hồi sau 3 giây. Không có loot, sự kiện màn, checkpoint hoặc tiến trình được lưu. Đổi nhân vật trong trận sẽ nạp lại màn.

`Background_Scenery` vẽ vách hang và phần trang trí phía sau như xương sườn robot, cột buồm, xích. Hình tối màu này không va chạm; chỉ phần trong `Shape` là đất.

`ArenaLayout` trên `[Level]` giữ điểm Scrap, điểm rương, vị trí Gold Chest, vùng sạt lở, mực nước sau từng lần thủy triều và lịch sự kiện. Các điểm xếp theo cặp: một ở nửa trái, một ở nửa phải; 1v1 và 2v2 đều dùng cả 24 điểm Scrap. Component này chỉ là dữ liệu, chưa tự sinh đồ hay sự kiện.

Sau khi sửa màn, chạy **Scrappy Goblins > Validate Open Arena**. Công cụ kiểm tra tham chiếu, đất bất hoại, biên, điểm xuất phát, điểm loot, độ công bằng giữa hai đội, thủy triều và lịch sự kiện. Test `LVL001` và `LVL002` chạy cùng kiểm tra đó cho ba màn.

Để chọn được màn mới khi chơi local, thêm scene vào Global Scene List và `ArenaScenes`/`ArenaNames` trong `MenuSessionController`. Chơi online vẫn dùng Sa mạc cho đến khi phòng chờ có phần chọn màn.

## Sandbox Scenes

| Sandbox | Nội dung hiện có | Phần chưa triển khai |
| --- | --- | --- |
| Movement | TestPlayer có GoblinMotor, Ground, Wall, Platform, TestPickup cùng CollectTrigger, PlayerSpawn, AbyssZone; `[MovementSandbox]` ghép service GP-001 offline với input UI-001, lượt tạm mở/đóng bằng nút debug | Quyền theo lượt và đọc state thật của GP-004 |
| Combat | TestShooter với FirePoint, TestTarget, Ground, Wall và TestProjectile Dynamic rơi vào TestTarget | Bắn, sát thương và nổ |
| Terrain | TestTerrain dựng mask từ `Content/Arenas/Sandbox/TerrainShape_Sandbox.png` (16 px/u, đáy và một cột bất hoại), collider theo chunk và hình hiển thị từ mask; TestPlayer có `GoblinMotor` (Digger). `TerrainSandbox` trên `[TestObjects]` dựng dịch vụ GP-001/GP-003 offline sau input UI-001 với lượt giả: A/D đi và quay mặt, mũi tên chỉnh góc, F đào qua dispatcher và trừ Energy; chuột trái thay cho vụ nổ theo bán kính Scrap Bomb. TestProjectile | Projectile chưa tự nổ (GP-002) |
| Network | Ground, bốn spawn point, GameObject trống NetworkManager và ServerBootstrap | NGO component, IP/port, kết nối Nakama và khởi chạy server |
| UI | HUD gồm PlayerHealthPanel, RoundTimerPanel, WindIndicator, EnergyBar, PowerBar, ScrapCounter, WeaponSlots; thêm BackpackPanel, CraftingPanel và PausePanel | Đọc hoặc thay đổi gameplay state |

Ba panel Backpack, Crafting và Pause ban đầu tắt. Giá trị và button trong Sandbox_UI đều là giao diện mẫu.

### Collider của pickup

TestPickup có Rigidbody2D Dynamic và BoxCollider2D không phải trigger trên layer Pickup. Chỉ BoxCollider2D này loại Player bằng Layer Overrides. Object con CollectTrigger cũng dùng Pickup với CircleCollider2D bật Is Trigger và không có Rigidbody2D riêng.

CollectTrigger loại mọi layer trừ Player, giới hạn Contact Capture và Callback Layer ở Player, Layer Override Priority 1. Nhờ vậy thân pickup nằm trên Terrain mà không cản Player, còn trigger con phát hiện Player đi vào. Chưa có xử lý nhặt đồ hoặc cộng Scrap.

## Danh sách scene trong bản build

Global Scene List là danh sách chung cho Client, cả mười scene đều bật:

| Index | Scene |
| --- | --- |
| 0 | MainMenu |
| 1 | Bootstrap |
| 2 | Login |
| 3 | Lobby |
| 4 | Arena_Prototype |
| 5 | Arena_Desert |
| 6 | Arena_Sea |
| 7 | Arena_Volcano |
| 8 | Results |
| 9 | Arena_Tutorial |

Từ M02-TEST-002, MainMenu đứng ở index 0 vì Bootstrap chưa có script nạp scene tiếp theo nên bản build client dừng ở màn hình trống; khi Bootstrap có luồng Bootstrap → Login → MainMenu thì đưa Bootstrap trở lại index 0. Client_Windows, Client_macOS và Client_Linux tắt Override Global Scene List để dùng danh sách chung. Server_Linux bật override và chỉ có Arena_Desert ở index 0. Server_Linux khởi động qua `DedicatedServerBootstrap` (NET-002, xem [dedicated-server-setup.md](dedicated-server-setup.md)) mà không sửa scene arena.

Giữ Player Settings override và backend đã chọn: Client Windows/macOS dùng Mono, Client Linux dùng IL2CPP, Server Linux dùng Mono. Năm sandbox không nằm trong danh sách build của cả bốn profile. SampleScene vẫn là asset template ngoài `_Game/Scenes` nhưng đã bỏ khỏi các danh sách build, URP asset của template giữ nguyên.

## Kiểm tra scene

[Biên bản kiểm tra](../../testing/scene-setup-verification.md) ghi kết quả theo ngày, Editor và giới hạn kiểm thử. Scene lưu không giữ component hoặc script smoke test tạm.
