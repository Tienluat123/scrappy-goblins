# Biên bản kiểm tra scene bước 2.8

Kiểm tra ngày 10/12/2026 trên máy macOS của Luật với Unity **6000.6.12f1**. Đợt kiểm tra Editor và Play Mode ban đầu ghi nhận **117 mục kiểm tra riêng biệt đạt**, không còn lỗi kiểm tra chưa xử lý hoặc lỗi runtime được ghi nhận. Kiểm tra file đã lưu cũng đạt, chưa build executable Client hoặc Server.

## Trạng thái sau khi đổi Editor

Ngày 11/12/2026, nhóm chọn Unity **6000.3.30f1 LTS**. Toàn bộ kết quả bên dưới là lịch sử trên 6.6, không tính là PASS trên 6.3. Editor 6.3 đã resolve package và tạo lock file mới, xác nhận scene/Play Mode và kết quả cả nhóm tiếp tục theo [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7).

## Xác nhận cục bộ trên Unity 6.3

Ngày 11/12/2026, Editor.log xác nhận Unity 6000.3.30f1, manifest và lock khớp 13 package yêu cầu, không có lỗi C# compiler trong log đã đọc. Hai module không hỗ trợ đã được bỏ, bảy managed reference URP cũ đã được gỡ khỏi Global Settings; sau lần import lại không thấy thông báo Missing Types lặp lại trong phần log mới.

Luật xác nhận đã chạy Login và Sandbox_UI, thử button bằng chuột/Enter và không có lỗi đỏ mới trong Console. Đây là xác nhận cục bộ của phạm vi UI, chưa thay thế kiểm tra trên máy Khoa/Khôi hoặc nghiệm thu baseline chung. Không chạy bộ test mở rộng, không build Client/Server.

## Scene và asset

| Nội dung đã kiểm tra | Kết quả ghi nhận |
| --- | --- |
| Đủ 11 scene tại đường dẫn trong [hướng dẫn scene](../technical-design/unity/scene-setup.md) | Có `.unity.meta` do Unity tạo, GUID không trùng |
| Mở từng scene và chạy Play Mode | Mỗi scene có một Main Camera Orthographic và một Global Light 2D chiếu Default cùng mười Sorting Layer tùy chỉnh |
| GameObject đã lưu | Không thiếu script, không tham chiếu script tạo scene hoặc smoke test tạm |
| Năm scene UI | Mỗi scene có một EventSystem, Canvas Scaler đúng cấu hình và tham chiếu đã lưu tới UI actions của GameInputActions |
| Danh sách build | Sáu base scene với Bootstrap ở index 0, ba Client kế thừa; Server_Linux chỉ có Arena_Prototype, loại sandbox và SampleScene |
| Bốn profile và cấu hình nền tảng | Giữ Player Settings/backend override, Physics, Time, Tags/Layers, rendering và Player Settings của bước 2.7 |

## Vật lý và pickup

Kiểm tra chạy trong Play Mode từ scene Movement và Combat đã lưu. Vị trí đối tượng và các công cụ đo được thay đổi tạm trong lúc chạy, không lưu lại vào scene.

| ID | Quan sát thực tế | Kết quả |
| --- | --- | --- |
| CFG-01 | TestPlayer rơi xuống Ground, có báo tiếp xúc và nằm ở độ cao khớp bề mặt collider | Đạt |
| CFG-02 | Đổi vị trí TestPlayer để rơi xuống Platform, nhân vật nằm ở độ cao dự kiến | Đạt |
| CFG-03 | Bản sao đạn thử rơi xuống Ground và có báo tiếp xúc | Đạt |
| CFG-04 | TestProjectile trong scene rơi vào TestTarget và có báo tiếp xúc | Đạt |
| CFG-05 | Hai bản sao đạn chồng nhau vẫn trùng vị trí, không có tiếp xúc hoặc phản ứng đẩy tách | Đạt |
| CFG-06 | TestPlayer đi qua collider tạm trên layer Decoration rồi chạm Ground, không tiếp xúc Decoration | Đạt |
| CFG-07 | TestPlayer đi qua thân pickup mà không bị cản | Đạt |
| CFG-08 | TestPickup rơi xuống Ground, nằm yên trên đó và có tiếp xúc vật lý | Đạt |
| Pickup trigger | CollectTrigger nhận OnTriggerEnter2D từ Player, trong khi thân pickup không cản Player | Đạt |

