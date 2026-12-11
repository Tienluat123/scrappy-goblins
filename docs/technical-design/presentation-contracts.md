# Giao tiếp giữa Presentation và các hệ thống

**DES-002**, bước 3.7, phiên bản `0.1.1`, trạng thái **Draft**, cập nhật 11/12/2026

Luật phụ trách Presentation, phối hợp Khoa về gameplay và Khôi về online/backend tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9). Deadline giữ **12/12/2026**.

Presentation nhận thao tác, gửi yêu cầu và hiển thị kết quả. Khi bấm Craft, UI không tự trừ Scrap hoặc tạo vũ khí.

Dữ liệu dùng [Shared Data Models 3.4](shared-data-models.md), xử lý hành động theo [Gameplay Contracts 3.5](gameplay-contracts.md), backend và đồng bộ theo [Networking & Backend Contracts 3.6](networking-backend-contracts.md). Bản này chưa tạo code, mock hoặc asset.

## Quy tắc chung

Bootstrap nối adapter online hoặc offline qua Shared. Presentation không tham chiếu implementation Gameplay, Online hoặc Nakama; server không khởi tạo UI, Camera hay Audio.

| Việc Presentation làm | Giới hạn |
| --- | --- |
| Gửi yêu cầu | Authority vẫn kiểm tra quyền và thực thi |
| Đọc state | Không sửa Health, Energy hoặc Inventory chính thức |
| Nhận event | Chỉ phản ứng với việc đã xác nhận, không dùng event thay state ban đầu |
| Mở menu, ngắm, điều khiển camera | Là state cục bộ, không làm dừng trận online |

## PC-01: Gameplay Input

MOD-23 đọc [GameInputActions.inputactions](../../ScrappyGoblins/Assets/_Game/Settings/Input/GameInputActions.inputactions). Giữ nguyên tên action và binding thực tế trong map `Gameplay`.

| Action | Binding | Đầu ra |
| --- | --- | --- |
| `Move` | A / D | `MoveInput.axis` từ -1 đến 1 |
| `Jump` | W | `JumpCommand` |
| `Aim` | Down / Up Arrow | Ý định đổi góc ngắm cục bộ |
| `Fire` | Space | `FireCommand` theo cơ chế giữ/thả cần chốt |
| `Dig` | F | `DigCommand` |
| `Ability` | Q | `UseAbilityCommand` |
| `Backpack` | B | Mở/đóng Backpack |
| `Crafting` | C | Mở/đóng Crafting Book |
| `EndTurn` | Enter | `EndTurnCommand` |
| `CameraPan` | Middle Mouse Button | Bật chế độ kéo camera |
| `CameraZoom` | Mouse Scroll Y | Zoom cục bộ |
| `Pause` | Escape | Mở menu cục bộ |
| `PointerPosition` | Mouse Position | Vị trí con trỏ |
| `PointerDelta` | Mouse Delta | Độ dịch con trỏ khi kéo camera |

### Dừng di chuyển

Thả phím gửi axis 0 với sequence mới. Khi mở modal, mất focus, đổi actor hoặc đóng pha điều khiển, kết thúc ý định đang giữ. Sau khi mở lại không tự tiếp tục input cũ.

Nếu mất packet dừng, server dùng timeout của 3.6. Dừng ý định không dừng trọng lực, knockback hoặc đạn đang Resolve. Nhịp gửi và thời hạn input còn TBD.

### Ngắm và tích lực

Góc/thanh lực có thể hiển thị ngay trên Client; giới hạn lấy từ cấu hình được phép đọc. Authority xác minh phát bắn, không tin preview như kết quả chính thức.

`Fire` hiện là Button gắn Space, chưa cấu hình interaction Hold/Release. Controller cần phân biệt thả để bắn với hủy do mất focus/disable input, tránh tự bắn khi mở menu. Chính sách charge/hủy chờ DES-003; target Dig/Ability và ý nghĩa EndTurn cá nhân/đội vẫn TBD.

### Input của UI

Map `UI` đã có Navigate, Submit, Cancel, Point, Click và các action khác. Modal, ô nhập và focus UI phải được ưu tiên trước gameplay.

| Thao tác đang thuộc UI | Không được đồng thời kích hoạt |
| --- | --- |
| Enter xác nhận | EndTurn |
| W điều hướng | Jump |
| Space kích hoạt nút | Fire |
| Scroll trên panel | CameraZoom |

