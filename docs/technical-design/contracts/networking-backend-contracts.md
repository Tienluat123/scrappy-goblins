# Giao tiếp Networking và Backend

**DES-002**, bước 3.6, phiên bản `0.2.0`, trạng thái **Draft**, cập nhật 12/12/2026. Luật soạn, Khôi review kỹ thuật, Khoa review tích hợp gameplay tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9). Deadline giữ **12/12/2026**.

## Phạm vi giao tiếp

Tìm được đối thủ chưa có nghĩa là server đã sẵn sàng. Backend cần gắn người chơi với đúng trận, chuẩn bị thông tin kết nối rồi Dedicated Server mới xác nhận quyền tham gia và gửi state ban đầu.

Bản này dùng NGO **2.14.0**, Unity Transport **2.6.0**, Nakama Unity SDK **3.23.0** theo manifest hiện tại. Trách nhiệm giữ theo [Architecture](../architecture/architecture.md), payload gameplay theo [Shared Data Models 3.4](shared-data-models.md) và [Gameplay Contracts 3.5](gameplay-contracts.md). Các operation và message dưới đây là thiết kế logic, chưa chốt API, RPC hoặc định dạng mạng.

| Ranh giới | Công nghệ và nơi xử lý | Trách nhiệm |
| --- | --- | --- |
| Client ↔ Dedicated Match Server | NGO + Unity Transport, MOD-17/18/19 | Gửi yêu cầu, xác thực người điều khiển, chuyển vào Core/Gameplay rồi đồng bộ kết quả |
| Client ↔ Nakama | Nakama SDK, MOD-20/21/22 | Tài khoản, profile, lobby, matchmaking và truy vấn dữ liệu được phép |
| Dedicated Match Server ↔ Backend | Kênh dịch vụ tin cậy, MOD-18/21/22 | Cấp phát/gắn trận, xác minh admission và lưu kết quả chính thức; giao thức còn TBD |