Để kiểm tra lại, mở Sandbox_Movement hoặc Sandbox_Combat rồi chạy Play Mode và đặt Rigidbody2D cần thử phía trên collider mục tiêu. Không lưu vị trí kiểm tra thành bố cục ban đầu. Công cụ ghi callback va chạm và trigger chỉ phục vụ kiểm tra, chưa phải code nhặt đồ, sát thương, di chuyển hoặc nổ.

## Input và UI

Kiểm tra bindings Gameplay dùng bản sao riêng của GameInputActions cùng Keyboard/Mouse mô phỏng, gửi input event qua Input System của Unity. Asset gốc và định nghĩa UI không bị viết lại.

| Nhóm action | Quan sát thực tế |
| --- | --- |
| Move | A = -1, D = +1 |
| Aim | Up = +1, Down = -1 |
| Jump, Dig, Ability, Backpack, Crafting, EndTurn, Pause | Phản hồi đúng các phím đã thống nhất |
| Fire | Có một event performed khi nhấn Space và một event canceled khi thả; chưa triển khai hoặc kiểm tra logic tích lực |
| PointerPosition, PointerDelta, CameraPan, CameraZoom | Trả đúng vị trí, độ dịch chuyển, nút chuột giữa và scroll Y |

Login, MainMenu, Lobby, Results và Sandbox_UI đều được kiểm tra qua EventSystem/InputSystemUIInputModule thực tế: đưa con trỏ mô phỏng vào PrimaryButton, nhấn rồi thả chuột trái, dùng bàn phím chuyển sang SecondaryButton và nhấn Enter. Listener onClick tạm xác nhận cả chuột và bàn phím kích hoạt button, không giữ listener trong scene đã lưu.

Lần đầu, bài kiểm tra giữ nguyên vị trí con trỏ khi đổi giữa các scene có button cùng vị trí nên ba lần click không đạt. Khi thử lại với thao tác di chuyển con trỏ rõ ràng vào button của từng scene, cả năm scene đều đạt. Lần thử lại không thay cấu hình scene hoặc handler gameplay.

Kết quả xác nhận actions và đường xử lý UI bằng thiết bị mô phỏng, chưa thay thế kiểm tra bằng thiết bị thật hoặc trên máy Khoa và Khôi.

## Hiển thị

Camera URP đang hoạt động đã render arena mẫu vào Render Texture. Các SpriteRenderer tạm chồng nhau, dùng Sprite-Lit-Default thực tế, xác nhận thứ tự Background → Terrain → Characters → Effects → WorldUI qua màu lấy từ ảnh render. Khi đổi Intensity của Global Light 2D từ 1 xuống 0, sprite Lit tối đi đúng dự kiến; sau đó khôi phục cường độ sáng. Không lưu đối tượng kiểm tra tạm.

Ảnh chụp Arena và Sandbox_UI được xem trực tiếp trên máy, thể hiện đúng bố cục địa hình và HUD mẫu, không thiếu material hoặc có panel chồng ngoài dự kiến. Ảnh và báo cáo thô của máy nằm ngoài repository, repository giữ source asset và biên bản này.

## Dọn file tạm và giới hạn

Đã xóa code tạo scene, kiểm tra va chạm/trigger, input, UI và `.meta` tương ứng. Không lưu component tạm trong scene, folder scene/content đã có nội dung được bỏ `.gitkeep`, Logs và Library tiếp tục bị Git bỏ qua.

Biên dưới arena là trigger 100×1 tại (0,-9,0), chưa có handler xử lý chết. Chuyển scene, điều khiển nhân vật, phá địa hình, bắn và nổ, trao vật phẩm, phiên backend và quyền quyết định gameplay của server vẫn thuộc các task triển khai sau. Điểm khởi chạy Server_Linux đã được xử lý ở NET-002 (`DedicatedServerBootstrap`).