## PC-02: Gửi yêu cầu hành động

MOD-23/24 dùng `IActionRequestSender` đề xuất trong Shared. Online do network adapter MOD-17 cung cấp; offline dùng local adapter. Authority mới tạo `CommandContext` tin cậy và gọi dispatcher 3.5, UI không gọi các thao tác nội bộ bắn/trừ Energy.

### Hàm gửi command

```csharp
SubmissionReceipt Submit(
    GameplayCommand command);
```

`SubmissionReceipt` báo kết quả gửi cục bộ, chưa phải kết quả gameplay.

| Trạng thái gửi | Ý nghĩa |
| --- | --- |
| Queued | Adapter đã nhận để gửi, chưa bảo đảm server đã nhận hoặc Accepted |
| NotSent | Chắc chắn yêu cầu chưa được gửi |
| Unknown | Chưa rõ kết quả, cần chờ hoặc đối chiếu |

### Hàm gửi movement

```csharp
bool TrySubmitMoveInput(
    MoveInput input);
```

Giá trị trả về chỉ báo nhận vào đường gửi cục bộ. Không yêu cầu authority phản hồi từng mẫu input.

### Nhận kết quả

```csharp
event Action<CommandResult> ResultReceived;
```

Input/UI tạo RequestId một lần cho một thao tác rời rạc, giữ ID và nội dung khi retry. Ghi pending và đăng ký callback trước khi gửi vì offline có thể trả kết quả ngay.

| Trạng thái yêu cầu | UI xử lý |
| --- | --- |
| Idle | Cho thao tác khi dữ liệu đã sẵn sàng |
| Pending | Báo đang xử lý, chặn double-click cùng thao tác theo actor/panel |
| Accepted | Đọc state đã xác nhận; Fire vẫn có thể còn đang bay |
| Rejected | Hiển thị ActionError, không tự sửa tài nguyên |
| Chưa rõ kết quả sau gửi | Giữ trạng thái chờ/đối chiếu theo 3.6, không tự hoàn tiền hoặc tạo request mới |

Không khóa hành động của cả đội vì một panel đang pending. Ghép kết quả với match, actor đang theo dõi và RequestId; phản hồi cũ không kéo state lùi hoặc mở lại panel đã đóng.

## PC-03: HUD

MOD-24 dùng lại `IGameStateReader.Read()` của 3.5. Online đọc bản sao được MOD-19 cho phép nhận; offline đọc bản tổng hợp MOD-04. Các module dưới đây là nguồn state, HUD không gọi implementation của họ.

| Thành phần | Nguồn dữ liệu | Khi cập nhật |
| --- | --- | --- |
| Health | `CharacterState`, MOD-05 | State mới, `HealthChanged` |
| Trạng thái goblin | `CharacterState`, MOD-05 | State mới, `PlayerEliminated` |
| Energy | `EnergyState`, MOD-07 | State mới, `EnergyChanged` |
| Round | `TurnState`, MOD-02 | State mới, `TurnStarted` |
| Đội đang hành động | `TurnState`, MOD-02 | State mới, `TurnStarted`/`TurnEnded` |
| Phase | `TurnState`, MOD-02 | State mới, `PhaseChanged` |
| Timer | `TurnState.remainingTimeMs` | Dữ liệu thời gian chính thức cập nhật |
| Wind | `EnvironmentState`, MOD-15 | State mới, `WindChanged` |
| Cảnh báo hazard | `EnvironmentState`, MOD-15 | State mới, `HazardStarted`/`HazardEnded` |
| Scrap | `InventoryState`, MOD-11 | State mới, `InventoryChanged` |
| Weapon slots | Inventory và WeaponSelectionState, MOD-11/09 | State mới hoặc lựa chọn đã xác nhận |
| Ability slot | `AbilityState`, MOD-13 và cấu hình đọc được | State mới, `AbilityUsed` |
| Góc ngắm | Ý định cục bộ MOD-23, đối chiếu cấu hình MOD-09 | Input ngắm thay đổi |
| Thanh lực | Ý định cục bộ MOD-23 | Input charge hợp lệ thay đổi |

### Khởi tạo và cập nhật

Mọi thành phần đọc baseline khi khởi tạo. Dữ liệu chưa sẵn sàng hiển thị đang tải/chưa biết, không mặc định thành 0. Timer UI hết không tự chuyển lượt; cách dùng thêm deadline server cần review model.

