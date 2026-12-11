# Cấu hình Unity Project

Đây là cấu hình nền tảng nhóm chốt ở bước 2.7 ngày 10/12/2026, hiện chuyển mục tiêu sang Unity **6000.3.30f1 LTS** với project trong `ScrappyGoblins/`. Các giá trị vật lý và phím điều khiển là cấu hình ban đầu, có thể điều chỉnh sau khi thử nghiệm gameplay.

Package đã resolve trên Editor 6.3, phần xác nhận settings, Console và Build Profiles tiếp tục theo [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7).

## Player, Editor, Time và Physics 2D

| Thiết lập | Giá trị |
| --- | --- |
| Company / Product / Version | GoblinTrio / Scrappy Goblins / 0.1.0 |
| Hiển thị trên desktop | Windowed, 1280 × 720, cho đổi kích thước, chạy khi mất focus |
| Input handling | Input System Package (New) |
| Unsafe code | Off |
| Color space / API compatibility | Giữ cấu hình template |
| Serialization / Metadata | Force Text / Visible Meta Files |
| Editor behavior / Script line endings | 2D / Unix LF |
| Enter Play Mode | Bật Domain Reload và Scene Reload |
| Fixed Timestep | 0.02 s, tương đương 50 bước vật lý mỗi giây mô phỏng |
| Maximum Timestep / Time Scale / Particle Timestep | 0.3333333 s / 1 / 0.03 s |
| Physics 2D Gravity | (0, -9.81) |
| Velocity / Position Iterations | 8 / 3 |
| Simulation Mode / Default Material | Fixed Update / None |
| Queries Hit Triggers / Start In Colliders | On / On |
| Reuse Collision Callbacks / Auto Sync Transforms | On / Off |

Template ban đầu tắt Domain Reload, nhóm bật lại cả hai chế độ reload để tránh giữ biến static giữa các lần Play. Fixed Timestep chỉ quy định nhịp vật lý, còn nhịp đồng bộ mạng sẽ được xác định trong task networking. HUD dự kiến dùng độ phân giải tham chiếu 1920 × 1080 (16:9), chưa tạo Canvas trong bước 2.7.

## Tags, Physics Layers và va chạm

Giữ tag `Player` có sẵn của Unity và thêm `Terrain`, `Projectile`, `Pickup`, `Hazard`, `Interactable`. Đội của người chơi được lưu trong dữ liệu gameplay, không tách thành tag hoặc layer riêng.

| Index | Physics Layer | Đối tượng sử dụng |
| --- | --- | --- |
| 8 | Player | Thân goblin |
| 9 | Terrain | Mặt đất và địa hình có thể phá hủy |
| 10 | Projectile | Đạn, rocket và bom |
| 11 | Pickup | Scrap và vật phẩm nhặt được |
| 12 | Hazard | Collider của Boss, Meteor và vùng nguy hiểm |
| 13 | Interactable | Supply Crate và Gold Chest |
| 14 | Boundary | Biên arena và vùng rơi khỏi bản đồ |
| 15 | Decoration | Đồ trang trí không tham gia vật lý |

Collision Matrix quyết định layer nào được tương tác với nhau và có tính đối xứng. Bảng dưới ghi 17 cặp đang bật, mỗi cặp chỉ xuất hiện một lần.

| Layer | Các layer được tương tác |
| --- | --- |
| Player | Player, Terrain, Projectile, Pickup, Hazard, Interactable, Boundary |
| Terrain | Projectile, Pickup, Hazard, Interactable |
| Projectile | Hazard, Interactable, Boundary |
| Pickup | Boundary |
| Hazard | Boundary |
| Interactable | Boundary |

Các cặp còn lại trong nhóm layer 8–15 đều tắt. Decoration không tương tác với cả 32 layer, các tương tác khác liên quan đến layer mặc định hoặc chưa dùng giữ nguyên cấu hình trước đó.

Terrain–Terrain, Hazard–Hazard và Interactable–Interactable đang tắt vì các đối tượng mẫu hiện tại đứng yên. Trước khi thêm mảnh địa hình chuyển động, cần chốt layer riêng hoặc bật và kiểm tra Terrain–Terrain. Nếu xếp chồng thùng, cần kiểm tra Interactable–Interactable hoặc dùng bộ lọc cụ thể hơn. Hazard chuyển động cũng cần luật tương tác riêng. Các prototype tương ứng phải kiểm tra va chạm, trạng thái nằm yên hoặc xếp chồng, đối tượng sinh chồng nhau và vật lý trên server trước khi đổi matrix. Bản nền tảng chưa thêm các đối tượng hay layer mới này.

