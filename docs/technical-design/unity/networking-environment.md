# Môi trường phát triển Networking

**NET-001**, phiên bản `0.1.0`

Khôi phụ trách, phối hợp với Luật và Khoa

Cập nhật ngày 11/12/2026 tại [task #12](https://github.com/Tienluat123/scrappy-goblins/issues/12)

## Phạm vi và bộ gói mạng

Tài liệu này xác lập môi trường phát triển networking cho `ScrappyGoblins/` trên nền Unity 6.3 LTS và kiến trúc [DES-001](../architecture/architecture.md). Bước `NET-001` cấu hình `Sandbox_Network`, chuẩn hóa địa chỉ/cổng kết nối, bổ sung log chẩn đoán kết nối và quy trình kiểm thử nhiều Client cùng giả lập độ trễ cho cột mốc `M-02`. Việc đóng gói thực thi Dedicated Server không giao diện thuộc [NET-002](https://github.com/Tienluat123/scrappy-goblins/issues/13), dịch vụ Nakama và cơ sở dữ liệu cục bộ thuộc [BE-001](https://github.com/Tienluat123/scrappy-goblins/issues/14), còn đồng bộ nhân vật, lượt chơi và địa hình thuộc các task gameplay/networking ở `M-02`.

| Gói phụ thuộc | Phiên bản pin | Vai trò trong môi trường mạng |
| --- | --- | --- |
| `com.unity.netcode.gameobjects` | `2.14.0` | Quản lý phiên mạng, `ConnectionApproval`, RPC và đồng bộ trạng thái |
| `com.unity.transport` | `2.6.0` | Tầng truyền tải UDP (`UnityTransport`) giữa Game Client và Match Server |
| `com.unity.multiplayer.playmode` | `2.0.2` | Mở tối đa bốn tiến trình Virtual Player ngay trong Editor để thử Server + nhiều Client |
| `com.unity.multiplayer.tools` | `2.2.13` | Giả lập độ trễ/mất gói bằng `NetworkSimulator` và theo dõi băng thông |
| `com.unity.dedicated-server` | `2.0.2` | Hỗ trợ cấu hình build/role giữa Client và Dedicated Server |
| `com.heroiclabs.nakama-unity` | `3.23.0` | SDK tích hợp tài khoản, lobby, matchmaking và dữ liệu lâu dài phía Client |

## Mô hình Client–Server có thẩm quyền

Theo nguyên tắc `AP-02` và `AP-03` trong [DES-001](../architecture/architecture.md), mọi trận online của Scrappy Goblins chạy theo mô hình **Authoritative Dedicated Match Server** (`NetworkManager.StartServer()`). Match Server giữ quyền quyết định trạng thái trận, kiểm tra phiên và điều phối `Core`/`Gameplay`, trong khi Game Client (`NetworkManager.StartClient()`) chỉ gửi yêu cầu hành động và hiển thị trạng thái đã xác nhận.

Chế độ `Host` (`NetworkManager.StartHost()`) chỉ được giữ lại trong `Sandbox_Network` như công cụ kiểm tra nhanh đường truyền loopback trên một cửa sổ duy nhất khi chưa mở Virtual Player, không dùng làm mô hình thẩm quyền cho trận online. Chế độ **Offline Practice** đi qua local adapter bằng C# theo `AP-07`, không bắt buộc khởi chạy phiên NGO hay đăng nhập Nakama.

## Tiến trình cục bộ và cấu hình Endpoint

Môi trường phát triển cục bộ tách riêng tiến trình mô phỏng trận (UDP) và cụm dịch vụ backend Nakama (TCP) để hai bên không tranh chấp cổng hoặc trộn lẫn trách nhiệm.

| Tiến trình cục bộ | Giao thức và cổng mặc định | Mục đích |
| --- | --- | --- |
| Unity Match Server (`Sandbox_Network` / `Server_Linux`) | `UDP 7777` (bind `127.0.0.1` trong sandbox, `0.0.0.0` khi mở LAN/container) | Phiên NGO + `UnityTransport` cho trận đấu có thẩm quyền |
| Unity Game Client (Main Editor / Virtual Player / bản build) | Kết nối ra `UDP 127.0.0.1:7777` (hoặc IP server chỉ định) | Kết nối vào Match Server qua `UnityTransport` |
| Nakama Server (thiết lập ở `BE-001`) | `TCP 7350` (HTTP/WS API), `7349` (gRPC), `7351` (Console) | Xác thực tài khoản, profile, lobby/matchmaking và lưu trữ |
| Cơ sở dữ liệu của Nakama (thiết lập ở `BE-001`) | `TCP 5432` (PostgreSQL nội bộ Docker) | Lưu dữ liệu bền vững cho Nakama |

Asset cấu hình mặc định nằm tại `Assets/_Game/Settings/Networking/DefaultNetworkEndpointConfig.asset` (`NetworkEndpointConfig`), giữ địa chỉ kết nối `127.0.0.1`, địa chỉ lắng nghe sandbox `127.0.0.1`, cổng `7777`, mã giao thức `SG-NET-001`, `ConnectTimeoutMs = 1000`, `MaxConnectAttempts = 10` và `DisconnectTimeoutMs = 10000`. Khi khởi động, `NetworkEndpointConfig.Resolve()` áp dụng thứ tự ưu tiên từ cao xuống thấp:

| Nguồn cấu hình | Tham số hỗ trợ | Ví dụ sử dụng |
| --- | --- | --- |
| Tham số dòng lệnh (CLI) | `-address`, `-listen`, `-port`, `-netMode` (`manual`, `server`, `client`, `host`) | `-netMode server -listen 0.0.0.0 -port 7777` |
| Biến môi trường | `SG_NET_ADDRESS`, `SG_NET_LISTEN`, `SG_NET_PORT`, `SG_NET_MODE` | `SG_NET_MODE=client SG_NET_ADDRESS=127.0.0.1` |
| Asset cấu hình | `DefaultNetworkEndpointConfig.asset` | Mặc định `manual`, `127.0.0.1:7777` |

Nếu `-port` hoặc biến môi trường chứa giá trị nằm ngoài `1..65535`, hệ thống ghi cảnh báo `[NET-001][WARN]` và quay về cổng hợp lệ gần nhất thay vì âm thầm dùng giá trị sai. Trong `PlayerSettings`, tùy chọn `insecureHttpOption` tiếp tục giữ `0` (chặn HTTP thuần trên bản build phát hành) theo thống nhất ở [cấu hình project](project-settings.md); khi thử Nakama cục bộ qua Docker ở `BE-001`, nhóm sẽ dùng HTTPS hoặc chính sách riêng cho Editor/Development Build.

## Ranh giới giữa Nakama và Match Server

Nakama và Unity Match Server phối hợp qua ranh giới rõ ràng để tuân thủ quy tắc phụ thuộc `DEP-02`, `DEP-04` và `DEP-10` trong [Module Dependencies](../architecture/module-dependencies.md):

| Thành phần | Trách nhiệm sở hữu | Giới hạn không được vượt qua |
| --- | --- | --- |
| Nakama (`MOD-20`–`MOD-22`) | Tài khoản, session token, profile, phòng chờ, tìm trận và lưu kết quả từ nguồn tin cậy | Không chạy Physics 2D, không tính sát thương, Energy hay phá hủy địa hình |
| Match Server (`MOD-18`, `MOD-19`) | Kiểm tra quyền vào phiên, ánh xạ `clientId` với người chơi, chuyển command vào `Core`/`Gameplay` và phát state đã xác nhận | Không lưu dữ liệu tài khoản gốc và không nhận kết quả do Client tự khai |
| `Core` và `Gameplay` (`MOD-01`–`MOD-16`) | Luật trận đấu, lượt, vật lý, chiến đấu và địa hình dùng chung cho Online/Offline | Không import trực tiếp `Unity.Netcode` hay `Nakama` SDK |

Luồng ghép nối giữa hai hệ thống đi theo trình tự: Client xác thực và nhận thông tin phiên/địa chỉ `host:port` từ dịch vụ Nakama, sau đó mở kết nối UDP qua `UnityTransport` kèm payload xác thực trong `NetworkConfig.ConnectionData`. Ở bước `NET-001`, `NetworkDiagnosticsLogger` bật sẵn `ConnectionApproval = true` và kiểm tra chuỗi phiên bản giao thức `SG-NET-001` (không tự sinh prefab nhân vật, `CreatePlayerObject = false`); khi chốt schema ở [DES-002](https://github.com/Tienluat123/scrappy-goblins/issues/9), payload này sẽ được mở rộng để mang thông tin phiên/join token đã ký mà không đổi cấu trúc scene nền tảng.

## Cấu trúc `Sandbox_Network` và log chẩn đoán

Scene `Assets/_Game/Scenes/Sandbox/Sandbox_Network.unity` giữ bố cục từ [thiết lập scene](scene-setup.md), đồng thời đưa `NetworkManager` lên cấp root của scene vì NGO `2.14.0` bắt buộc `NetworkManager` không nằm dưới object cha (`NetworkManagerCheckForParent` / `DontDestroyOnLoad`):

```text
NetworkManager        NetworkManager, UnityTransport, NetworkSimulator, NetworkDiagnosticsLogger
[Networking]
  ServerBootstrap     NetworkSandboxController (tham chiếu DefaultNetworkEndpointConfig)
```

Trên `NetworkManager`, `EnableSceneManagement` được tắt trong phạm vi sandbox để thử kết nối độc lập mà không tự chuyển sang scene khác, `RunInBackground` bật để nhiều cửa sổ chạy song song trên cùng một máy không bị treo gói tin khi mất tiêu điểm. Khi bấm **Play** trong Editor mà không truyền `-netMode`, scene đứng ở trạng thái chờ (`Offline`) và hiển thị bảng điều khiển `Sandbox_Network — NET-001 Diagnostics` (chỉ biên dịch trong `UNITY_EDITOR` hoặc `DEVELOPMENT_BUILD`) để chọn `Connect IP`, `Listen IP`, `UDP Port` và khởi chạy `Start Server (Auth)`, `Start Client` hoặc `Start Host (Sandbox Loopback Only)`.

Mọi sự kiện vòng đời mạng đều ghi ra Console và bộ đệm trên màn hình với tiền tố `[NET-001]` kèm mức độ `[INFO]`, `[WARN]` hoặc `[ERROR]`:

- Khởi tạo sandbox: nguồn cấu hình (`AssetDefaults`, `Environment`, `CommandLine`), cặp `connect` / `listen` và mã `protocol`.
- Bắt đầu và dừng phiên: thời điểm `DedicatedServer`, `Client` hoặc `Host` mở/đóng socket UDP.
- Phê duyệt kết nối (`ConnectionApproval`): ghi nhận `Approved clientId=...` khi khớp `SG-NET-001`, hoặc từ chối kèm lý do `Protocol mismatch` khi sai phiên bản.
- Kết nối, ngắt kết nối và lỗi tầng truyền tải: ghi số lượng Client đang hoạt động trên Server, `LocalClientId` được cấp cho Client, `DisconnectReason` khi bị từ chối/ngắt và cảnh báo đỏ nếu `OnTransportFailure` xảy ra.

## Kiểm thử nhiều Client và giả lập độ trễ 150 ms RTT cho M-02

Để kiểm chứng mô hình **1 Dedicated Server + nhiều Client** ngay trên một máy phát triển mà không cần build file thực thi sau mỗi lần sửa code:

1. Mở `Window > Multiplayer > Multiplayer Play Mode` và bật từ một đến ba **Virtual Player** (ví dụ `Player 2`, `Player 3` cho kịch bản 1 Server + 2 Client).
2. Mở `Assets/_Game/Scenes/Sandbox/Sandbox_Network.unity` và nhấn **Play** trên cửa sổ Editor chính.
3. Trên cửa sổ **Main Editor**, giữ `127.0.0.1:7777` và bấm **Start Server (Auth)** để chạy tiến trình Match Server có thẩm quyền.
4. Trên từng cửa sổ **Virtual Player**, bấm **Start Client**; kiểm tra Console/overlay xác nhận `Approved clientId`, `Server Clients` tăng tương ứng và `Shutdown Active Session` ngắt kết nối sạch từ cả hai phía.

Đối với rủi ro độ trễ **150 ms RTT** đã nêu trong [DES-001](../architecture/architecture.md), NGO `2.14.0` đã ngừng hỗ trợ `UnityTransport.SetDebugSimulatorParameters` và chuyển hoàn toàn sang `NetworkSimulator` của gói `com.unity.multiplayer.tools`. Trên `Sandbox_Network`, nhà phát triển có thể bấm trực tiếp nút **M-02 (150 ms RTT)** trên bảng chẩn đoán (hoặc chỉnh chi tiết trong Inspector của `NetworkSimulator` / `Window > Multiplayer > Multiplayer Tools`) để áp dụng preset `75 ms` độ trễ một chiều (`~150 ms` khứ hồi) ngay trên đường truyền giữa Server và các Virtual Player Client khi bước vào các bài kiểm thử di chuyển, bắn đạn và đồng bộ địa hình ở `M-02`.