`IGameplayEventSource` là abstraction đề xuất cho thông báo state/event. Provider online thông báo sau khi cập nhật bản sao, offline dùng thay đổi được authority xác nhận.

```csharp
event Action StateChanged;
```

```csharp
event Action<ConfirmedGameplayEvent> EventReceived;
```

`StateChanged` báo cần đọc lại. `ConfirmedGameplayEvent` cần match, EventId, loại và payload theo 3.4; model cụ thể còn chờ review.

Đăng ký/đệm thông báo trước, đọc baseline rồi xử lý cập nhật nối tiếp để không mất thay đổi trong lúc bind. Readiness/version của view còn cần bổ sung; event không tự giải quyết thứ tự dữ liệu.

### Đóng và mở lại UI

Destroy consumer, unload scene hoặc đổi match phải hủy subscription và bỏ callback hết vòng đời. Hủy chờ UI không chứng minh authority đã hủy hành động.

Mở lại panel đọc state hiện tại, không chỉ phát lại event cũ. State có revision cũ không ghi đè mới; Accepted và cập nhật state có thể đến khác thứ tự.

## PC-04: Inventory UI

Luật triển khai trong MOD-24, đọc Inventory và WeaponSelectionState qua nguồn chỉ đọc.

| Thao tác | Dữ liệu hoặc yêu cầu |
| --- | --- |
| Mở Backpack | Đọc Inventory hiện tại |
| Xem Scrap/vật phẩm | Đọc Scrap và số lượng do Inventory sở hữu |
| Xem thông tin vũ khí | Cấu hình vũ khí được phép đọc |
| Chọn vũ khí | Gửi `SelectWeaponCommand` |
| Đóng Backpack | Chỉ thay trạng thái panel cục bộ |

Có thể hiển thị đang chọn, nhưng lựa chọn chính thức theo WeaponSelectionState. Bị từ chối thì không tự đổi vũ khí hoặc tồn kho. Mở lại dùng state mới theo PC-03.

## PC-05: Crafting Book

Luật triển khai trong MOD-24. Recipe/chi phí đi qua dữ liệu chỉ đọc phục vụ UI, không buộc Shared tham chiếu ScriptableObject hoặc class Gameplay.

| Thành phần | Dữ liệu hoặc yêu cầu |
| --- | --- |
| Danh sách công thức | Recipe và điều kiện mở được phép xem |
| Nguyên liệu cần | Chi phí từ cấu hình |
| Nguyên liệu đang có | InventoryState |
| Energy cần/còn lại | Cấu hình chi phí và EnergyState |
| Khả dụng | Dữ liệu đọc và điều kiện hiển thị, authority vẫn kiểm tra lại |
| Nút Craft | Gửi `CraftCommand` |
| Kết quả | `CommandResult` cùng RequestId |
| Kho sau craft | InventoryState đã xác nhận |

Thiếu dữ liệu hoặc được biết là không khả dụng thì disable nút. Trong lúc chờ, dùng trạng thái PC-02. Chỉ hiển thị tiêu hao/sản phẩm đã được xác nhận nhất quán, không cộng trừ riêng từ event; cách nhận diện nhóm cập nhật tài nguyên theo 3.6.

UI không tạo bộ luật craft thứ hai. Recipe projection và cách thể hiện lỗi cần nhóm review, không tự chốt cost/balance.

## PC-06: Weapon và Ability UI

Luật triển khai trong MOD-24.

| Thành phần | Đọc hoặc gửi |
| --- | --- |
| Vũ khí đang chọn | WeaponSelectionState |
| Chi tiết vũ khí | Cấu hình được phép đọc |
| Thay vũ khí | SelectWeaponCommand |
| Trạng thái kỹ năng | AbilityState và cấu hình đọc được |
| Dùng kỹ năng | UseAbilityCommand |

Preview và pending là cục bộ. UI không tự tiêu hao lượt dùng hoặc xác nhận target/chi phí. Giới hạn, availability và kiểu target chờ DES-003/004.

## PC-07: Authentication và Profile UI

Luật viết giao diện, adapter MOD-20/22 của Khôi cung cấp operation logic theo 3.6.

| Thao tác UI | Operation |
| --- | --- |
| Đăng nhập | Authenticate |
| Khôi phục phiên | RestoreSession |
| Làm mới phiên | RefreshSession |
| Đăng xuất | Logout |
| Xem profile | GetProfile |
| Sửa trường được phép | UpdateProfile |