Matrix chỉ cho phép tiếp xúc, còn sát thương, nhặt đồ, friendly fire và hành vi của rương cần code riêng theo [quy tắc đạn đã chốt](../game-design/projectile-interactions.md).

Pickup trong Sandbox_Movement có collider thân để nằm trên Terrain nhưng loại Player khỏi va chạm. Collider con CollectTrigger chỉ nhận Player, gồm cả bộ lọc tiếp xúc và callback. Bộ lọc đặt trên từng collider, không đặt chung trên Rigidbody2D, nên thân vẫn chạm Terrain và Boundary. Khi triển khai nhặt đồ, handler cần kiểm tra thêm component và danh tính Player hoặc đội trước khi trao vật phẩm.

Giữ Queries Hit Triggers bật toàn cục. Mỗi raycast hoặc overlap phải truyền LayerMask phù hợp; kiểm tra mặt đất dùng Terrain và `ContactFilter2D.useTriggers=false` khi cần. Không dùng truy vấn thiếu mask cho mặt đất hoặc ngắm bắn, cũng không bật tắt cờ toàn cục quanh từng truy vấn. Trigger nhặt đồ và biên không phải mặt đất, còn đạn phải phân biệt Hazard dạng vật thể với vùng hiệu ứng. Bước 2.7 chỉ cấu hình, chưa tạo collider hay hệ thống xử lý sát thương.

## Sorting Layers và hiển thị

Giữ `Default` với ID 0, sau đó thêm các Sorting Layer theo thứ tự:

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

Sorting Layer quyết định thứ tự vẽ, độc lập với Physics Layer. HUD chính có thể dùng Canvas riêng.

Giữ URP asset của template trong `Assets/Settings/`. Cả sáu Quality Level dùng Universal Render Pipeline asset hiện có với Renderer2D. Ô pipeline trong Graphics có thể để trống vì từng Quality Level đã chỉ định URP, camera template dùng Orthographic.

Chưa thêm Pixel Perfect Camera hoặc đổi HDR và post-processing. Scene mới ở bước 2.8 phải đặt Target Sorting Layers của Global Light 2D vì cấu hình chỉ chiếu sáng Default của template không tự áp dụng cho layer mới.

## Input Actions dùng chung

Input Actions của template được chuyển cùng `.meta` đến:

```text
Assets/_Game/Settings/Input/GameInputActions.inputactions
```

GUID giữ nguyên `2bcd2660ca9b64942af0de543d8d7100` để các UI Input Module tiếp tục tham chiếu đúng asset. Nhóm dùng một asset định nghĩa actions, đổi map Player thành Gameplay và giữ map UI cùng các Control Scheme của template. Gameplay hiện dùng bàn phím và chuột.

| Gameplay Action | Kiểu | Phím hoặc thiết bị |
| --- | --- | --- |
| Move | Value / Axis | 1D Axis: A âm, D dương |
| Jump | Button | W |
| Aim | Value / Axis | 1D Axis: Down âm, Up dương |
| Fire | Button | Space |
| Dig | Button | F |
| Ability | Button | Q |
| Backpack | Button | B |
| Crafting | Button | C |
| EndTurn | Button | Enter |
| CameraPan | Button | Nút chuột giữa |
| CameraZoom | Value / Axis | Mouse scroll Y |
| Pause | Button | Escape |
| PointerPosition | Value / Vector2 | Vị trí chuột |
| PointerDelta | Value / Vector2 | Độ dịch chuyển chuột |

Fire không dùng Hold interaction. Gameplay sẽ đo thời gian giữ và bắn khi thả phím, để nhấn nhanh vẫn bắn được với lực thấp. CameraPan bật thao tác kéo camera, PointerDelta cung cấp độ dịch chuyển. Đây mới là cấu hình phím, chưa triển khai controller di chuyển, ngắm, tích lực hoặc camera.

### Quyền điều phối input

Theo review của Khoa, `GameInputActions` không đăng ký làm **Project-wide Actions** vì phiên bản Input System hiện tại sẽ tự bật mọi map lúc khởi động, khiến Enter, Escape hoặc W/A/D cùng tác động vào UI và gameplay. Vì vậy `InputSystem.actions` để null có chủ đích; controller phải lấy asset qua tham chiếu được gán trong Inspector hoặc PlayerInput đã cấu hình. GUID và bindings không đổi, UI Input Module vẫn tham chiếu trực tiếp UI actions nên menu hoạt động. Gameplay tắt trong mọi scene nền tảng cho đến khi có controller điều phối.

Controller đầu tiên cần xác định ngữ cảnh nào được nhận input trước khi gửi lệnh:

| Ngữ cảnh | Gameplay | UI tương tác |
| --- | --- | --- |
| Login, menu, lobby, results | Tắt | Bật UI module/map |
| Điều khiển nhân vật | Bật | Tắt điều hướng menu và Submit, HUD vẫn có thể hiển thị |
| Pause, backpack, crafting, nhập văn bản | Tắt | Bật UI module/map, giữ UI/Cancel |
| Server hoặc không có người nhận input cục bộ | Tắt | Không nhận input UI cục bộ |

Một bộ điều phối chịu trách nhiệm chuyển ngữ cảnh. Khi điều khiển nhân vật, tắt UI module/map của menu hoặc chặn rõ các action tương tác; hiển thị HUD không cần bật input menu. Khi mở menu, bật UI trước khi chờ Cancel. Escape mở Pause khi chơi, còn UI/Cancel đóng menu khi Gameplay đang tắt. Nếu việc đổi ngữ cảnh làm action bị canceled, phải hủy và đặt lại trạng thái tích lực, không coi đó là thao tác thả phím để bắn.

Không gọi Enable cho toàn bộ asset hoặc để nhiều controller tự bật tắt độc lập. Controller của local player sau này cần sở hữu một input instance và điều phối UI module dùng cùng instance, tránh tắt asset mà UI khác đang dùng. Bản nền tảng chưa có controller input, chuyển scene, Pause hay Backpack.

Map UI giữ Navigate, Submit, Cancel, Point, Click, ScrollWheel, MiddleClick, RightClick, TrackedDevicePosition và TrackedDeviceOrientation. Gameplay phải bị chặn khi nhập văn bản hoặc dùng menu, UI/Cancel vẫn hoạt động khi Gameplay tắt. Control Scheme gamepad, touch và XR có sẵn chưa đồng nghĩa với việc gameplay hỗ trợ các thiết bị đó.

## Build Profiles

Profile nằm trong `Assets/_Game/Settings/BuildProfiles/` và có Player Settings override riêng. Khi đổi Player Settings toàn cục, cần kiểm tra cả các giá trị override này.

| Profile | Nền tảng | Scripting Backend ban đầu |
| --- | --- | --- |
| Client_Windows | Windows desktop | Mono |
| Client_macOS | macOS desktop | Mono |
| Client_Linux | Linux desktop | IL2CPP |
| Server_Linux | Linux Dedicated Server | Mono |

Các lựa chọn khớp với build module trên máy setup: Linux client dùng IL2CPP, Windows dùng Mono. Thành viên muốn build profile nào cần cài đúng module và công cụ biên dịch mà nền tảng đó yêu cầu.

Build target đang dùng vẫn là macOS. Bước 2.8 đặt Global Scene List gồm sáu base scene cho cả ba Client kế thừa; Server_Linux dùng danh sách riêng chỉ có Arena_Prototype. Sandbox và SampleScene không nằm trong bản build, chi tiết ở [thiết lập scene](scene-setup.md).

Bản nền tảng chưa build executable, chạy backend hay triển khai server. Profile Server_Linux chỉ chuẩn bị cấu hình build, chưa có code để server kiểm tra và quyết định kết quả gameplay. Unity bật Multiplayer Roles khi chuẩn bị các profile Client và Server, nhưng cả hai danh sách loại bỏ component theo role vẫn trống.

## Kết quả kiểm tra và phần còn lại

Ngày 10/12/2026, kiểm tra trực tiếp trên Unity 6000.6.12f1 đạt cho tên sản phẩm, hiển thị desktop, Editor, Time, Physics, Tags/Layers, toàn bộ cặp va chạm, Sorting Layers, Input Actions, URP và bốn profile asset. Player Settings của từng profile được đọc lại đúng. SampleScene vào và thoát Play Mode với URP hoạt động, không ghi nhận lỗi trong phiên kiểm tra. Map UI, Control Scheme và GUID input được giữ nguyên, collision mask khớp chính sách, các asset URP và scene không liên quan không bị đổi.

Kết quả trên xác nhận cấu hình và việc khởi chạy scene template. Hành vi va chạm, controller nhận input, ánh sáng scene mới, bản build Client/Server và kiểm tra trên cả ba máy thuộc các bước scene, prototype và SET-007. Script setup tạm đã được xóa khỏi Assets sau kiểm tra; [biên bản scene](../testing/scene-setup-verification.md) ghi lại các kiểm tra tiếp theo.

## Tài liệu tham khảo

- [Unity 6000.3: tạo Build Profile](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityeditor/build/profile/buildprofile/createbuildprofile)
- [Unity: cấu hình Physics 2D](https://docs.unity3d.com/6000.0/Documentation/Manual/class-Physics2DManager.html)
