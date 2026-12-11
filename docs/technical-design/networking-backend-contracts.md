# Giao tiếp Networking và Backend

**DES-002**, bước 3.6, phiên bản `0.1.1`, trạng thái **Draft**, cập nhật 11/12/2026

Luật soạn, Khôi review kỹ thuật, Khoa review tích hợp gameplay tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9). Deadline giữ **12/12/2026**.

## Phạm vi giao tiếp

Tìm được đối thủ chưa có nghĩa là server đã sẵn sàng. Backend cần gắn người chơi với đúng trận, chuẩn bị thông tin kết nối rồi Dedicated Server mới xác nhận quyền tham gia và gửi state ban đầu.

Bản này dùng NGO **2.14.0**, Unity Transport **2.6.0**, Nakama Unity SDK **3.23.0** theo manifest hiện tại. Trách nhiệm giữ theo [Architecture](architecture.md), payload gameplay theo [Shared Data Models 3.4](shared-data-models.md) và [Gameplay Contracts 3.5](gameplay-contracts.md). Các operation và message dưới đây là thiết kế logic, chưa chốt API, RPC hoặc định dạng mạng.

| Ranh giới | Công nghệ và nơi xử lý | Trách nhiệm |
| --- | --- | --- |
| Client ↔ Dedicated Match Server | NGO + Unity Transport, MOD-17/18/19 | Gửi yêu cầu, xác thực người điều khiển, chuyển vào Core/Gameplay rồi đồng bộ kết quả |
| Client ↔ Nakama | Nakama SDK, MOD-20/21/22 | Tài khoản, profile, lobby, matchmaking và truy vấn dữ liệu được phép |
| Dedicated Match Server ↔ Backend | Kênh dịch vụ tin cậy, MOD-18/21/22 | Cấp phát/gắn trận, xác minh admission và lưu kết quả chính thức; giao thức còn TBD |