Form thể hiện idle, pending, success và failure. Login thất bại giữ Login, cho thử lại khi request trước được xử lý. Khôi phục session cục bộ không chứng minh backend đã chấp nhận. Token không đưa vào gameplay state hoặc log.

Các tên IAuthenticationService và service backend khác chưa có chữ ký C# trong 3.6. Cần thống nhất request/result trước khi triển khai, không coi là interface đã tồn tại hoặc tạo wrapper trùng SDK.

## PC-08: Lobby và Matchmaking UI

Luật viết giao diện, MOD-21 của Khôi cung cấp dữ liệu và operation backend.

| Thao tác UI | Operation |
| --- | --- |
| Tạo phòng | CreateLobby |
| Vào phòng | JoinLobby |
| Đọc trạng thái phòng | GetLobbyState |
| Chọn nhân vật | SelectCharacter |
| Ready / Unready | SetReady |
| Bắt đầu trận từ phòng | StartMatch |
| Rời phòng | LeaveLobby |
| Tìm trận | StartMatchmaking |
| Hủy tìm | CancelMatchmaking |

Membership, ready và character chỉ đổi theo backend xác nhận. MatchFound mới báo tìm được người, chưa đồng nghĩa MatchAllocated và server sẵn sàng.

UI ghép ticket/allocation với lần tìm hiện tại. Hủy/nhận kết quả đồng thời theo 3.6; callback cũ không tự đưa vào trận. Trạng thái chờ/lỗi dùng quy ước yêu cầu UI, không tự tạo membership khi request chưa được xác nhận.

## PC-09: Match Results

MOD-24 đọc MatchResult chính thức từ MOD-01 qua nguồn online hoặc offline phù hợp.

| Tình huống | UI xử lý |
| --- | --- |
| Nhận MatchEnded | Đọc kết quả chính thức |
| MatchResult đã có | Hiển thị kết quả, đề nghị chuyển Results qua MOD-28 |
| Chưa có kết quả | Hiển thị chờ/lỗi, không đoán đội thắng |

Animation không quyết định thắng thua. Client không tự gửi kết quả chính thức lên backend; việc lưu thuộc luồng server tin cậy ở 3.6.

## PC-10: Camera

Luật phụ trách MOD-25. Camera nhận target/position được phép theo dõi và giới hạn nhìn.

| Thao tác | Đầu vào | Kết quả cục bộ |
| --- | --- | --- |
| Follow | Actor/vị trí mục tiêu | Camera theo mục tiêu |
| Pan | CameraPan và PointerDelta | Dịch góc nhìn |
| Zoom | CameraZoom | Đổi mức zoom trong giới hạn |

Camera không đổi vị trí goblin hoặc đồng bộ góc nhìn giữa người chơi. Focus impact/shake chỉ đưa vào khi được duyệt, chưa bổ sung hiệu ứng bắt buộc.

## PC-11: Character Animation

MOD-26 do nhóm phụ trách, Luật tích hợp. Nguồn đọc là CharacterState, MovementState, WeaponSelectionState và sự kiện đã xác nhận.

| State hoặc sự kiện | Phản hồi hình ảnh đề xuất |
| --- | --- |
| Đứng yên | Idle |
| Di chuyển ngang | Walk |
| Nhảy / vận tốc lên | Jump |
| Đang rơi | Fall |
| Tiếp đất | Land |
| Ngắm | Aim |
| Bắn được xác nhận | Fire |
| Damage được xác nhận | Hit reaction |
| Goblin bị loại | Death |

Clip và transition cụ thể chờ asset/gameplay. Animation event không gây damage hoặc quyết định timing authority. Chính sách predicted animation còn TBD.

## PC-12: Audio và VFX

MOD-27 do nhóm phụ trách, Luật tích hợp. Nhận event đã xác nhận có EventId và nguồn/vị trí hợp lệ.

| Event | Phản hồi đề xuất |
| --- | --- |
| ProjectileSpawned | Hiệu ứng và âm thanh bắn |
| ProjectileExploded | Hiệu ứng và âm thanh nổ |
| DamageApplied | Hiệu ứng và âm thanh trúng đòn |
| LootCollected | Phản hồi nhặt loot |
| WeaponCrafted | Phản hồi craft |
| AbilityUsed | Phản hồi kỹ năng |
| HazardStarted | Cảnh báo hazard |
| TurnStarted | Thông báo lượt |
| MatchEnded | Phản hồi kết quả |