Nakama không mô phỏng đạn, damage hoặc terrain. Mô hình [session-based multiplayer](https://heroiclabs.com/docs/nakama/concepts/multiplayer/session-based/) hỗ trợ tích hợp server ngoài, nhưng nhóm vẫn phải chọn và nối cơ chế cấp phát. Prototype đề xuất chạy server thủ công; tự động hóa chờ task triển khai phù hợp theo [review 3.8](../reviews/architecture-review.md), không bổ sung hạ tầng fleet phức tạp.

## Client và Nakama

Dùng lại tính năng tài khoản, phiên và matchmaking trong [Nakama Unity SDK](https://heroiclabs.com/docs/nakama/client-libraries/unity/). Các luật lobby và quyền sửa dữ liệu riêng của game cần xử lý backend, không mặc định SDK đã cung cấp toàn bộ luật đó.

### Authentication và session

**Schema TBD:** phương thức login, PlayerProfile/field được sửa và request/result dịch vụ cần review với Luật; không đưa token vào model gameplay.

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `Authenticate` | Thông tin đăng nhập theo phương thức được chọn | Session |
| `RestoreSession` | Phiên đã lưu | Trạng thái phiên |
| `RefreshSession` | Refresh token | Session cập nhật |
| `Logout` | Phiên hiện tại | Trạng thái đăng xuất |

MOD-20 dùng SDK; phương thức đăng nhập còn TBD. Sai thông tin thì không cấp quyền. SDK xử lý phục hồi/refresh/logout phù hợp. Khôi phục đối tượng session cục bộ không chứng minh server còn chấp nhận token; cần kiểm tra hạn và xử lý backend từ chối. Logout xóa phiên cục bộ, chính sách thu hồi và tác động lên match đang chạy còn TBD.

### Profile

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `GetProfile` | Phiên hợp lệ | PlayerProfile |
| `UpdateProfile` | Phiên hợp lệ, thay đổi được phép | PlayerProfile cập nhật |

MOD-20/22 dùng API tài khoản/storage hiện có cho trường phù hợp; backend giới hạn trường được sửa. Client không tự cập nhật thắng/thua hoặc phần thưởng. Schema profile còn TBD.

### Lobby

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `CreateLobby` | MatchFormat | LobbyState |
| `JoinLobby` | LobbyId | LobbyState |
| `LeaveLobby` | LobbyId | LobbyState sau thao tác |
| `GetLobbyState` | LobbyId | LobbyState |
| `SetReady` | Lobby, trạng thái ready | LobbyState cập nhật |
| `SelectCharacter` | Lobby, CharacterId | Trạng thái thành viên cập nhật |
| `SetBot` | Lobby, đội hoặc mã AI, độ khó (trống là bỏ AI) | LobbyState cập nhật; chỉ host được gọi |
| `StartMatch` | Lobby hợp lệ | Tiến độ allocation |

MOD-21 xác thực thành viên, sức chứa và quyền vào. Cách dùng party, match hoặc custom runtime còn TBD; không tự tạo bốn REST API. Retry không thêm trùng thành viên hoặc tạo phòng mới ngoài ý muốn. Backend xác nhận membership, lựa chọn hợp lệ và phase phòng. Không tin state UI tự sửa; khóa lựa chọn, chia đội và leader rời phòng còn TBD. Backend kiểm tra quyền bắt đầu và roster/readiness theo luật. Cùng một yêu cầu không cấp hai trận; cơ chế định danh và xử lý roster đổi trong lúc chờ còn TBD.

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
| `isReady` | Trạng thái ready; AI luôn sẵn sàng |
| `botDifficulty` | `Easy`, `Normal` hoặc `Hard` nếu AI giữ chỗ này; không có với người chơi |

Backend sở hữu state phòng; `UserId` được xác thực, còn tên hiển thị không dùng cấp quyền. Các field/enums, mã ticket/allocation và kết quả lỗi là schema đề xuất cần review. Khi thay đổi lobby/ticket không rõ đã thành công hay chưa, Client đọc lại state hiện tại trước khi tạo yêu cầu mới.

### Matchmaking

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `StartMatchmaking` | Format, điều kiện tìm | Ticket tìm trận |
| `CancelMatchmaking` | Ticket đang theo dõi | Trạng thái hủy |

MOD-21 dùng SDK Matchmaker; điều kiện 1v1/2v2 và nhóm đồng đội cần review. Theo dõi ticket cùng vòng đời tìm, phân xử hủy đồng thời tìm thấy còn TBD.

### Thông báo tìm trận và allocation

| Operation | Dữ liệu vào | Kết quả |
| --- | --- | --- |
| `MatchFound` | Thông báo đúng ticket | Tiến độ tìm được người |
| `MatchAllocated` | Thông báo đúng allocation | MatchConnectionInfo |
| `AllocationFailed` | Thông báo đúng allocation | Trạng thái thất bại |

Found chỉ xác nhận tìm được người. Chỉ báo Allocated khi server sẵn sàng và credential hợp lệ; không tự kết nối theo thông báo cũ của lượt tìm đã bỏ.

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

**Schema TBD:** allocator, trust/expiry/replay, phiên kết nối và protocol compatibility. Credential không gửi qua kênh chưa được bảo vệ.

### Xác minh admission

| Bước kiểm tra | Yêu cầu |
| --- | --- |
| Nguồn credential | Do bên được tin cậy cấp |
| Thời hạn | Còn hiệu lực |
| Match | Khớp trận được cấp |
| Người chơi và roster | Khớp dữ liệu backend tin cậy |
| Quyền điều khiển | Khớp actor được phép điều khiển |

MOD-18 ánh xạ kết nối NGO → UserId → PlayerId → actorId và ControlAssignment được điều khiển, rồi tạo CommandContext. ID Client tự khai hoặc quyền sở hữu NetworkObject riêng lẻ không thay được bước xác minh. Credential của người/trận khác bị từ chối. Cách chống sử dụng lại và xác minh local hay gọi backend còn TBD.

### Bảo vệ credential

NGO Connection Approval không tự mã hóa hoặc xác thực dữ liệu credential. Không gửi mật khẩu hoặc session token qua approval chưa được bảo vệ; Khôi phải chốt kênh bảo vệ và credential phù hợp trước implementation. [Hướng dẫn Connection Approval của Unity](https://github.com/Unity-Technologies/com.unity.netcode.gameobjects/blob/develop-3.x.x/com.unity.netcode.gameobjects/Documentation~/basics/connection-approval.md#connection-data-security) cũng nêu giới hạn đó.

### Khởi tạo sau admission

**Schema TBD:** baseline identity, ClientReady, nhóm revision tài nguyên và vòng đời sequence. Giới hạn/chia gói và kiểm tra cấu hình cần prototype trước khi chốt readiness.

Payload ClientReady **Draft**:

```text
MatchId matchId
string baselineId
Revision matchRevision
(TerrainId, Revision)[] colliderRevisions
```

Server đối chiếu baseline đã gửi và revision đang cần, không tin cờ ready đơn thuần. Tên/kiểu baseline identity và việc thay baseline trong lúc load vẫn cần review. Một Client chỉ điều khiển một actor; ControlAssignment và phiên kết nối phải khớp để input cũ không có quyền sau chuyển người/bot.

Sau approval, Client nhận baseline được phép xem và hoàn tất khởi tạo scene/terrain trước khi báo `ClientReady`. Server đối chiếu match và phiên baseline đang chờ, không tin cờ ready do Client tự gửi để cấp quyền sớm. Điều kiện bắt đầu trận và thời gian chờ người chưa sẵn sàng thuộc DES-003.

## Message gameplay

Registry **Draft** cho giao tiếp logic; NET ID chỉ để tra cứu, không phải mã wire hoặc yêu cầu một RPC/mỗi dòng. Delivery là đề xuất prototype. Reliable không thay idempotency và không tạo thứ tự chung giữa phản hồi, event và state.

MOD-17 gửi command, MOD-18 xác minh nguồn/kích thước/định dạng và tạo CommandContext từ kết nối đã admission; dispatcher áp dụng [validation/retry](interface-contracts.md). MOD-19 đọc state đã xác nhận, gắn revision/tick và lọc người nhận; MOD-17 cập nhật bản sao, không chạy gameplay lại.

| ID | Message | Direction | Payload / nguồn state | Delivery và xử lý riêng |
| --- | --- | --- | --- | --- |
| NET-01 | MoveInput | C → S | `MoveInput`, MOD-06; chi phí qua MOD-07 | Unreliable với input mới thay input cũ. Kiểm tra actor/turn, axis hữu hạn và sequence. Mẫu cũ/lặp không ghi đè mới hoặc tính phí lại; không trả CommandResult cho mỗi mẫu. |
| NET-02 | JumpRequest | C → S | `JumpCommand`, MOD-06/07 | Reliable, kiểm tra quyền, trạng thái và chi phí rồi thực thi thống nhất. Retry dùng cùng RequestId. |
| NET-03 | FireRequest | C → S | `FireCommand`, MOD-09/07 và Inventory nếu luật yêu cầu | Reliable, kiểm tra vũ khí, góc/lực và tài nguyên. Retry không trừ phí/spawn lại. Không nhận damage hoặc điểm nổ do Client tự tính. Gắn ChargeId theo charge lifecycle, release/timeout chống trùng cùng phát. |
| NET-04 | UseItemRequest | C → S | `UseItemCommand`, MOD-09 | Reliable; chỉ vật phẩm Click đang chọn. Đào bằng Shovel đi qua StartCharge/CancelCharge (NET-22, NET-24), giữ tính nhất quán cùng tiến độ collider của 3.5. |
| NET-05 | CraftRequest | C → S | `CraftCommand`, MOD-12 điều phối MOD-11/07 | Reliable, công thức/quyền mở/tài nguyên hợp lệ; không cấp sản phẩm hoặc tiêu hao một phần. |
| NET-06 | AbilityRequest | C → S | `UseAbilityCommand`, MOD-13 cùng nơi áp dụng hiệu ứng | Reliable, kiểm tra mục tiêu, giới hạn và phí theo luật còn TBD; retry không lặp sử dụng. |
| NET-07 | SelectWeaponRequest | C → S | `SelectWeaponCommand`, MOD-09 đọc MOD-11 | Reliable, vũ khí phải được phép chọn và thuộc Inventory; không đổi các projectile đã tồn tại. |
| NET-08 | EndTurnRequest | C → S | `EndTurnCommand`, MOD-02 | Reliable; hoàn tất riêng actor, cả đội theo 4.1.3. |
| NET-09 | ClientReady | C → S | Match và định danh baseline/phiên khởi tạo, model còn TBD; MOD-18 giữ tiến độ kết nối | Reliable, chỉ chấp nhận sau admission và đúng baseline đang chờ. Gửi lại cùng trạng thái không khởi tạo actor/trận lần nữa. |
| NET-10 | CommandResult | S → C | Model cùng tên từ dispatcher | Reliable về người yêu cầu. Ghép RequestId, không dùng revision cũ để ghi đè state mới. Accepted không đồng nghĩa impact hoàn tất. |
| NET-11 | InitialMatchState | S → C | `StateUpdate` dạng baseline từ bản đọc Game State và các owner | Reliable cho người đã được admission, lọc quyền xem. Không coi baseline từng phần là đã sẵn sàng; giới hạn/chia phần còn TBD. |
| NET-12 | MatchStateUpdate | S → C | StateUpdate batch từ MOD-19 và các owner | Reliable đề xuất; delta MatchState, PlayerState/ControlAssignment, LootState, WeaponSelectionState, AbilityState và ResolutionState; lọc theo người nhận, không chỉ gửi ở baseline |
| NET-13 | TurnStateUpdate | S → C | `TurnState`, MOD-02 | Reliable; gồm ActorActionState và deadline authority. Client không tự chuyển lượt. |
| NET-14 | CharacterStateUpdate | S → C | `CharacterState`, MOD-05 | State có revision, đề xuất Reliable; quyền xem theo luật. Health chỉ lấy từ state server. |
| NET-15 | MovementStateUpdate | S → C | `MovementState`, MOD-06 | Snapshot/NetworkTransform server-authoritative, đề xuất Unreliable cho mẫu có thể thay thế. Chỉ nhận mẫu mới, interpolation và tần suất còn TBD. |
| NET-16 | EnergyStateUpdate | S → C | `EnergyState`, MOD-07 | State có revision, đề xuất Reliable; lọc theo quyền xem, không tự tính lại từ event bắn. |
| NET-17 | InventoryStateUpdate | S → C | `InventoryState`, MOD-11 | Targeted Reliable cho owner; mở rộng người xem chỉ khi luật cho phép. Giữ revision và tính nhất quán với phần tài nguyên cùng hành động. |
| NET-18 | ProjectileEvent | S → C | `ProjectileState`, `ProjectileSpawned`/`ProjectileExploded`, MOD-09 | Spawn/despawn và kết quả vòng đời phải được phục hồi từ state đáng tin cậy. Chuyển động dùng mẫu mới; hiệu ứng dùng EventId chống lặp. Delivery chi tiết còn TBD. |
| NET-19 | TerrainUpdate | S → C | `TerrainState`/`TerrainUpdate`, MOD-10; MOD-19 đóng gói | Đề xuất Reliable có giới hạn kích thước/chia phần; đúng baseRevision mới áp dụng. Không dùng kênh này nhận lệnh phá từ Client. |
| NET-20 | EnvironmentUpdate | S → C | `EnvironmentState`, `HazardState` và event, MOD-15 | State duy trì đề xuất Reliable, hiệu ứng theo EventId. Ai được xem từng hazard còn TBD. |
| NET-21 | MatchResult | S → C | Model cùng tên, MOD-01 | Reliable cho người trong trận; cùng MatchId không mở kết quả/cấp thưởng lại. Backend persistence là bước riêng qua server tin cậy. |
| NET-22 | StartChargeRequest | C → S | StartChargeCommand, MOD-09 | Reliable; authority ghi mốc bắt đầu, kiểm tra quyền/vũ khí; không tin clock Client |
| NET-23 | ChargeAimInput | C → S | ChargeAimInput, MOD-09 | Unreliable đề xuất cho mẫu thay thế; kiểm tra charge/turn/sequence/góc; mẫu tới sau deadline không đổi phát timeout, giới hạn nhịp gửi còn TBD |
| NET-24 | CancelChargeRequest | C → S | CancelChargeCommand, MOD-09 | Reliable; chỉ xử lý khi chính sách hủy ở Core Rules 4.3.1 được áp dụng; không biến canceled thành release |
| NET-25 | CollectLootRequest | C → S | CollectLootCommand, MOD-14 | Reliable; E, quyền/tầm, claim và Inventory nguyên vẹn; nguyên liệu thụ động không cần request Client |
| NET-26 | GoblinTossRequest | C → S | GoblinTossCommand, MOD-06 | Reliable; authority quyết định là đề nghị hay đồng ý theo đề nghị đang chờ, chỉ target mới đồng ý được, người ném trả phí một lần khi ném |
| NET-27 | ChargeStateUpdate | S → C | ChargeState, MOD-09 | Reliable đề xuất cho start/terminal state tới người được phép; preview/góc liên tục và tần suất còn TBD |
| NET-28 | BaselineRequest | C → S | BaselineRequest, MOD-17 → MOD-18/19 | Reliable đề xuất; chỉ người đã admission, rate/size limit theo gateway; yêu cầu full/terrain baseline khi thiếu nền hoặc mismatch |

### Kiểm tra command và dừng input

Request đã xử lý phải được tra sau xác thực và trước quyền lượt/tài nguyên hiện tại, theo quy ước chung. Cửa sổ gửi lại ý định dừng, input expiry, nhịp gửi và sequence sau reconnect còn TBD. Server ngừng ý định cũ khi hết hạn/mất quyền/disconnect/đóng pha; mất packet dừng không được khiến goblin chạy mãi. Không xóa trọng lực, knockback hoặc đạn đang Resolve.

Charge dùng cùng lifecycle ở [Gameplay Contracts](gameplay-contracts.md#charge-lifecycle). Release trùng timeout phải chung khóa phát bắn theo ChargeId; không áp dụng quy tắc hủy input chung trước khi xử lý auto-fire tại deadline. Hủy do lost-focus/modal/EndTurn và thứ tự cùng deadline theo Core Rules 4.3.1–4.3.3; chi tiết giao thức vẫn Draft.

### State và event

NET-12 là đường incremental chung cho các state chưa có dòng chuyên biệt; MOD-19 lấy delta từ owner sau commit. NET-13–17 và NET-20 là nhóm logic, có thể nằm trong cùng StateUpdate batch, không yêu cầu message/RPC riêng. Inventory/Energy và event của cùng giao dịch phải có cùng matchRevision và được công bố nguyên vẹn cho từng người nhận.

Global matchRevision có thể không liên tiếp sau lọc visibility; dùng để loại bản cũ, không suy ra thiếu gói từ số bị nhảy. Terrain delta vẫn bắt buộc baseRevision khớp. NET-28 là đường Client yêu cầu resync; thuật toán chia gói, áp lực gửi lại và chống spam cần prototype theo profile gateway.

Health, Energy, Inventory và lượt là state cần duy trì; NetworkVariables hoặc state messages là ứng viên. Hiệu ứng nổ/âm thanh là event nhất thời, có thể chọn kênh khác nếu mất event không làm sai state. UI mở lại đọc state hiện tại, không trừ Health vì nhận `ProjectileExploded`. Không gửi toàn bộ GameStateSnapshot mỗi frame; tick rate, tần suất, visibility và cách nhóm thay đổi tài nguyên cùng hành động chờ prototype/review.

Vanish dùng lọc từ server ngay từ lần triển khai đầu: MOD-19 không gửi vị trí, chuyển động, Health hoặc state riêng đang ẩn của Sneak cho đội đối thủ, kể cả trong baseline/reconnect. Chủ và đồng đội vẫn nhận phần dữ liệu được phép. Server giữ thực thể để xử lý va chạm/damage. Khi hết Vanish, gửi trạng thái hiện tại được phép trước khi hiện nhân vật, không phát lại đường đi/sự kiện riêng trong lúc ẩn. Chỉ phản hồi dấu ! tại điểm tác động cố định của Core Rules 4.5.4 được công bố cho đội tấn công; không biến phản hồi này thành luồng theo dõi vị trí. Schema/encoding và khôi phục replica cần Khôi kiểm chứng, không đổi quyết định ai được nhìn thấy dữ liệu.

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

**Schema TBD:** server identity/allocation, receipt/conflict, retry bền vững và khôi phục khi restart. Xác thực nguồn báo kết quả là bắt buộc; task triển khai theo [review 3.8](../reviews/architecture-review.md).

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

Kiểm tra nguồn, hạn, người và phiên bản tương thích. Không lấy UserId trong request làm bằng chứng. Cách ký/xác minh còn TBD.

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

Kiểm tra match/roster/instance rồi lưu idempotent theo MatchId. Cùng nội dung trả receipt cũ; nội dung mâu thuẫn phải báo conflict để xử lý, không ghi đè hoặc cấp thưởng lại.

### ReleaseMatch

| Nội dung | Dữ liệu |
| --- | --- |
| Chiều gọi | Server → Backend/allocator |
| Dữ liệu vào | MatchId và allocation |
| Kết quả | trạng thái giải phóng |

Retry không giải phóng instance của match khác. Không xóa mất kết quả còn chờ lưu; thứ tự shutdown, retry và lưu bền khi crash còn TBD.

### Xác nhận đã lưu kết quả

Receipt kết quả chỉ thành công khi lưu trữ và các thay đổi liên quan được bảo đảm nhất quán. Giữ trạng thái chờ khi mất phản hồi, gửi lại an toàn cùng kết quả, không khẳng định đã lưu chỉ vì Client đã thấy Results. Schema receipt, cơ chế commit và chính sách giữ kết quả qua server restart cần thiết kế ở task backend phù hợp theo [ranh giới 3.8](../reviews/architecture-review.md); không thêm thưởng hoặc thống kê ngoài phạm vi được duyệt.

## Lỗi, bảo mật và quyết định còn mở

| Tình huống | Hành vi yêu cầu |
| --- | --- |
| Đăng nhập/phiên không hợp lệ | Không cấp quyền; refresh nếu được phép hoặc yêu cầu đăng nhập lại. Hết phiên khi đang chơi không tự thành luật xử thua. |
| Lobby đầy, thao tác không có quyền hoặc kết quả matchmaking cũ | Backend từ chối/đối chiếu vòng đời hiện tại, UI đọc lại state. Phân xử cancel/found/allocation đồng thời còn TBD. |
| Server không sẵn sàng, credential sai/hết hạn, version lệch | Không cho điều khiển, trả trạng thái lỗi kết nối phù hợp; không áp dụng retry vô hạn hoặc tự vào trận khác. Timeout/cách thử lại còn TBD. |
| Command mới sai actor/lượt/tham số | Authority từ chối với lỗi gameplay đã có, không sửa state. Lỗi kết nối/backend tách khỏi ActionError, chưa tự thêm enum lỗi. |
| Mất phản hồi command hoặc submit kết quả | Giữ trạng thái chờ và gửi lại cùng định danh/nội dung theo quy tắc, không tự hoàn tài nguyên hoặc ghi kết quả lần nữa. |
| Thiếu state/terrain baseline | Ngừng áp dụng delta phụ thuộc, đồng bộ lại; không ghi state cũ đè state mới hoặc giả định collider đã sẵn sàng. |
| Người chơi disconnect hoặc server crash | Dừng ý định input cũ; bot/reconnect theo [4.1.6](../../specifications/core-gameplay-rules.md#416-khi-mất-kết-nối), với [ControlAssignment và AI](shared-data-models.md#controlassignment); giữ match và phục hồi kết quả khi server crash còn TBD. Không bổ sung host migration hoặc spectator. |

MOD-18 giới hạn kích thước/tần suất message và kiểm tra giá trị hữu hạn, cấu hình/target hợp lệ trước khi chuyển vào gameplay. MOD-19 lọc state từ nguồn trước khi gửi; không gửi toàn bộ Inventory đối thủ rồi chỉ ẩn bằng UI. Credential/token không ghi vào log hoặc file repository; server secrets chỉ nằm phía dịch vụ tin cậy. Backend runtime/session/refresh key và HMAC key nếu dùng phải khác khóa client-facing NAKAMA_SOCKET_SERVER_KEY. Chữ ký HMAC chống sửa nội dung, không mã hóa credential hoặc thay kênh truyền được bảo vệ. Kênh bảo vệ, lưu token, giới hạn gói và rate limit phải được Khôi chốt, không xem approval hoặc SDK tồn tại là bằng chứng cấu hình đã an toàn.

## Kiểm chứng sau khi triển khai

Tiêu chí nghiệm thu cho Technical Prototype/First Playable. Khôi phối hợp Khoa kiểm tra mạng/gameplay, Luật kiểm tra hiển thị.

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
