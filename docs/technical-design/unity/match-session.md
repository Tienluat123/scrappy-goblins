# Match Session (NET-003)

Tài liệu mô tả `MatchSessionManager` tại `Assets/_Game/Online/Networking/`, điểm vào duy nhất để mở và đóng phiên chơi cho [NET-003](https://github.com/Tienluat123/scrappy-goblins/issues/82). Thiết kế bám theo [DES-002](https://github.com/Tienluat123/scrappy-goblins/issues/9): Offline Practice chạy cục bộ với local authority, không cần đăng nhập Nakama hay kết nối NGO; Online dùng Dedicated Server quyết định gameplay. `MatchSessionManager` không tự chuyển scene, phần đó thuộc Scene Management (`MOD-28`).

Issue NET-003 ban đầu ghi Offline Practice chạy "trên loopback" (NGO host cục bộ). Bản cài đặt cố ý theo DES-002 thay vì cách đó: Offline Practice không mở transport NGO nên không phụ thuộc cổng UDP, firewall hay `NetworkManager`.

## Các chế độ phiên

| `MatchSessionMode` | Authority | NGO transport | Nakama | Bắt đầu bằng |
| --- | --- | --- | --- | --- |
| `OfflinePractice` | Cục bộ | Không | Không | `StartOfflinePractice()` |
| `Tutorial` | Cục bộ | Không | Không | `StartTutorial()` |
| `OnlineClient` | Dedicated Server | Client | Theo luồng online sau BE-002/BE-003 | `StartOnlineClient()` hoặc `StartOnlineClient(address, port, protocol)` |
| `DedicatedServer` | Tiến trình hiện tại | Server | Theo tích hợp backend sau này | `DedicatedServerBootstrap` gọi `AttachDedicatedServer` khi `[READY]` |

`MatchSessionSnapshot.HasLocalAuthority` cho gameplay biết có chạy luật ngay trong tiến trình hay không (Offline, Tutorial, Dedicated Server). `UsesNetworkTransport` cho biết phiên có phụ thuộc kết nối NGO.

## Vòng đời

`MatchSessionStateMachine` là lớp C# thuần giữ luật chuyển trạng thái, có EditMode test tại `Tests/EditMode/Editor/MatchSessionStateMachineTests.cs`.

| Từ | Sang | Khi nào |
| --- | --- | --- |
| `Idle` hoặc `Failed` | `Starting` | Gọi một hàm `Start...` hợp lệ |
| `Starting` | `Running` | Offline/Tutorial: ngay lập tức. Online Client: khi nhận được ghế từ server (xem [Admission](#admission-và-ghế-trong-trận)), không phải ngay khi NGO báo đã kết nối |
| `Starting` hoặc `Running` | `Failed` | Không kết nối được, bị server từ chối (protocol sai, server đầy) hoặc mất kết nối; `Detail` giữ lý do server gửi về |
| `Starting` hoặc `Running` | `Stopping` → `Idle` | Gọi `StopSession(reason)` |
| `Failed` | `Idle` | Gọi `StopSession(reason)` để dọn phiên lỗi |

Chỉ có một phiên tại một thời điểm: gọi `Start...` khi phiên khác đang `Starting`, `Running` hoặc `Stopping` sẽ bị từ chối kèm log `[NET-003][WARN]`. Nếu NGO vẫn đang `ShutdownInProgress` sau khi dừng phiên online, lần mở phiên kế tiếp bị từ chối và cần thử lại ở frame sau. Phiên `DedicatedServer` chỉ do `DedicatedServerBootstrap` mở và đóng, `StopSession` không dừng server.

UI và Scene Management đăng ký sự kiện `SessionChanged` thay vì đọc trực tiếp `NetworkManager`. Mỗi lần chuyển trạng thái đều ghi log `[NET-003][<STATE>] mode=... state=... detail='...'`.

## Kết nối Online Client

`StartOnlineClient()` lấy địa chỉ, cổng và protocol từ `Assets/_Game/Settings/Networking/Resources/DefaultNetworkEndpointConfig.asset` theo thứ tự của NET-001: tham số dòng lệnh (`-address`, `-port`) → biến môi trường (`SG_NET_ADDRESS`, `SG_NET_PORT`) → giá trị trong asset. Asset nằm trong `Resources` vì manager được tạo bằng code (`EnsureInstance`) nên không có tham chiếu serialized; nếu không nạp được, manager ghi `[NET-003][WARN]` và dùng giá trị mặc định nhưng vẫn đọc `-address`/`-port` và `SG_NET_*`. Timeout kết nối (`ConnectTimeoutMs`, `MaxConnectAttempts`, `DisconnectTimeoutMs`) luôn lấy từ asset này, kể cả khi gọi `StartOnlineClient(address, port, protocol)`.

Phiên online chuyển `Failed` khi NGO báo client cục bộ bị ngắt (`OnClientDisconnectCallback`) hoặc khi NGO tự dừng client mà không có sự kiện ngắt (`OnClientStopped`, ví dụ lỗi transport hoặc code khác gọi `NetworkManager.Shutdown()`). Manager tắt transport trước rồi mới phát `Failed`, nên subscriber không thấy phiên NGO còn sống; nếu thử kết nối lại ngay trong handler, lời gọi có thể bị từ chối vì `ShutdownInProgress` và cần thử lại ở frame sau. Client gửi protocol qua `ConnectionData` để server kiểm tra trong connection approval của NET-002. Nếu chưa có `NetworkManager` trong scene, manager tự tạo `NetworkManager` + `UnityTransport` + `NetworkDiagnosticsLogger` và giữ qua các scene.

NGO so sánh hash của `NetworkConfig` giữa client và server khi bắt tay, nếu khác nhau server ngắt kết nối ngay trước khi connection approval chạy và client chỉ nhận lý do chung `disconnected by server`. Vì vậy cả `DedicatedServerBootstrap` và `MatchSessionManager` đều gọi `MatchNetworkConfig.ApplyMatchSettings` (`EnableSceneManagement = false`, `ConnectionApproval = true`, `TickRate = 30` và danh sách `DefaultNetworkPrefabs`), theo bảng ở [Dedicated Server Setup](dedicated-server-setup.md). Nếu không nạp được `Resources/MatchNetworkSettings`, `StartOnlineClient` thất bại ngay với lý do rõ ràng thay vì kết nối rồi bị server ngắt.

## Admission và ghế trong trận

Mỗi Dedicated Server phục vụ một trận, định danh bằng `-matchId`/`SG_SERVER_MATCH_ID` và thể thức `-matchFormat`/`SG_SERVER_MATCH_FORMAT` (xem [Dedicated Server Setup](dedicated-server-setup.md)). `DedicatedServerBootstrap` tạo `MatchRoster` cho trận đó và giao cho `MatchAdmissionService`. Connection approval từ chối với lý do `Match full` khi đã hết ghế; khi NGO báo một Client đã kết nối, service cấp ghế trống thấp nhất rồi gửi `SessionAssignment` qua named message `SG.SessionAssignment`. Nếu hai Client cùng qua approval khi chỉ còn một ghế, Client đến sau bị ngắt kết nối với cùng lý do.

| Ghế | `PlayerId` | `TeamId` | `ActorId` | Spawn point |
| --- | --- | --- | --- | --- |
| 0 | 1 | `TeamA` | 1 | 0 |
| 1 | 2 | `TeamB` | 2 | 1 |
| 2 | 3 | `TeamA` | 3 | 2 |
| 3 | 4 | `TeamB` | 4 | 3 |

1v1 dùng hai ghế đầu, 2v2 dùng cả bốn. Mỗi lần một ghế được cấp, `ControlRevision` của ghế đó tăng thêm 1: khi người chơi ở ghế 2 mất kết nối và một kết nối khác vào lại ghế này, ghế mới có revision `2`, nên command còn mang `CommandContext` revision `1` có thể bị NET-004 từ chối.

Phía Client, phiên Online Client chỉ chuyển `Running` khi nhận được ghế hợp lệ; `MatchSessionManager.LocalAssignment` giữ ghế đó cho UI và Gameplay. Nếu NGO đã báo kết nối nhưng sau `AssignmentTimeoutSeconds` (5 giây) vẫn chưa có ghế, hoặc payload không giải mã được, phiên chuyển `Failed`. Offline Practice và Tutorial nhận một ghế người chơi (ghế 0) trong roster 1v1 cục bộ với match ID `offline-<guid>` hoặc `tutorial-<guid>`; ghế đối thủ do Gameplay/AI lấp, không qua session. Trong First Playable, `OfflineArenaInstaller` trong Arena_Prototype lấp các ghế còn lại bằng người chơi chung màn hình (hot-seat): đến lượt đội nào thì bàn phím điều khiển goblin đội đó, cho tới khi có AI (MOD-16).

Phía server, NET-004 ([Command Routing](command-routing.md)) lấy định danh command bằng `MatchAdmissionService.TryGetCommandContext(clientId)`, truy cập qua `MatchSessionManager.ServerAdmission` hoặc `DedicatedServerBootstrap.Admission`; không dùng `PlayerId` hay `ActorId` do Client gửi. Khi đủ ghế, `CreateSetup(config, arenaId, spawnPoints)` tạo `MatchSetup` cho Match System (`MOD-01`) với roster và spawn theo thứ tự ghế; vị trí spawn là dữ liệu scene nên bên gọi truyền vào.

Bản First Playable cấp ghế theo thứ tự kết nối và chưa kiểm tra credential, nên `UserId` trong roster để trống. Credential do Nakama cấp, `VerifyAdmission` và kênh bảo vệ credential theo [contract kết nối](../contracts/networking-backend-contracts.md#xác-minh-admission) thuộc BE-003. `ActorId` theo ghế là quy ước tạm cho tới khi INT-001 spawn goblin đúng định danh này. Khi trận bắt đầu, `MatchRoster.LockSeatsForMatch()` giữ ghế cho người mất kết nối: `ServerDisconnectController` (NET-008) phát hiện quá `DisconnectDetectionMs`, chuyển quyền cho `BotController` chạy qua `CommandGateway`, chặn người đã chủ động bỏ trận (`Abandon`), và trả quyền cho người kết nối lại ở đầu lượt kế tiếp của đội mình (dừng bot trước rồi tăng `ControlRevision` và đẩy `SessionAssignment` mới qua `SessionAssignmentCodec` v2 kèm `LastRequestId`).

## Phạm vi chưa làm

| Nội dung | Task phụ trách |
| --- | --- |
| Ghép `MatchComposition` cho Dedicated Server và Online Client khi phiên `Running`; Offline Practice và Tutorial đã có `OfflineArenaInstaller` | NET, theo [#95](https://github.com/Tienluat123/scrappy-goblins/issues/95) |
| Credential admission do Nakama cấp | BE-003 (#43) |
| Giữ ghế, AI takeover và reconnect | Đã triển khai trong NET-008 (#41) |
| Nút Offline Practice/Play Online trên Main Menu và chuyển scene | UI-002 (#86), Scene Management `MOD-28` |
| Đồng bộ trạng thái trận | NET-005 (#84) |
| Đăng nhập, lobby và cấp phát server qua Nakama | BE-002 (#42), BE-003 (#43) |