Cùng EventId không phát lại hiệu ứng. Mở HUD không phát lại vụ nổ đã hết. Hiệu ứng không tạo damage, loot hoặc thay đổi kết quả.

First Playable có thể dùng placeholder. Predicted VFX và cách đối chiếu với xác nhận còn TBD; không mặc định phát lần nữa khi acknowledgement đến.

## PC-13: Scene Management

MOD-28 điều phối chuyển scene; Bootstrap ghép dịch vụ, không thay trách nhiệm navigation. Đã đối chiếu scene và Build Profiles với [scene setup](scene-setup.md).

### Danh sách scene

| Client Scene List | Scene |
| --- | --- |
| 0 | Bootstrap |
| 1 | Login |
| 2 | MainMenu |
| 3 | Lobby |
| 4 | Arena_Prototype |
| 5 | Results |

Ba Client dùng chung danh sách này. Server_Linux có danh sách riêng, hiện chỉ Arena_Prototype. Năm sandbox không nằm trong release build; không tạo thêm scene.

### Yêu cầu chuyển scene

ISceneNavigator là abstraction đề xuất cho menu và kết nối dùng chung.

```csharp
Task<SceneTransitionResult> NavigateAsync(
    SceneId target,
    SceneTransitionContext context,
    CancellationToken cancellationToken);
```

SceneId ánh xạ sáu scene hiện có. Context mang định danh tiến trình/match để đối chiếu, không nhận cờ tự khai để bỏ admission. Shared không chứa Unity Scene hoặc NetworkManager.

Result phân biệt hoàn tất, lỗi và hủy chờ. Hủy chờ không bảo đảm Unity đã hủy load; cần bỏ callback cũ và giữ một tiến trình điều phối duy nhất.

### Luồng chuyển scene

| Scene hiện tại | Khi nào | Scene tiếp theo |
| --- | --- | --- |
| Bootstrap | Luồng online không có session hợp lệ | Login |
| Bootstrap | Backend xác nhận session hợp lệ | MainMenu |
| Login | Authenticate hoặc restore/refresh được xác nhận | MainMenu |
| MainMenu | Create/JoinLobby thành công | Lobby |
| Lobby | Allocation đúng và admission thành công | Arena_Prototype |
| MainMenu đang tìm trận | Allocation đúng và admission thành công | Arena_Prototype |
| MainMenu offline | Local simulation được khởi tạo | Arena_Prototype |
| Arena_Prototype | MatchResult chính thức đã có | Results |
| Results | Người chơi chọn quay lại, cleanup hoàn tất | MainMenu |
| Lobby | LeaveLobby hoặc mất phòng được backend xác nhận | MainMenu |

### Load Arena và bật điều khiển

Online bắt đầu load theo driver đã chọn sau allocation/admission. Load scene, baseline và collider readiness hoàn tất rồi mới ClientReady/cho điều khiển theo server. Không đợi ClientReady trước khi bắt đầu load vì sẽ tạo vòng chờ.

Khoa/Khôi/Luật cần chọn một driver cho mỗi lần chuyển, tránh NGO và local loader cùng load/unload Arena. Server chỉ có Arena trong Scene List nên không mặc định server load Login hoặc Results cho Client.

### Khi chuyển scene thất bại

| Tình huống | Cách xử lý |
| --- | --- |
| Kiểm tra session chưa rõ kết quả | Chờ hoặc hiển thị lỗi, không coi token đọc lại là đăng nhập thành công |
| Login hoặc vào phòng thất bại | Giữ màn hình phù hợp, không tự tạo membership |
| Load/baseline/collider chưa sẵn sàng | Giữ trạng thái chờ, chưa bật input gameplay |
| Khởi tạo offline lỗi | Giữ trạng thái chưa sẵn sàng, không thay bằng mock production |
| Cleanup hoặc rời phòng chưa rõ kết quả | Chặn thao tác lặp, đối chiếu state theo 3.6 |
| Đã có kết quả nhưng cleanup kết nối chưa xong | Giữ MatchResult, không làm mất kết quả đang hiển thị |

Offline không được bị khóa bởi yêu cầu đăng nhập online. Điểm chọn offline khi chưa có session còn cần Luật/Khôi chốt từ các scene hiện có; chưa tự thêm nút hoặc route mới. Timeout, lỗi giữa chừng và thứ tự disconnect/cleanup vẫn TBD.

## Phát triển UI bằng mock

Luật có thể dựng UI trong Sandbox_UI bằng mock cùng contract production.