Đưa code lên và review thuộc bước 2.9; kiểm tra bản clone sạch trên ba máy thuộc bước 2.10. Các kết quả ở đây chỉ xác nhận máy Luật, không thay kết quả SET-007 của hai thành viên còn lại.

## Kiểm tra lại sau review của Khoa

Ngày 10/12/2026, đợt kiểm tra bổ sung đạt **83 mục Editor/Play Mode**, không còn lỗi kiểm tra chưa xử lý hoặc lỗi runtime được ghi nhận. Đây là đợt xác nhận cấu hình đã sửa và các hành vi liên quan, tách biệt với 117 mục của đợt ban đầu.

Cả 11 scene đều khởi chạy, năm scene UI đạt click chuột, điều hướng bàn phím và Submit bằng thiết bị mô phỏng sau khi bỏ đăng ký Project-wide Actions. Gameplay tắt khi khởi động ở mọi scene, UI bindings được gán trực tiếp vẫn hoạt động. Asset định nghĩa actions, GUID và bindings không đổi; gameplay controller sau này phải chủ động điều phối ngữ cảnh input.

Bốn nhân vật thử trên layer Player trong Movement, Combat và Terrain có root scale 1, object con Visual riêng và capsule thẳng đứng 0.8×1.2 với vật liệu không ma sát, không nảy. FirePoint giữ vị trí thế giới và không còn bị root kéo giãn không đều. Đây là collider mẫu, chưa phải triển khai movement hoặc ngắm bắn hoàn chỉnh.

CFG-01–08 và callback Player của pickup tiếp tục đạt với collider đã sửa. CollectTrigger không báo Terrain hoặc trigger Boundary tạm khi pickup rơi và nằm trên Ground, bộ lọc tiếp xúc và callback chỉ nhận Player. Raycast dùng layer Terrain bỏ qua trigger của pickup và boundary, Queries Hit Triggers toàn cục vẫn bật. Các truy vấn sau này phải truyền mask hoặc ContactFilter rõ ràng.

Bài thử thêm tác dụng lực ngang 50 lên TestPlayer khi chạm Wall. Capsule tiếp xúc tường, trượt xuống và chạm Ground thay vì treo trên tường. Kết quả chỉ xác nhận collider và material mẫu, vẫn cần điều chỉnh movement trên dốc, mối nối, góc cạnh và khi chạy qua mạng.

Thứ tự vẽ và phản ứng ánh sáng Lit tiếp tục đạt. Collision Matrix toàn cục giữ nguyên, cần review và thử lại tương tác cùng layer trước khi thêm mảnh địa hình chuyển động, xếp thùng hoặc Hazard chuyển động theo [Project Settings](../technical-design/unity/project-settings.md).

Script setup, kiểm tra va chạm/input/UI và metadata tạm của đợt review đã được xóa, không lưu helper component vào scene.

## Kiểm tra Project Settings ngày 10/12/2026

Ngày 10/12/2026, kiểm tra trực tiếp trên Unity 6000.6.12f1 đạt cho tên sản phẩm, hiển thị desktop, Editor, Time, Physics, Tags/Layers, toàn bộ cặp va chạm, Sorting Layers, Input Actions, URP và bốn profile asset. Player Settings của từng profile được đọc lại đúng. SampleScene vào và thoát Play Mode với URP hoạt động, không ghi nhận lỗi trong phiên kiểm tra. Map UI, Control Scheme và GUID input được giữ nguyên, collision mask khớp chính sách, các asset URP và scene không liên quan không bị đổi.

Kết quả trên xác nhận cấu hình và việc khởi chạy scene template. Hành vi va chạm, controller nhận input, ánh sáng scene mới, bản build Client/Server và kiểm tra trên cả ba máy thuộc các bước scene, prototype và SET-007. Script setup tạm đã được xóa khỏi Assets sau kiểm tra; các kiểm tra scene trong biên bản này ghi lại các kiểm tra tiếp theo.
