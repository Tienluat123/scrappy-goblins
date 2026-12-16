# Thiết lập và vận hành Dedicated Server cục bộ

**NET-002**, phiên bản `0.1.1`

Khôi phụ trách, phối hợp với Luật và Khoa

Cập nhật ngày 12/12/2026 tại [task #13](https://github.com/Tienluat123/scrappy-goblins/issues/13)

## Phạm vi và kiến trúc khởi chạy

Tài liệu này thiết lập baseline **Headless Dedicated Match Server** cho `ScrappyGoblins/` trên nền Unity 6.3 LTS, tiếp nối [môi trường mạng NET-001](networking-environment.md) và kiến trúc [DES-001](../architecture/architecture.md). Bước `NET-002` cung cấp điểm khởi chạy server không giao diện đồ họa, cơ chế đọc và kiểm tra nghiêm ngặt cấu hình lắng nghe, kiểm tra sẵn sàng (`readiness check`), quy trình đóng gói bản build `Server_Linux` và log vòng đời rõ ràng cho cả trường hợp khởi chạy thành công, dừng bình thường lẫn lỗi cấu hình. Phần đồng bộ gameplay, cấp phát tự động từ phòng chờ và luồng trận hoàn chỉnh thuộc cột mốc `M-02`.

Để tránh xung đột trên scene dùng chung `Assets/_Game/Scenes/Arenas/Arena_Prototype.unity` (scene duy nhất trong `Server_Linux.asset`), `DedicatedServerBootstrap` tại `Assets/_Game/Online/MatchServer/` kích hoạt qua `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` **chỉ khi** bản build được biên dịch với `StandaloneBuildSubtarget.Server` (`UNITY_SERVER`) hoặc tiến trình được truyền rõ cờ `-dedicatedServer` (hoặc `SG_DEDICATED_SERVER=1`). `-netMode server` / `SG_NET_MODE=server` không kích hoạt bootstrap vì `NetworkSandboxController` của NET-001 đã tự khởi động server từ các cờ này trên cùng `NetworkManager`. Nếu scene đang mở có `NetworkSandboxController` (như `Sandbox_Network`), bootstrap ghi `[NET-002][WARN]` và bỏ qua, kể cả khi có `-dedicatedServer` hoặc `SG_DEDICATED_SERVER=1`. Khi build target/profile đang chọn trong Editor là client (Windows, macOS, Linux Player), bấm Play ở bất kỳ scene nào cũng không sinh bootstrap hay chiếm cổng mạng. Ngược lại, khi profile đang chọn là `Server_Linux`, Editor biên dịch với `UNITY_SERVER` nên bấm Play ở scene không có `NetworkSandboxController` (như `Arena_Prototype`, `Bootstrap`) sẽ khởi động server và bind UDP `7777`; truyền `-disableDedicatedServerBootstrap` hoặc đổi về profile client nếu không muốn điều này.

## Quan hệ giữa Client, Dedicated Server và Nakama

Ba nhóm tiến trình trong môi trường phát triển cục bộ chạy độc lập và giao tiếp qua cổng tách biệt:

| Tiến trình | Cổng mặc định | Trách nhiệm trong hệ thống |
| --- | --- | --- |
| Cụm Nakama + PostgreSQL (`BE-001`) | `TCP 7350` (HTTP/WS), `7349` (gRPC), `7351` (Console), `5432` (DB) | Xác thực tài khoản, profile, phòng chờ, tìm trận và lưu trữ lâu dài; không mô phỏng vật lý hay luật trận |
| Unity Dedicated Match Server (`NET-002`) | `UDP 7777` (mặc định bind `0.0.0.0`) | Chạy headless (`IsServer=true, IsClient=false`), khóa nhịp mô phỏng (`vSyncCount = 0`, `targetFrameRate = 30`), kiểm tra `ConnectionApproval` (mã giao thức, giới hạn `maxClients` và số ghế còn trống), cấp ghế cho Client (`NET-003`) và sau này điều phối `Core`/`Gameplay` |
| Unity Game Client | Kết nối tới `TCP 7350` (Nakama) và `UDP 7777` (Match Server) | Đăng nhập/tìm trận qua Nakama, sau đó kết nối UDP vào Match Server để gửi yêu cầu hành động và hiển thị state đã xác nhận |

Chính sách `insecureHttpOption = 1` (`DevelopmentOnly`) trong `PlayerSettings` cho phép Editor và Development Build kết nối HTTP tới Nakama cục bộ trong khi Release Build vẫn bắt buộc HTTPS. Dedicated Server chạy độc lập ở tầng UDP `UnityTransport` nên không dùng HTTP của Client.

## Cấu hình lắng nghe và nguyên tắc Fail-Fast

Khác với `Sandbox_Network` (nơi lỗi nhập cổng trên giao diện chỉ cảnh báo rồi quay về mặc định), `DedicatedServerConfig` áp dụng kiểm tra nghiêm ngặt: nếu bất kỳ tham số dòng lệnh hoặc biến môi trường nào thiếu giá trị, sai định dạng IPv4 hoặc vượt miền hợp lệ, server đọc trước đường dẫn `-healthFile` / `SG_SERVER_HEALTH_FILE` (nếu có), ghi ngay `[NET-002][FATAL] Configuration failure: ...`, ghi đè trạng thái `failed` vào file sức khỏe để không lưu lại trạng thái cũ và thoát với mã lỗi `1`.

Thứ tự ưu tiên cấu hình từ cao xuống thấp là: **Tham số dòng lệnh (CLI) → Biến môi trường (`SG_SERVER_*`, hỗ trợ alias `SG_NET_LISTEN` / `SG_NET_PORT` của NET-001) → Giá trị mặc định**.

| Tham số CLI | Biến môi trường | Mặc định | Miền hợp lệ và ý nghĩa |
| --- | --- | --- | --- |
| `-listen <ipv4>` | `SG_SERVER_LISTEN` (alias `SG_NET_LISTEN`) | `0.0.0.0` | Địa chỉ IPv4 dạng bốn octet (`0.0.0.0` cho mọi interface/container, `127.0.0.1` khi chỉ nghe cục bộ) |
| `-port <port>` | `SG_SERVER_PORT` (alias `SG_NET_PORT`) | `7777` | Số nguyên `1..65535`, cổng UDP của `UnityTransport` |
| `-protocol <tag>` | `SG_SERVER_PROTOCOL` (không có alias `SG_NET_*` vì client NET-001 không đọc biến này) | `SG-NET-001` | Chuỗi `1..64` ký tự đối chiếu qua `NetworkDiagnosticsLogger.TryValidateClientProtocolPayload` |
| *(không cấu hình)* | *(không cấu hình)* | `30` | Tick rate cố định theo `MatchNetworkConfig.TickRate`, áp dụng cho `Application.targetFrameRate` và `NetworkConfig.TickRate`. Truyền `-tickRate` hoặc `SG_SERVER_TICK_RATE` sẽ dừng server với `[NET-002][FATAL]` (xem mục bên dưới) |
| `-maxClients <n>` | `SG_SERVER_MAX_CLIENTS` | `4` | Số nguyên `1..16`, số kết nối Client tối đa trước khi từ chối với lý do `Server full` |
| `-healthFile <path>` | `SG_SERVER_HEALTH_FILE` | *(trống)* | Đường dẫn file JSON ghi nguyên tử (`File.Replace` từ file `.tmp`) trạng thái `ready`, `stopped` hoặc `failed` |
| `-autoShutdownSeconds <s>` | `SG_SERVER_AUTO_SHUTDOWN_SECONDS` | `0` | Số thực `0..86400`; `0` là chạy liên tục, `> 0` tự dừng sạch sau `s` giây để phục vụ smoke test tự động |
| `-matchId <id>` | `SG_SERVER_MATCH_ID` | `local-match` | `1..128` ký tự thuộc `[A-Za-z0-9._:-]`, định danh trận mà server phục vụ (xem [Match Session](match-session.md#admission-và-ghế-trong-trận)) |
| `-matchFormat <1v1\|2v2>` | `SG_SERVER_MATCH_FORMAT` | `2v2` | Thể thức trận, quyết định số ghế (`2` hoặc `4`). Client thứ `n+1` bị từ chối với lý do `Match full`; nếu `maxClients` nhỏ hơn số ghế, server ghi cảnh báo vì trận không thể đủ người |

## Hướng dẫn Build Dedicated Server

`DedicatedServerBuildRunner` đọc trực tiếp danh sách scene được bật từ `Assets/_Game/Settings/BuildProfiles/Server_Linux.asset` (`Arena_Prototype.unity`) và xuất bản build vào thư mục `builds/server/linux-x64/` (đã được `.gitignore` loại trừ). Thành viên cần cài module **Linux Dedicated Server Build Support** trong Unity Hub.

### Cách 1: Build từ menu trong Unity Editor

Mở menu `Scrappy Goblins > Dedicated Server > Build Server_Linux (Linux x86_64 Headless)` để tạo file thực thi `builds/server/linux-x64/scrappy-goblins-server.x86_64`.

### Cách 2: Build tái lập bằng script dòng lệnh

Trên macOS / Linux (thêm `--development` nếu cần bản Development Build):

```sh
./scripts/build/build-dedicated-server.sh
```

Trên Windows PowerShell (thêm `-Development` nếu cần bản Development Build):

```powershell
.\scripts\build\build-dedicated-server.ps1
```

Nếu Unity 6.3 được cài ở đường dẫn tùy chỉnh, đặt biến môi trường `UNITY_EDITOR_PATH` trỏ tới file thực thi `Unity` (`Unity.exe` trên Windows) trước khi gọi script.

## Hướng dẫn chạy và kiểm chứng cục bộ

### 1. Chạy bản build `Server_Linux`

Trên máy Linux (như môi trường Linux của Khoa hoặc máy chủ triển khai; bản build `StandaloneBuildSubtarget.Server` vốn đã chạy headless nên không cần thêm `-batchmode -nographics`):

```sh
./builds/server/linux-x64/scrappy-goblins-server.x86_64 \
  -listen 0.0.0.0 -port 7777 -maxClients 4 \
  -healthFile /tmp/scrappy-server-health.json \
  -logFile -
```

Trên Windows hoặc macOS đã bật Docker Desktop, chạy trực tiếp file nhị phân Linux vừa build trong container Linux không giao diện (trên Apple Silicon thêm `--platform linux/amd64`, dừng sạch bằng `Ctrl+C` hoặc `docker stop` để gửi `SIGTERM`):

```sh
docker run --rm --platform linux/amd64 \
  -p 127.0.0.1:7777:7777/udp \
  -v "$(pwd)/builds/server/linux-x64:/srv" \
  debian:bookworm-slim \
  /srv/scrappy-goblins-server.x86_64 -listen 0.0.0.0 -port 7777 -logFile -
```

### 2. Kiểm tra handshake với `Sandbox_Network`

Khi bản build đang lắng nghe (ví dụ `127.0.0.1:7777`), mở `Sandbox_Network` trong Unity Editor và bấm **Start Client** để xác nhận bắt tay `SG-NET-001` với tiến trình Dedicated Server. Lưu ý: chạy `Unity -batchmode -projectPath ...` trực tiếp từ CLI không tự vào Play Mode nên không kích hoạt `DedicatedServerBootstrap`; luôn kiểm chứng qua bản build `Server_Linux`.

### 3. Cấu hình NGO phải khớp giữa client và server

Khi bắt tay, NGO so sánh hash của `NetworkConfig` (gồm `TickRate`, `ConnectionApproval`, `EnableSceneManagement`, `ForceSamePrefabs` và danh sách network prefab). Nếu khác nhau, server ngắt kết nối ngay **trước** khi connection approval chạy: client chỉ nhận lý do chung `disconnected by server` và server không ghi dòng `[NET-002][WARN] Rejected...` nào.

| Giá trị | Server (`DedicatedServerBootstrap`) | Client `Sandbox_Network` |
| --- | --- | --- |
| `TickRate` | `30`, cố định qua `MatchNetworkConfig` | `30` trong scene |
| `ConnectionApproval` | `true` | `true` |
| `EnableSceneManagement` | `false` | `false` |
| Network prefab | `Assets/DefaultNetworkPrefabs.asset`, nạp qua `Resources/MatchNetworkSettings` | `Assets/DefaultNetworkPrefabs.asset` |

Mọi `NetworkManager` tạo lúc chạy phải gọi `MatchNetworkConfig.ApplyMatchSettings`. Nếu không nạp được `MatchNetworkSettings`, server dừng với `[NET-002][FATAL]` thay vì chạy với danh sách prefab khác client. Khi thêm network prefab mới, giữ chúng trong `DefaultNetworkPrefabs` để cả hai phía cùng thấy.

## Log vòng đời và kiểm tra sẵn sàng (Readiness Check)

Sau khi gọi `NetworkManager.StartServer()`, `DedicatedServerBootstrap` thực hiện kiểm tra sẵn sàng tối thiểu: xác minh `IsServer == true`, `IsListening == true`, `IsClient == false` và cổng `UnityTransport` khớp cấu hình trước khi phát tín hiệu `[READY]`:

| Giai đoạn | Dấu hiệu log trên stdout / logFile | Mã thoát |
| --- | --- | --- |
| Bắt đầu khởi tạo | `[NET-002][INFO] Dedicated server bootstrap starting (unity=..., scene='Arena_Prototype', batchMode=True, headlessGraphics=True).` | — |
| Sẵn sàng nhận kết nối | `[NET-002][READY] Dedicated server ready — endpoint=udp://0.0.0.0:7777 protocol='SG-NET-001' tickRate=30Hz maxClients=4 matchId='local-match' format=TwoVsTwo source=CommandLine.` | — |
| Dừng bình thường (`SIGINT`/`SIGTERM`/`docker stop`) | `[NET-002][INFO] Graceful shutdown initiated...` → `[NET-002][STOPPED] Dedicated server shut down cleanly (uptime=...).` | `0` |
| Lỗi cấu hình hoặc kẹt cổng UDP | `[NET-002][FATAL] Configuration failure: ...` hoặc `[NET-002][FATAL] Transport failed to bind udp://...` (không phát `[READY]`) | `1` |

Khi truyền `-healthFile`, file JSON được cập nhật nguyên tử (ghi vào `.tmp` rồi thay thế bằng `File.Replace`) với trường `"status"` nhận giá trị `"ready"`, `"stopped"` hoặc `"failed"` (kèm `"detail"` mô tả nguyên nhân lỗi), cho phép script kiểm thử hoặc trình điều phối cục bộ kiểm tra trạng thái sẵn sàng mà không cần phân tích toàn bộ log của Unity.