Nakama không mô phỏng đạn, damage hoặc terrain. Mô hình [session-based multiplayer](https://heroiclabs.com/docs/nakama/concepts/multiplayer/session-based/) hỗ trợ tích hợp server ngoài, nhưng nhóm vẫn phải chọn và nối cơ chế cấp phát. Prototype đề xuất chạy server thủ công; tự động hóa còn chờ NET-002/BE-001, không bổ sung hạ tầng fleet phức tạp.

## Client và Nakama

Dùng lại tính năng tài khoản, phiên và matchmaking trong [Nakama Unity SDK](https://heroiclabs.com/docs/nakama/client-libraries/unity/). Các luật lobby và quyền sửa dữ liệu riêng của game cần xử lý backend, không mặc định SDK đã cung cấp toàn bộ luật đó.

### Authentication và session

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `Authenticate` | Thông tin đăng nhập theo phương thức được chọn | Session |
| `RestoreSession` | Phiên đã lưu | Trạng thái phiên |
| `RefreshSession` | Refresh token | Session cập nhật |
| `Logout` | Phiên hiện tại | Trạng thái đăng xuất |

MOD-20 dùng SDK; phương thức đăng nhập còn TBD.

Sai thông tin thì không cấp quyền.

SDK xử lý phục hồi/refresh/logout phù hợp.

Khôi phục đối tượng session cục bộ không chứng minh server còn chấp nhận token; cần kiểm tra hạn và xử lý backend từ chối.

Logout xóa phiên cục bộ, chính sách thu hồi và tác động lên match đang chạy còn TBD.

### Profile

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `GetProfile` | Phiên hợp lệ | PlayerProfile |
| `UpdateProfile` | Phiên hợp lệ, thay đổi được phép | PlayerProfile cập nhật |

MOD-20/22 dùng API tài khoản/storage hiện có cho trường phù hợp; backend giới hạn trường được sửa.

Client không tự cập nhật thắng/thua hoặc phần thưởng.

Schema profile còn TBD.

### Lobby

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `CreateLobby` | MatchFormat | LobbyState |
| `JoinLobby` | LobbyId | LobbyState |
| `LeaveLobby` | LobbyId | LobbyState sau thao tác |
| `GetLobbyState` | LobbyId | LobbyState |
| `SetReady` | Lobby, trạng thái ready | LobbyState cập nhật |
| `SelectCharacter` | Lobby, CharacterId | Trạng thái thành viên cập nhật |
| `StartMatch` | Lobby hợp lệ | Tiến độ allocation |

MOD-21 xác thực thành viên, sức chứa và quyền vào.

Cách dùng party, match hoặc custom runtime còn TBD; không tự tạo bốn REST API.

Retry không thêm trùng thành viên hoặc tạo phòng mới ngoài ý muốn.

Backend xác nhận membership, lựa chọn hợp lệ và phase phòng.

Không tin state UI tự sửa; khóa lựa chọn, chia đội và leader rời phòng còn TBD.

Backend kiểm tra quyền bắt đầu và roster/readiness theo luật.

Cùng một yêu cầu không cấp hai trận; cơ chế định danh và xử lý roster đổi trong lúc chờ còn TBD.

### LobbyState

| Field đề xuất | Ý nghĩa |
| --- | --- |
| `lobbyId` | Mã phòng |
| `leaderUserId` | Người giữ quyền leader |
| `format` | MatchFormat của phòng |
| `members` | Danh sách LobbyMember |
| `status` | Trạng thái phòng |
| `revision` | Phiên bản phòng |

### LobbyMember

| Field đề xuất | Ý nghĩa |
| --- | --- |
| `userId` | Tài khoản thành viên |
| `displayName` | Tên hiển thị |
| `characterId` | Nhân vật được chọn |
| `teamId` | Đội được xác nhận |
| `isReady` | Trạng thái ready |

Backend sở hữu state phòng; `UserId` được xác thực, còn tên hiển thị không dùng cấp quyền. Các field/enums, mã ticket/allocation và kết quả lỗi cần bổ sung riêng, chưa sửa model 3.4. Khi thay đổi lobby/ticket không rõ đã thành công hay chưa, Client đọc lại state hiện tại trước khi tạo yêu cầu mới.

### Matchmaking

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `StartMatchmaking` | Format, điều kiện tìm | Ticket tìm trận |
| `CancelMatchmaking` | Ticket đang theo dõi | Trạng thái hủy |

MOD-21 dùng SDK Matchmaker; điều kiện 1v1/2v2 và nhóm đồng đội cần review.

Theo dõi ticket cùng vòng đời tìm, phân xử hủy đồng thời tìm thấy còn TBD.

### Thông báo tìm trận và allocation

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `MatchFound` | Thông báo đúng ticket | Tiến độ tìm được người |
| `MatchAllocated` | Thông báo đúng allocation | MatchConnectionInfo |
| `AllocationFailed` | Thông báo đúng allocation | Trạng thái thất bại |

Found chỉ xác nhận tìm được người.

Chỉ báo Allocated khi server sẵn sàng và credential hợp lệ; không tự kết nối theo thông báo cũ của lượt tìm đã bỏ.

## Kết nối vào Match Server

`MatchConnectionInfo` do backend/allocation tin cậy cung cấp cho đúng người chơi. Đây là model đề xuất, chưa phải dữ liệu gửi thẳng vào NGO ConnectionData.

| Field đề xuất | Kiểu và ý nghĩa |
| --- | --- |
| `matchId` | `MatchId`, khớp trận được cấp |
| `serverAddress` | `string`, endpoint server được backend xác nhận |
| `serverPort` | `ushort`, cổng hợp lệ khác 0 |
| `admissionCredential` | `string` nhạy cảm, chứng minh quyền vào trận; không phải server secret |
| `expiresAt` | Thời điểm hết hiệu lực theo UTC, kiểu/định dạng còn TBD |
| `protocolVersion` | `string`, phiên bản giao tiếp mà server có thể chấp nhận; quy tắc tương thích còn TBD |

### Xác minh admission

| Bước kiểm tra | Yêu cầu |
| --- | --- |
| Nguồn credential | Do bên được tin cậy cấp |
| Thời hạn | Còn hiệu lực |
| Match | Khớp trận được cấp |
| Người chơi và roster | Khớp dữ liệu backend tin cậy |
| Quyền điều khiển | Khớp actor được phép điều khiển |

MOD-18 ánh xạ kết nối NGO → UserId → PlayerId → các EntityId được điều khiển, rồi tạo CommandContext. ID Client tự khai hoặc quyền sở hữu NetworkObject riêng lẻ không thay được bước xác minh.

Credential của người/trận khác bị từ chối. Cách chống sử dụng lại và xác minh local hay gọi backend còn TBD.

### Bảo vệ credential

NGO Connection Approval không tự mã hóa hoặc xác thực dữ liệu credential. Không gửi mật khẩu hoặc session token qua approval chưa được bảo vệ; Khôi phải chốt kênh bảo vệ và credential phù hợp trước implementation. Điểm này đã đối chiếu với tài liệu `basics/connection-approval.md` trong package NGO 2.14.0 đã cài; [hướng dẫn Connection Approval của Unity](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-3.x.x/com.unity.netcode.gameobjects/Documentation~/basics/connection-approval.md#connection-data-security) cũng nêu giới hạn đó.

### Khởi tạo sau admission

Sau approval, Client nhận baseline được phép xem và hoàn tất khởi tạo scene/terrain trước khi báo `ClientReady`. Server đối chiếu match và phiên baseline đang chờ, không tin cờ ready do Client tự gửi để cấp quyền sớm. Điều kiện bắt đầu trận và thời gian chờ người chưa sẵn sàng thuộc DES-003.

## Message gameplay

Các ID NET dưới đây chỉ để tra cứu, không yêu cầu một RPC cho mỗi dòng. Cột kênh là đề xuất để prototype, chưa chốt mapping vào NetworkVariable, RPC hoặc custom message. Reliable không bảo đảm một hành động chỉ chạy một lần, cũng không tạo thứ tự chung giữa phản hồi, event và state.

### Client gửi Server

MOD-17 gửi, MOD-18 kiểm tra người gửi/kích thước/định dạng rồi tạo ngữ cảnh và gọi dispatcher. Command rời rạc giữ metadata `matchId`, `requestId`, `turnId`, `actorId`, `type` của 3.4; `UserId`/quyền điều khiển lấy từ kết nối đã xác thực.

#### NET-01 `MoveInput`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `MoveInput`, MOD-06; chi phí qua MOD-07 |

Unreliable với input mới thay input cũ.

Kiểm tra actor/turn, axis hữu hạn và sequence.

Mẫu cũ/lặp không ghi đè mới hoặc tính phí lại; không trả CommandResult cho mỗi mẫu.

#### NET-02 `JumpRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `JumpCommand`, MOD-06/07 |

Reliable, kiểm tra quyền, trạng thái và chi phí rồi thực thi thống nhất.

Retry dùng cùng RequestId.

#### NET-03 `FireRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `FireCommand`, MOD-09/07 và Inventory nếu luật yêu cầu |

Reliable, kiểm tra vũ khí, góc/lực và tài nguyên.

Retry không trừ phí/spawn lại.

Không nhận damage hoặc điểm nổ do Client tự tính.

#### NET-04 `DigRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `DigCommand`, MOD-10 và nơi giữ chi phí/phần thưởng |

Reliable, mục tiêu và payload đào còn TBD; giữ tính nhất quán cùng tiến độ collider của 3.5.

#### NET-05 `CraftRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `CraftCommand`, MOD-12 điều phối MOD-11/07 |

Reliable, công thức/quyền mở/tài nguyên hợp lệ; không cấp sản phẩm hoặc tiêu hao một phần.

#### NET-06 `AbilityRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `UseAbilityCommand`, MOD-13 cùng nơi áp dụng hiệu ứng |

Reliable, kiểm tra mục tiêu, giới hạn và phí theo luật còn TBD; retry không lặp sử dụng.

#### NET-07 `SelectWeaponRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `SelectWeaponCommand`, MOD-09 đọc MOD-11 |

Reliable, vũ khí phải được phép chọn và thuộc Inventory; không đổi các projectile đã tồn tại.

#### NET-08 `EndTurnRequest`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `EndTurnCommand`, MOD-02 |

Reliable, chỉ nhận trong điều kiện hợp lệ.

Chưa mặc định một người kết thúc lượt cả đội; ý nghĩa theo DES-003.

#### NET-09 `ClientReady`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | Match và định danh baseline/phiên khởi tạo, model còn TBD; MOD-18 giữ tiến độ kết nối |

Reliable, chỉ chấp nhận sau admission và đúng baseline đang chờ.

Gửi lại cùng trạng thái không khởi tạo actor/trận lần nữa.

### Kiểm tra command và dừng input

Với command mới, Core kiểm tra lượt/phase, Character kiểm tra trạng thái, nơi sở hữu kiểm tra tài nguyên, Gameplay tính kết quả. Với request đã xử lý, xác thực lại rồi tra cache **trước** khi xét lượt/tài nguyên hiện tại, trả `CommandResult` cũ; không từ chối một retry hợp lệ chỉ vì lượt đã đổi. RequestId giống nhưng payload khác trả `RequestConflict`.

Khi thả phím, Client tiếp tục gửi ý định dừng với sequence mới theo cửa sổ gửi cần chốt. Server cũng phải ngừng ý định cũ khi input hết hạn, mất quyền, disconnect hoặc đóng pha điều khiển; một packet dừng bị mất không được khiến nhân vật chạy mãi. Thời hạn, nhịp gửi và sequence khi đổi kết nối còn TBD, không dừng trọng lực/knockback hoặc đạn đang Resolve.

### Server gửi Client

MOD-19 lấy state/event đã xác nhận từ nơi sở hữu, gắn revision/tick và lọc người nhận; MOD-17 cập nhật bản sao. Baseline đi trước các delta phụ thuộc nó. Dữ liệu cũ/lặp không kéo state lùi, cũng không chạy gameplay lần nữa.

#### NET-10 `CommandResult`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | Model cùng tên từ dispatcher |

Reliable về người yêu cầu.

Ghép RequestId, không dùng revision cũ để ghi đè state mới.

Accepted không đồng nghĩa impact hoàn tất.

#### NET-11 `InitialMatchState`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `StateUpdate` dạng baseline từ bản đọc Game State và các owner |

Reliable cho người đã được admission, lọc quyền xem.

Không coi baseline từng phần là đã sẵn sàng; giới hạn/chia phần còn TBD.

#### NET-12 `MatchStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `MatchState`, MOD-01 |

State có revision, đề xuất Reliable/NetworkVariable; người trong trận được phép nhận.

#### NET-13 `TurnStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `TurnState`, MOD-02 |

State có revision, đề xuất Reliable.

Deadline server để hiển thị timer là phần mở rộng cần review; Client không tự chuyển lượt khi đồng hồ UI hết.

#### NET-14 `CharacterStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `CharacterState`, MOD-05 |

State có revision, đề xuất Reliable; quyền xem theo luật.

Health chỉ lấy từ state server.

#### NET-15 `MovementStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `MovementState`, MOD-06 |

Snapshot/NetworkTransform server-authoritative, đề xuất Unreliable cho mẫu có thể thay thế.

Chỉ nhận mẫu mới, interpolation và tần suất còn TBD.

#### NET-16 `EnergyStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `EnergyState`, MOD-07 |

State có revision, đề xuất Reliable; lọc theo quyền xem, không tự tính lại từ event bắn.

#### NET-17 `InventoryStateUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `InventoryState`, MOD-11 |

Targeted Reliable cho owner; mở rộng người xem chỉ khi luật cho phép.

Giữ revision và tính nhất quán với phần tài nguyên cùng hành động.

#### NET-18 `ProjectileEvent`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `ProjectileState`, `ProjectileSpawned`/`ProjectileExploded`, MOD-09 |

Spawn/despawn và kết quả vòng đời phải được phục hồi từ state đáng tin cậy.

Chuyển động dùng mẫu mới; hiệu ứng dùng EventId chống lặp.

Delivery chi tiết còn TBD.

#### NET-19 `TerrainUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `TerrainState`/`TerrainUpdate`, MOD-10; MOD-19 đóng gói |

Đề xuất Reliable có giới hạn kích thước/chia phần; đúng baseRevision mới áp dụng.

Không dùng kênh này nhận lệnh phá từ Client.

#### NET-20 `EnvironmentUpdate`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | `EnvironmentState`, `HazardState` và event, MOD-15 |

State duy trì đề xuất Reliable, hiệu ứng theo EventId.

Ai được xem từng hazard còn TBD.

#### NET-21 `MatchResult`

| Nội dung | Dữ liệu |
| --- | --- |
| Payload và nguồn state | Model cùng tên, MOD-01 |

Reliable cho người trong trận; cùng MatchId không mở kết quả/cấp thưởng lại.

Backend persistence là bước riêng qua server tin cậy.

### State và event

Health, Energy, Inventory và lượt là state cần duy trì; NetworkVariables hoặc state messages là ứng viên. Hiệu ứng nổ/âm thanh là event nhất thời, có thể chọn kênh khác nếu mất event không làm sai state. UI mở lại đọc state hiện tại, không trừ Health vì nhận `ProjectileExploded`. Không gửi toàn bộ GameStateSnapshot mỗi frame; tick rate, tần suất, visibility và cách nhóm thay đổi tài nguyên cùng hành động chờ prototype/review.

## Đồng bộ terrain

Server sở hữu mask và collider chính thức. Client chỉ áp dụng thay đổi được server xác nhận; cùng phép phá không mặc định cho kết quả giống nhau trên mọi máy.

| Phương án | Điểm cần kiểm chứng |
| --- | --- |
| Full mask | Dễ đối chiếu và phục hồi, nhưng dữ liệu lớn; cần giới hạn/chia phần |
| Destruction operations | Gọn, nhưng cần cùng cấu hình và cách raster hóa; chênh pixel có thể tích lũy |
| Terrain delta | Gửi phần mask thay đổi, giảm phụ thuộc tái dựng phép phá; cần định dạng và quản lý vùng |

### Phương án prototype

Đề xuất thử operations + revision trước, kèm baseline mask hoặc delta chính thức để phục hồi. Revision khớp chỉ chứng minh chuỗi cập nhật, không chứng minh nội dung pixel khớp; cần phép đối chiếu nội dung trong prototype, thuật toán và thời điểm còn TBD.

### TerrainUpdate

Giữ tên và kiểu từ 3.4.

| Field | Kiểu đề xuất |
| --- | --- |
| `matchId` | `MatchId` |
| `terrainId` | `TerrainId` |
| `baseRevision` | `Revision` (`ulong`) |
| `terrainRevision` | `Revision` (`ulong`) |

Payload operation, vùng ảnh hưởng, đơn vị và dữ liệu kiểm tra còn TBD. Không lấy ví dụ bán kính pixel làm balance hoặc đổi đơn vị world units của model gốc.

### Thứ tự cập nhật và resync

Server đánh số thay đổi chồng lấn theo thứ tự thực thi đã xác nhận. Client có đúng base thì áp dụng một lần; update cũ/lặp bỏ qua, thiếu base thì giữ trạng thái chưa đồng bộ và yêu cầu baseline mới thay vì áp dụng tùy ý. Trong lúc nhận baseline, phải nối được các thay đổi đến sau revision đó hoặc lấy lại baseline, không ghép các phần thuộc hai phiên khác nhau. Thứ tự phân xử hai hành động cùng nhịp vẫn thuộc luật chưa chốt.

### Tiến độ collider và Resolution

Terrain báo tiến độ dựng collider riêng theo revision. Server không hoàn tất Resolution khi terrain liên quan còn pending/lỗi; event `TerrainChanged` không thay kiểm tra này. Client cũng theo dõi phần dựng lại của mình để không báo sẵn sàng trên baseline chưa dùng được. Cách báo mismatch, request resync, kiểm tra nội dung và dữ liệu progress là bổ sung cần review với Khoa/Khôi; chưa chọn thuật toán cuối.

## Match Server và Backend

Các operation sau cần danh tính server đã xác thực và quyền gắn với match/allocation. Hình thức HTTP, Nakama runtime RPC hoặc kênh dịch vụ khác còn TBD. Đây không phải API cho Unity Client gọi bằng server secret.

### RegisterServer

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server → Backend |
| Dữ liệu vào | Danh tính instance và khả năng kết nối |
| Kết quả | đăng ký được xác nhận |

Xác minh server; registry/cơ chế theo dõi còn TBD, có thể đơn giản hóa cho prototype chạy thủ công.

### AllocateMatch

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Backend → allocator/Server |
| Dữ liệu vào | MatchId, roster/configuration tin cậy |
| Kết quả | allocation/endpoint |

Một lượt cấp phát có định danh ổn định, retry không tạo hai match; thông báo sẵn sàng phải khớp instance được chọn.

### VerifyAdmission

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server ↔ Backend hoặc xác minh local |
| Dữ liệu vào | Credential và match/roster tin cậy |
| Kết quả | quyền tham gia |

Kiểm tra nguồn, hạn, người và phiên bản tương thích.

Không lấy UserId trong request làm bằng chứng.

Cách ký/xác minh còn TBD.

### NotifyMatchStarted

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server → Backend |
| Dữ liệu vào | MatchId và allocation được gắn |
| Kết quả | xác nhận bắt đầu |

Chỉ instance được ủy quyền báo lifecycle; gửi lại không tạo bản ghi trận mới.

### SubmitMatchResult

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server → Backend |
| Dữ liệu vào | `MatchResult` từ MOD-01 và danh tính instance |
| Kết quả | receipt lưu kết quả |

Kiểm tra match/roster/instance rồi lưu idempotent theo MatchId.

Cùng nội dung trả receipt cũ; nội dung mâu thuẫn phải báo conflict để xử lý, không ghi đè hoặc cấp thưởng lại.

### ReleaseMatch

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server → Backend/allocator |
| Dữ liệu vào | MatchId và allocation |
| Kết quả | trạng thái giải phóng |

Retry không giải phóng instance của match khác.

Không xóa mất kết quả còn chờ lưu; thứ tự shutdown, retry và lưu bền khi crash còn TBD.

### Xác nhận đã lưu kết quả

Receipt kết quả chỉ thành công khi lưu trữ và các thay đổi liên quan được bảo đảm nhất quán. Giữ trạng thái chờ khi mất phản hồi, gửi lại an toàn cùng kết quả, không khẳng định đã lưu chỉ vì Client đã thấy Results. Schema receipt, cơ chế commit và chính sách giữ kết quả qua server restart cần thiết kế trong BE-001; không thêm thưởng hoặc thống kê ngoài phạm vi được duyệt.

## Lỗi, bảo mật và quyết định còn mở

| Tình huống | Hành vi yêu cầu |
| --- | --- |
| Đăng nhập/phiên không hợp lệ | Không cấp quyền; refresh nếu được phép hoặc yêu cầu đăng nhập lại. Hết phiên khi đang chơi không tự thành luật xử thua. |
| Lobby đầy, thao tác không có quyền hoặc kết quả matchmaking cũ | Backend từ chối/đối chiếu vòng đời hiện tại, UI đọc lại state. Phân xử cancel/found/allocation đồng thời còn TBD. |
| Server không sẵn sàng, credential sai/hết hạn, version lệch | Không cho điều khiển, trả trạng thái lỗi kết nối phù hợp; không áp dụng retry vô hạn hoặc tự vào trận khác. Timeout/cách thử lại còn TBD. |
| Command mới sai actor/lượt/tham số | Authority từ chối với lỗi gameplay đã có, không sửa state. Lỗi kết nối/backend tách khỏi ActionError, chưa tự thêm enum lỗi. |
| Mất phản hồi command hoặc submit kết quả | Giữ trạng thái chờ và gửi lại cùng định danh/nội dung theo quy tắc, không tự hoàn tài nguyên hoặc ghi kết quả lần nữa. |
| Thiếu state/terrain baseline | Ngừng áp dụng delta phụ thuộc, đồng bộ lại; không ghi state cũ đè state mới hoặc giả định collider đã sẵn sàng. |
| Người chơi disconnect hoặc server crash | Dừng ý định input cũ; reconnect, xử thua, 2v2 thiếu người, giữ match và khôi phục kết quả còn TBD theo DES-003/NET-002/BE-001. Không bổ sung host migration hoặc spectator. |

MOD-18 giới hạn kích thước/tần suất message và kiểm tra giá trị hữu hạn, cấu hình/target hợp lệ trước khi chuyển vào gameplay. MOD-19 lọc state từ nguồn trước khi gửi; không gửi toàn bộ Inventory đối thủ rồi chỉ ẩn bằng UI. Credential/token không ghi vào log hoặc file repository; server secrets chỉ nằm phía dịch vụ tin cậy. Kênh bảo vệ, lưu token, giới hạn gói và rate limit phải được Khôi chốt, không xem approval hoặc SDK tồn tại là bằng chứng cấu hình đã an toàn.

| Bổ sung cần review, chưa sửa 3.4 | Người phối hợp và điểm chặn implementation |
| --- | --- |
| PlayerProfile, LobbyState/Member, trạng thái phòng/ticket/allocation và lỗi backend | Khôi + Luật; chốt phương thức login, field cho phép sửa, chia đội, lựa chọn/ready và lifecycle tìm trận |
| MatchConnectionInfo, admission và ánh xạ phiên kết nối | Khôi; chốt allocator, trust, expiry/replay, protocol compatibility và bảo vệ credential |
| Baseline identity, ClientReady, nhóm revision tài nguyên và vòng đời sequence | Khôi + Khoa; chốt kích thước, ordering, visibility, input expiry và reconnect theo scope |
| Terrain payload/resync/content check và progress collider | Khoa + Khôi; prototype giữa các máy, lỗi tái dựng và điều kiện Resolve theo DES-003 |
| Server identity/allocation, result receipt/conflict và retry bền vững | Khôi; chốt quyền báo kết quả, chống ghi trùng và xử lý restart trong BE-001 |

### Đối chiếu tên với hướng dẫn đầu vào

Giữ thuật ngữ và kiểu dữ liệu theo 3.4, không tạo bộ tên thứ hai.

| Tên trong ví dụ đầu vào | Tên giữ trong tài liệu |
| --- | --- |
| `CommandId` | `requestId` |
| `ActionResult` | `CommandResult` |
| `PreviousRevision` | `baseRevision` |
| `NewRevision` | `terrainRevision` |
| `uint` cho terrain revision | `Revision: ulong` |

Cách dùng Nakama/custom backend, kênh truyền và model mới vẫn là đề xuất. Các bản Draft 3.4/3.5 chưa phải schema đã được nhóm duyệt.

## Kiểm chứng sau khi triển khai

Các ca sau là tiêu chí thiết kế cho Technical Prototype/First Playable, **chưa chạy hoặc đạt ở bước tài liệu này**. Khôi phối hợp Khoa kiểm tra mạng/gameplay, Luật kiểm tra trạng thái hiển thị.

| Ca kiểm tra | Kết quả cần quan sát |
| --- | --- |
| Admission và baseline | Người thuộc roster/đúng version vào được server, nhận đúng state rồi mới sẵn sàng; credential sai/hết hạn và giả PlayerId bị từ chối |
| 1v1 và 2v2 | Hai/bốn Client nhận đúng đội, PlayerId và actor điều khiển; hai đồng đội cùng hành động, không dùng nhầm tài nguyên |
| Command sai, cũ và lặp | Request mới sai lượt/tham số bị từ chối; Fire gửi lại cùng ID chỉ tạo một lần, kể cả retry sau đổi lượt; khác payload trả RequestConflict |
| Movement mất/đảo gói | Sequence cũ không ghi đè mới, mất packet dừng không chạy mãi; dừng ý định không làm mất knockback |
| State và quyền xem | Baseline trước delta; phản hồi cũ không rollback state, event không tự trừ Health/cấp tài nguyên; Inventory chỉ đến người được phép |
| Terrain chồng lấn/mất update | Mask và collider khớp server theo tiêu chí nội dung cần chốt; thiếu revision được phát hiện/phục hồi, Resolution chờ đúng collider |
| **150 ms RTT** | Mô phỏng RTT hai chiều đúng mốc, ghi lỗi đồng bộ/khả năng điều khiển; tiêu chí chấp nhận và ngưỡng đo cụ thể cần review, không tự coi lag là đạt |
| Lobby/matchmaking lỗi và race | Thử mất phiên, hủy cùng lúc tìm thấy, cấp phát thất bại và thông báo đến muộn; không kết nối nhầm match hoặc cấp hai allocation |
| SubmitMatchResult trùng/mâu thuẫn | Cùng MatchId/nội dung chỉ lưu và áp dụng một lần; payload khác bị phát hiện, Client hoặc server không được ủy quyền không thể ghi kết quả |
| Disconnect/crash | Sau khi chốt policy, kiểm tra input dừng, kết quả đang chờ và luồng UI đúng policy; không tự nghiệm thu reconnect hoặc phục hồi chưa nằm trong scope |