| Mock | Dữ liệu mô phỏng |
| --- | --- |
| State provider | Fixture state ban đầu và các bản cập nhật |
| Action sender | Pending, Accepted, Rejected hoặc lỗi gửi |
| Backend services | Kết quả login, lobby và matchmaking đã soạn sẵn |

Mock không tính lại damage, craft cost hoặc cập nhật Inventory theo bộ luật riêng. Có thể thử phản hồi tức thời, chậm, lặp hoặc đến sau khi đóng panel.

Bootstrap chỉ nối mock tường minh trong sandbox/test. Production dùng adapter thật, không tự thay bằng mock khi mất mạng hoặc backend lỗi. Bước này chưa tạo mock hay sửa scene.

## Phần cần review

| Nội dung | Người phối hợp |
| --- | --- |
| SubmissionReceipt, pending/callback lifetime, RequestId/InputSequence | Luật + Khôi + Khoa |
| MatchReadModel, recipe/ability/weapon projection, readiness/version của view | Luật + Khoa + Khôi |
| ConfirmedGameplayEvent và thông báo StateChanged | Khoa + Khôi + Luật |
| IAuthenticationService cho auth/profile, chưa có chữ ký trong 3.6 | Khôi + Luật |
| ILobbyService cho thao tác phòng, chưa có chữ ký trong 3.6 | Khôi + Luật |
| IMatchmakingService cho tìm/hủy trận, chưa có chữ ký trong 3.6 | Khôi + Luật |
| IMatchConnectionService cho kết nối trận, chưa có chữ ký trong 3.6 | Khôi + Luật |
| SceneId, SceneTransitionContext/Result, driver load và offline chưa đăng nhập | Luật + Khôi |
| Charge, availability, EndTurn, target/usage và cost | DES-003/004, Luật + Khoa; Khôi review tích hợp |

Các kiểu trao đổi mới là đề xuất, chưa sửa Shared Data Models hoặc chữ ký 3.5/3.6. View state chỉ dùng trong Presentation không bắt buộc đưa vào Shared. Giữ GameplayCommand, CommandResult và event hiện có; ActionCommand, ActionResult và TurnChanged trong ví dụ đầu vào không trở thành bộ tên chính thức mới.

## Kiểm chứng khi triển khai

Đây là tiêu chí thiết kế, chưa có kết quả runtime ở bước 3.7.

| Ca kiểm tra | Kết quả cần quan sát |
| --- | --- |
| Binding | Đúng action và phím trong asset hiện tại |
| UI focus | Enter/W/Space/scroll không đồng thời kích hoạt gameplay |
| Move thả/mất focus | Kết thúc ý định cũ, không tự tiếp tục khi mở lại |
| Charge bị hủy | Không tự bắn khi mất focus hoặc đổi phase |
| Fire hợp lệ | Một thao tác tạo một request, authority kiểm tra lực |
| HUD khởi tạo/mở lại | Đọc baseline, không mất cập nhật lúc bind |
| HUD thiếu dữ liệu | Hiển thị chưa sẵn sàng, không mặc định số 0 |
| State mới/cũ | Hiển thị theo provider, revision cũ không rollback |
| Hai đồng đội | Mỗi actor hiển thị đúng tài nguyên, không bị khóa chung |
| Craft/chọn vũ khí/ability | Hiển thị pending, chặn double-click đúng thao tác |
| Request bị từ chối | Hiển thị lỗi, không tự sửa tài nguyên |
| Craft được chấp nhận | Hiển thị tài nguyên và sản phẩm đã xác nhận nhất quán |
| Login lỗi | Không chuyển sang MainMenu |
| Lobby/matchmaking | Theo state backend, callback cũ không đưa vào sai trận |
| Scene online | Một driver chuyển, chỉ bật input sau readiness |
| Scene offline | Không bắt đăng nhập, không dùng mock production |
| Results | Chỉ hiển thị MatchResult chính thức |
| Unload/đổi match | Bỏ subscription và callback hết vòng đời |
| Pause online | Không dừng server |
| Camera/animation | Không sửa vị trí goblin, damage hoặc timing authority |
| Event nổ bị lặp | Không phát hiệu ứng hai lần hoặc gây damage |
| Mock | Cùng contract, thử được phản hồi tức thời/chậm/lỗi không cần server |
| Tỷ lệ màn hình | Bố cục vẫn dùng được bằng chuột và bàn phím |
