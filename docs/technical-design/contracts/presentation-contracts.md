# Giao tiếp giữa Presentation và các hệ thống

**DES-002**, bước 3.7, phiên bản `0.2.5`, trạng thái **Draft**, cập nhật 14/12/2026

Luật phụ trách Presentation, phối hợp Khoa về gameplay và Khôi về online/backend tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9). Deadline giữ **12/12/2026**.

Presentation nhận thao tác, gửi yêu cầu và hiển thị kết quả. Khi bấm Craft, UI không tự trừ Scrap hoặc tạo vũ khí.

Dữ liệu dùng [Shared Data Models 3.4](shared-data-models.md), xử lý hành động theo [Gameplay Contracts 3.5](gameplay-contracts.md), backend và đồng bộ theo [Networking & Backend Contracts 3.6](networking-backend-contracts.md).

## Quy tắc chung

Bootstrap nối adapter online hoặc offline qua Shared. Presentation không tham chiếu implementation Gameplay, Online hoặc Nakama; server không khởi tạo UI, Camera hay Audio.

| Việc Presentation làm | Giới hạn |
| --- | --- |
| Gửi yêu cầu | Authority vẫn kiểm tra quyền và thực thi |
| Đọc state | Không sửa Health, Energy hoặc Inventory chính thức |
| Nhận event | Chỉ phản ứng với việc đã xác nhận, không dùng event thay state ban đầu |
| Mở menu, ngắm, điều khiển camera | Là state cục bộ, không làm dừng trận online |

## PC-01: Gameplay Input

MOD-23 đọc [GameInputActions.inputactions](../../../ScrappyGoblins/Assets/_Game/Settings/Input/GameInputActions.inputactions). Giữ nguyên tên action và binding thực tế trong map `Gameplay`.

| Action | Binding | Đầu ra |
| --- | --- | --- |
| `Move` | A / D | `MoveInput.axis` từ -1 đến 1 |
| `Jump` | W | `JumpCommand` |
| `PointerPosition` | Vị trí chuột | Góc ngắm cục bộ hướng về con trỏ, kẹp trong tầm của vật phẩm |
| `Use` | Chuột trái | Theo kiểu dùng của vật phẩm: Charged gửi `StartChargeCommand` ở lần nhấn đầu, `FireCommand` ở lần nhấn sau; Click gửi `UseItemCommand`; Hold gửi `StartChargeCommand` khi nhấn và `CancelChargeCommand` khi thả |
| `Cancel` | Chuột phải | `CancelChargeCommand` cho lần nạp/giữ đang có |
| `AimLock` | F | Bật/tắt khóa góc cục bộ; khi khóa, góc bỏ qua vị trí con trỏ |
| `ItemSlot` | 1–9 | `SelectWeaponCommand` cho vật phẩm ở vị trí tương ứng; binding thứ N chọn vật phẩm thứ N |
| `Ability` | Q | `UseAbilityCommand` |
| `Backpack` | B | Mở/đóng Backpack |
| `Crafting` | C | Mở/đóng Crafting Book |
| `EndTurn` | Enter | `EndTurnCommand` |
| `CameraPan` | Middle Mouse Button | Bật chế độ kéo camera |
| `CameraZoom` | Mouse Scroll Y | Zoom cục bộ |
| `Pause` | Escape | Mở menu cục bộ |
| `PointerPosition` | Mouse Position | Vị trí con trỏ |
| `PointerDelta` | Mouse Delta | Độ dịch con trỏ khi kéo camera |
| `Interact` | E | `InteractCommand` cho rương/vũ khí |
| `Toss` | G | `GoblinTossCommand`: đề nghị ném đồng đội hoặc đồng ý khi được đề nghị. Màn hình chung chuyển bàn phím cho đồng đội được hỏi, sau cú ném họ giữ bàn phím để chỉnh hướng trên không |

UI-001 triển khai `Presentation/Input/GameplayInputController` và `GameplayInputDriver` với Jump, ngắm bằng chuột, dùng vật phẩm, chọn vũ khí và EndTurn qua Shared. Controller luôn chọn hướng mặt theo phía con trỏ, gửi kèm `MoveInput` (cả khi đứng yên mà hướng đổi) và các lệnh ngắm; khi khóa góc, hướng mặt giữ nguyên. Phím số chọn vật phẩm theo thứ tự `GameplayInputController.OwnedItems`, cũng là thứ tự HUD hiển thị. Shift+chuột trái vẫn là CameraPan và không kích hoạt `Use`; nhấn chuột trên UI cũng không kích hoạt `Use`. Q/B/C/Escape chỉ phát yêu cầu tới tính năng/menu tương ứng; chưa triển khai ability. B, C và Escape hoạt động cả khi ngoài lượt hoặc khi HUD đang giữ focus.

`ClientInputIdentity` do session giữ theo match/actor, không tạo lại khi bật component hoặc mở UI. Khi nối lại phải giữ counter hoặc dùng baseline đã xác nhận; ControlRevision mới cần bind lại controller, không reset RequestId/InputSequence. UI không tạo CommandContext có quyền authority.

### Dừng di chuyển

Thả phím gửi axis 0 với sequence mới. Khi mở modal, mất focus, đổi actor hoặc đóng pha điều khiển, kết thúc ý định đang giữ. Sau khi mở lại không tự tiếp tục input cũ.

Nếu mất packet dừng, server dùng timeout của 3.6. Dừng ý định không dừng trọng lực, knockback hoặc đạn đang Resolve. Nhịp gửi và thời hạn input còn TBD.

### Ngắm và tích lực

Góc/thanh lực có thể hiển thị ngay trên Client; giới hạn lấy từ cấu hình được phép đọc. Authority xác minh phát bắn, không tin preview như kết quả chính thức.

`Use` là Button gắn chuột trái. Với vật phẩm Charged, theo [charge lifecycle](gameplay-contracts.md#charge-lifecycle), lần nhấn đầu gửi StartCharge, controller cập nhật góc theo con trỏ rồi lần nhấn sau gửi Fire cùng ChargeId; authority tính/xác minh lực. Vật phẩm Hold không có thanh lực. Preview đọc ChargeState/cấu hình, không tự tạo projectile khi timer UI về 0.

Input canceled khác lần nhấn bắn. Hủy nạp khi mất focus, mở modal chặn điều khiển, đổi vũ khí thành công hoặc EndTurn được chấp nhận theo lifecycle; auto-fire do timer authority phải được xử lý riêng trước đóng Act. Không tự coi đổi phase là hủy phát bắn đã đủ điều kiện tại deadline.

### Input của UI

Map `UI` đã có Navigate, Submit, Cancel, Point, Click và các action khác. Modal, ô nhập và focus UI phải được ưu tiên trước gameplay.

Driver chỉ bật bản clone của map Gameplay, không chiếm map UI của EventSystem. UI-002 gọi `ClientPresentationRoot.SetUiBlocked` khi mở/đóng modal và bỏ selection không còn dùng khi trả về game; input cũ phải được thả trước khi nhận lại. Kết quả offline có thể trả ngay trong Submit, nên controller đăng ký pending trước khi gửi.

| Thao tác đang thuộc UI | Không được đồng thời kích hoạt |
| --- | --- |
| Enter xác nhận | EndTurn |
| W điều hướng | Jump |
| Chuột trái trên nút | Use |
| Scroll trên panel | CameraZoom |

## PC-02: Gửi yêu cầu hành động

MOD-23/24 dùng `IActionRequestSender` đề xuất trong Shared. Online do network adapter MOD-17 cung cấp; offline dùng local adapter. Authority mới tạo `CommandContext` tin cậy và gọi dispatcher 3.5, UI không gọi các thao tác nội bộ bắn/trừ Energy.

### Hàm gửi command

```csharp
SubmissionReceipt Submit(
    GameplayCommand command);
```

`SubmissionReceipt` Draft gồm RequestId và trạng thái gửi cục bộ/lỗi transport (kiểu TBD), chưa phải kết quả gameplay. Pending/callback gắn actor, match và vòng đời panel.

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

### Hàm gửi góc khi nạp

```csharp
bool TrySubmitChargeAim(
    ChargeAimInput input);
```

Đây là ý định góc có sequence; kết quả trả về chỉ báo adapter nhận mẫu, không xác nhận gameplay.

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

UI-001 gửi lại command chưa có kết quả bằng cùng RequestId và payload, dùng cache chống trùng của NET-004. Không tự đổi lỗi transport thành kết quả gameplay hoặc thêm event vào Shared; recovery không phụ thuộc `FaultReceived` riêng của NET-004.

| Recovery trong UI-001 | Xử lý |
| --- | --- |
| Nhịp cục bộ tạm thời | Mỗi request chờ ít nhất 1 giây; toàn controller gửi lại tối đa một request mỗi 0,25 giây, không gửi bù dồn |
| Điều kiện gửi lại | Chỉ trong ActTogether còn quyền điều khiển, kể cả khi UI bị chặn hoặc EndTurn đang chờ; dừng khi người chơi đã hoàn tất |
| Retry trả NotSent | Giữ pending vì chưa biết kết quả lần gửi đầu |
| Đổi TurnId | Xóa pending của lượt cũ, bỏ qua kết quả đến muộn; giữ bộ đếm request xuyên suốt match |

## PC-03: HUD

MOD-24 dùng lại `IGameStateReader.ReadHud()` của 3.5. Online đọc bản sao được MOD-19 cho phép nhận; offline đọc bản tổng hợp MOD-04. Các module dưới đây là nguồn state, HUD không gọi implementation của họ.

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
| Nguyên liệu | `InventoryState.materials` theo MaterialId, MOD-11 | State mới, `InventoryChanged` |
| Weapon slots | Inventory và WeaponSelectionState, MOD-11/09 | State mới hoặc lựa chọn đã xác nhận |
| Ability slot | `AbilityState`, MOD-13 và cấu hình đọc được | State mới, `AbilityUsed` |
| Góc ngắm | Ý định cục bộ MOD-23, đối chiếu cấu hình MOD-09 | Input ngắm thay đổi |
| Thanh lực | Ý định cục bộ MOD-23 | Input charge hợp lệ thay đổi |

### Khởi tạo và cập nhật

Mọi thành phần đọc baseline khi khởi tạo. Dữ liệu chưa sẵn sàng hiển thị đang tải/chưa biết, không mặc định thành 0. Timer UI hết không tự chuyển lượt; đọc actionDeadlineMs/remainingTimeMs của TurnState, không tự đổi pha.

`IGameplayEventSource` là abstraction đề xuất cho thông báo state/event. Provider online thông báo sau khi cập nhật bản sao, offline dùng thay đổi được authority xác nhận.

```csharp
event Action StateChanged;
```

```csharp
event Action<ConfirmedGameplayEvent> EventReceived;
```

`StateChanged` báo cần đọc lại; envelope dùng MatchId và Revision Draft. `ConfirmedGameplayEvent` cần match, EventId, loại và payload theo 3.4; payload lấy từ [Event registry](shared-data-models.md#event-registry); visibility và cách gom thông báo còn TBD.

Đăng ký/đệm thông báo trước, đọc baseline rồi xử lý cập nhật nối tiếp để không mất thay đổi trong lúc bind. MatchReadModel có isReady/matchRevision; event không tự giải quyết thứ tự dữ liệu.

### Đóng và mở lại UI

Destroy consumer, unload scene hoặc đổi match phải hủy subscription và bỏ callback hết vòng đời. Hủy chờ UI không chứng minh authority đã hủy hành động.

Mở lại panel đọc state hiện tại, không chỉ phát lại event cũ. State có revision cũ không ghi đè mới; Accepted và cập nhật state có thể đến khác thứ tự.

### HUD First Playable

`MatchHudPresenter` đọc `ReadHud`, lọc đúng ActorId và bỏ revision cũ. Thiếu baseline thì hiện chưa sẵn sàng, không hiển thị máu/Energy bằng 0. Timer đọc thời gian còn lại từ authority; góc và thanh lực đọc preview của UI-001. Khi Inventory chưa triển khai, slot dùng danh sách Basic của DATA-001, còn authority kiểm tra quyền sở hữu khi nhận yêu cầu.

Bảng đội ở góc trên trái đặt đội A bên trái, đội B bên phải và đối xứng, mỗi goblin một `HudPlayerView`: chân dung, thanh máu ở trên, thanh Energy ở dưới. Viền chân dung vàng khi goblin được hành động, xanh lá kèm dấu tích khi đã kết thúc lượt, xám khi chờ. Máu hoặc Energy mà người xem không được phép biết hiện `?`; read model chỉ có Energy của đội người xem.

`ClientPresentationRoot.Install` gắn prefab `UI_MatchHud` vào cùng vòng đời input/camera. Nút End Turn và chọn vũ khí dùng chung controller, identity và pending với bàn phím. Focus trên HUD chặn phím gameplay nhưng vẫn cho nút hợp lệ gửi yêu cầu; modal chặn cả hai. Pause không sửa `Time.timeScale`. Release bỏ subscription, dọn HUD và input; bên gọi vẫn sở hữu composition.

Nếu scene chưa có EventSystem, HUD tạo một EventSystem với bản clone UI actions riêng và giải phóng khi đóng. Không dùng chung default actions tĩnh hoặc bật map Gameplay của EventSystem.

## PC-04: Inventory UI

Luật triển khai trong MOD-24, đọc Inventory và WeaponSelectionState qua nguồn chỉ đọc.

| Thao tác | Dữ liệu hoặc yêu cầu |
| --- | --- |
| Mở Backpack | Đọc Inventory hiện tại |
| Xem nguyên liệu | Đọc MaterialStack theo MaterialId; MAT-01 là Metal Scrap, không cộng scrapCount riêng |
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

Recipe projection Draft gồm RecipeId, MaterialStack[] ingredients, EnergyAmount energyCost, WeaponId output và availability/lỗi TBD. UI không giữ bản cost/balance có quyền sửa riêng.

UI-005 dùng một cửa sổ `ItemsScreen` cho cả Backpack và Crafting Book. `ItemsPresenter` đọc InventoryState và EnergyState của đúng actor, gửi `CraftCommand` qua `GameplayInputController.CraftFromUi` và chỉ cho một yêu cầu craft chờ tại một thời điểm. Accepted thì gửi tiếp `SelectWeaponCommand` cho vũ khí vừa có. Đổi lượt khi chưa có kết quả thì bỏ trạng thái chờ và hiển thị theo kho đã xác nhận, không đoán kết quả. Công thức đọc từ `FirstPlayableGameData.Recipes`, mặc định là `RecipeCatalog.Prototype` theo §4.6.6.2. Trong hot-seat, đổi ghế thì đóng cửa sổ để người kế tiếp không thấy kho của người trước.

## PC-06: Weapon và Ability UI

Luật triển khai trong MOD-24.

| Thành phần | Đọc hoặc gửi |
| --- | --- |
| Vũ khí đang chọn | WeaponSelectionState |
| Chi tiết vũ khí | Cấu hình được phép đọc |
| Thay vũ khí | SelectWeaponCommand |
| Trạng thái kỹ năng | AbilityState và cấu hình đọc được |
| Dùng kỹ năng | UseAbilityCommand |

Preview và pending là cục bộ. UI không tự tiêu hao lượt dùng hoặc xác nhận target/chi phí. Projection ability/weapon gồm ID, ownership/selection, remainingUses, cost và availability/target TBD. Giới hạn, availability và kiểu target theo [4.5](../../specifications/core-gameplay-rules.md#45-kỹ-năng-và-môi-trường) và cấu hình 4.6; phần Provisional cần duyệt trước áp dụng.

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

Port là `IAuthService` của BE-002. `LoginScreen` đăng nhập, đăng ký, vào bằng khách và thử khôi phục phiên khi mở; chưa có phiên đã lưu thì không báo lỗi. Đóng màn hình sẽ hủy request đang chờ. UI sửa profile chưa làm.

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

UI-004 đề xuất port `ILobbyService`, cần Khôi review trước khi làm BE-003. So với bảng trên, port thêm danh sách phòng công khai, vào bằng mã sáu ký tự, cấu hình phòng của host (màn, thể thức, công khai/riêng) và `MatchAllocated` mang địa chỉ, cổng, màn chơi. `QuickMatchAsync` vào một phòng công khai cùng thể thức hoặc mở phòng mới; tìm trận kiểu ticket và nút hủy chưa có trên UI.

BE-003 gọi `LobbyHost.Use(...)` một lần trước khi menu mở. Trước đó, Editor và development build dùng phòng giả có nhãn DEMO, không bắt đầu được trận; release build chỉ còn nối bằng IP. `OnlineMenuFlow` đi từ đăng nhập tới danh sách phòng, phòng chờ, rồi gọi kết nối khi nhận `MatchAllocated`.

Phòng chờ khóa Ready khi người chơi chưa sở hữu tướng đang chọn và dẫn sang Shop. Backend vẫn phải tự từ chối tướng chưa sở hữu.

UI ghép ticket/allocation với lần tìm hiện tại. Hủy/nhận kết quả đồng thời theo 3.6; callback cũ không tự đưa vào trận. Trạng thái chờ/lỗi dùng quy ước yêu cầu UI, không tự tạo membership khi request chưa được xác nhận.

## PC-09: Match Results

MOD-24 đọc MatchResult chính thức từ MOD-01 qua nguồn online hoặc offline phù hợp.

| Tình huống | UI xử lý |
| --- | --- |
| Nhận MatchEnded | Đọc kết quả chính thức |
| MatchResult đã có | Hiển thị kết quả; First Playable dùng overlay trong Arena, bản sau chuyển Results qua MOD-28 |
| Chưa có kết quả | Hiển thị chờ/lỗi, không đoán đội thắng |

Animation không quyết định thắng thua. Client không tự gửi kết quả chính thức lên backend; việc lưu thuộc luồng server tin cậy ở 3.6.

UI-003 (**First Playable**) hiển thị kết quả bằng overlay trong HUD của Arena thay vì chuyển scene Results. `MatchHudPresenter` nhận MatchResult từ read model hoặc `MatchEndedEvent`, giữ kết quả đầu tiên kể cả khi mất baseline và không cho kết quả sau thay thế. `MatchResultSummary` hiển thị Victory/Defeat theo đội của người xem, lấy từ Participants của chính MatchResult chứ không dựa vào read model đã lưu, Draw không nêu đội thắng, còn TechnicalFailure hiện thông báo riêng và không có thắng/hòa. Khi có kết quả, HUD chặn thao tác gameplay; nút RETURN TO MENU đi qua `ClientPresentationRoot.ExitRequested` để ClientMenuFlow hoặc MatchSandbox dừng session rồi về MainMenu.

## PC-10: Camera

Luật phụ trách MOD-25. Camera nhận target/position được phép theo dõi và giới hạn nhìn.

| Thao tác | Đầu vào | Kết quả cục bộ |
| --- | --- | --- |
| Follow | Actor/vị trí mục tiêu | Camera theo mục tiêu |
| Pan | Chuột giữa hoặc Shift + kéo chuột trái | Giữ góc nhìn tự do tại vị trí đã kéo |
| Zoom | Cuộn chuột hoặc nút −/+ | Đổi mức zoom trong giới hạn theo arena và tỷ lệ Game View |
| Overview | V hoặc MAP | Xem toàn arena, giữ mức zoom Follow để quay lại |
| Return to actor | R hoặc FOLLOW; chủ động di chuyển | Trở về theo nhân vật |

Camera không đổi vị trí goblin hoặc đồng bộ góc nhìn giữa người chơi. Focus impact/shake chỉ đưa vào khi được duyệt, chưa bổ sung hiệu ứng bắt buộc.

`GameplayCameraRig` dùng Cinemachine và bounds của arena. Mức zoom lúc vào trận là Size 12 và góc nhìn được vượt mép arena 5 u, để goblin ở gần mép không bị HUD che. Khi người chơi còn hành động được, camera theo goblin của mình và chỉ tự theo đạn của goblin đó, không bị đạn đồng đội kéo đi. Ngoài lúc đó (lượt đối thủ, Resolve, hoặc đã kết thúc lượt), chế độ Follow giữ trong khung mọi goblin còn sống, nhìn thấy được của đội đang hành động cùng tất cả đạn được phép đọc, kể cả khi phải zoom xa hơn giới hạn thường. Chế độ xem toàn map giữ nguyên qua lượt và đạn cho đến khi người chơi tắt. Auto framing chỉ zoom ra khi cần, không ép zoom gần hơn mức người chơi chọn. Giữ view cuối của đạn một nhịp ngắn rồi quay lại; pan/zoom hoặc FOLLOW có thể ghi đè. Chuyển zoom có làm mượt; hotseat Sandbox_Match giữ vị trí camera hiện tại và mức zoom khi đổi người điều khiển.

Overview tính giới hạn zoom từ kích thước arena và tỷ lệ Game View để khung hẹp vẫn xem hết map. Nút camera không nhận selection của EventSystem nên không hủy nạp lực đang giữ; modal vẫn chặn điều khiển camera. Snapshot client phải được MOD-19 lọc trước; camera không tự dò đối tượng ẩn hoặc đổi state gameplay. Chưa thêm shake hoặc focus impact.

Sau khi session sẵn sàng, Bootstrap/INT-001 gọi `ClientPresentationRoot.Install` với composition, snapshot DATA-001, identity đã cấp, PlayerId, camera và bounds. Prefab là `Resources/ScrappyGoblins/UI_InputCameraClient`; DedicatedServer không tạo nó. Root chỉ sở hữu UI input/virtual camera; không mở transport, không sửa actor và không giải phóng composition mượn từ session. Khi tháo actor/session, NET-004 dừng ý định di chuyển; authority/MOD-09 xử lý charge còn chờ theo charge lifecycle, kể cả StartCharge chưa có kết quả. `Release()` tháo binding, dọn virtual camera và trả cấu hình camera; bên gọi xóa GameObject root khi không dùng nữa. CinemachineBrain thuộc camera của scene, được giữ để dùng lại.

## PC-11: Character Animation

MOD-26 do nhóm phụ trách, Luật tích hợp. Mỗi hero có một rig (`{Hero}_Rig.prefab`, Animator `{Hero}_Animator.controller`, một state cho mỗi clip ART-002) trong `Resources/ScrappyGoblins/CharacterLookLibrary`. `GoblinView` thay placeholder bằng rig của `CharacterState.CharacterId`, đặt chân rig ở đáy collider. Hero hoặc library thiếu rig thì giữ placeholder.

Cosmetics gắn trên rig này. `HeroLookView` thay sprite bằng ô tương ứng của skin sau khi Animator đặt frame, gắn mũ vào `HatAnchor` và thay nhân vật bị loại bằng bia mộ ở chân. Đổi đồ giữ nguyên rig và trạng thái animation; cùng các item ID thì dùng lại look hiện tại. Offline chỉ goblin của người chơi dùng đồ từ profile; online giữ look mặc định tới khi match có dữ liệu trang bị được xác nhận.

Animation chỉ đọc dữ liệu mọi client đã nhận, nên offline, hotseat và online dùng cùng một đường, không thêm dữ liệu mạng. Clip nền:

| Điều kiện (ưu tiên từ trên xuống) | Clip |
| --- | --- |
| `CharacterStatus.Eliminated` | Death, cắt mọi clip khác |
| `MatchResult` có đội thắng | Victory hoặc Defeat theo đội; hòa thì giữ clip thường |
| Không chạm đất, \|vận tốc dọc\| > 0,5 u/s | Jump khi đi lên, Fall khi rơi |
| \|vận tốc ngang\| > 0,2 u/s | Walk |
| Goblin đang điều khiển được hành động | Aim |
| Còn lại | Idle, chậm lại khi đội đang chờ lượt |

Clip một lần chạy hết rồi trả về clip nền:

| Nguồn | Clip |
| --- | --- |
| Kết thúc Jump/Fall | Land |
| Health giảm | Hit, thắng các clip khác cùng snapshot |
| `ProjectileState` mới cách chủ ≤ 1,5 u | Fire, Throw hoặc Dig theo item (súng Fire; bom, đĩa, mìn Throw; Shovel Dig) |
| `BlastFiredEvent` | Fire của người bắn; phản hồi bắn (VFX AirBlast, âm thanh) như ProjectileSpawned |
| `EffectState` mới cách chủ ≤ 1,5 u | Mine/Glue: Throw; Wall, Turret, Vanish, Decoy: Ability |
| `LootCollectedEvent` | PickUp |
| `TerrainChangedEvent` không trùng vụ nổ, trong tầm Shovel của goblin đang hành động | Dig |

Chỉ goblin đang điều khiển cầm item, vì lựa chọn vũ khí và aim của người khác là riêng tư (N3). Khi ngắm, `FrontArm` và `WeaponGrip` cùng xoay quanh vai của hero (trừ Throw) tới khi item chỉ theo aim. Item ẩn trong Ability, Craft, PickUp, Victory, Defeat, Death và từ frame 3 của Throw. `Back` ẩn khi Wall hoặc Turret của goblin còn đứng. Decoy dùng rig của chủ ở clip Idle. Animation không gây damage và không quyết định timing authority; chưa có predicted animation.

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

Với Sneak đang Vanish, đội đối thủ chỉ nhận phản hồi trúng đòn đã được MOD-19 lọc theo Core Rules 4.5.4: hiện dấu ! tại điểm tác động công bố sau khi server xác nhận mất máu. Không hiện sprite, Hit animation, tên, Health hoặc số damage của Sneak. Dấu đứng yên, hết sau thời gian cấu hình và chống lặp theo event; không tự suy đoán trúng đòn từ Client.

Cùng EventId không phát lại hiệu ứng. Mở HUD không phát lại vụ nổ đã hết. Hiệu ứng không tạo damage, loot hoặc thay đổi kết quả.

Âm thanh không có event riêng được suy ra từ snapshot đang vẽ: bước chân, nhảy, tiếp đất và đạn chạm đích không nổ. `TerrainChanged` không trùng vị trí vụ nổ vừa phát là tiếng đào. Lớp nhạc tăng cường bật từ vòng bắt đầu Late-game Pressure (Game Data 4.6.1).

Mixer có bốn mức Master, Music, SFX và Voice. Dedicated server không tạo bộ phát âm thanh. Clip, âm lượng và nhạc theo ArenaId nằm trong asset `AudioLibrary`; arena chưa khai báo dùng nhạc của arena đầu tiên.

`GameplayFeedbackPresenter` lọc theo MatchId và chống lặp theo EventId cho ProjectileSpawned, ProjectileExploded, DamageApplied, TerrainChanged và TurnStarted; sau MatchEnded không phát thêm. `TerrainChanged` trùng vị trí vụ nổ vừa phát thì bỏ qua, còn lại là bụi đào. Vệt đạn lấy từ snapshot đang vẽ. Banner đổi lượt nằm trên HUD.

`GameplayFeedbackView` vẽ hiệu ứng và số damage bằng các object tạo sẵn khi bind, nên mỗi vụ nổ không cấp phát thêm bộ nhớ. Khung hình, tốc độ, hiệu ứng riêng và độ rung của từng vũ khí nằm trong asset `VfxLibrary`; vũ khí chưa khai báo dùng vụ nổ nhỏ. Vụ nổ rung camera qua Cinemachine Impulse tại `GameplayCameraRig.Shake`, nhân với `ScreenShakeIntensity`. Event LootCollected, rương và vùng keo, vùng hút chưa có, nên hình tương ứng chưa được gọi.

`ClientPresentationRoot.Release()` hủy đăng ký và xóa mọi hiệu ứng còn sống nên quay lại menu không để lại hay nhân đôi phản hồi. Lọc phản hồi Sneak/Vanish vẫn thuộc MOD-19 khi có GP-008.

First Playable có thể dùng placeholder. Predicted VFX và cách đối chiếu với xác nhận còn TBD; không mặc định phát lần nữa khi acknowledgement đến.

## PC-13: Scene Management

MOD-28 điều phối chuyển scene; Bootstrap ghép dịch vụ, không thay trách nhiệm navigation. Danh sách scene và Build Profiles theo [scene setup](../unity/scene-setup.md).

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

SceneId là khóa enum Draft ánh xạ sáu scene hiện có; SceneTransitionContext mang match/allocation/process identity, không nhận cờ tự khai để bỏ admission. Field/kiểu chi tiết còn TBD. Shared không chứa Unity Scene hoặc NetworkManager.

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
| MainMenu direct connect (**First Playable**) | NET-003 xác nhận admission và cấp seat; load scene rồi chờ baseline | Arena_Prototype |
| MainMenu offline (**First Playable**) | NET-003 cấp seat local; load scene rồi chờ local simulation/baseline | Arena_Prototype |
| Arena_Prototype | MatchResult chính thức đã có | Results |
| Arena_Prototype (**First Playable**) | Người chơi chọn RETURN TO MENU trên overlay kết quả, cleanup hoàn tất | MainMenu |
| Results | Người chơi chọn quay lại, cleanup hoàn tất | MainMenu |
| Lobby | LeaveLobby hoặc mất phòng được backend xác nhận | MainMenu |

### Load Arena và bật điều khiển

Online bắt đầu load theo driver đã chọn sau allocation/admission. Load scene, baseline và collider readiness hoàn tất rồi mới ClientReady/cho điều khiển theo server. Không đợi ClientReady trước khi bắt đầu load vì sẽ tạo vòng chờ.

Trong First Playable, `MainMenuEntry` nối view với `ClientMenuFlow`; flow gọi NET-003 và là một scene driver của Client, không tự quản lý NGO. Starting chỉ hiện đang kết nối; Running phải có seat mới yêu cầu load Arena. Cancel/lỗi kết nối trả menu về trạng thái dùng được. Nếu Arena chưa có composition, HUD chỉ hiện đang chờ; INT-001/NET-005 cung cấp port thật qua `ClientPresentationRoot.Install`, không tạo baseline giả. Hai scene load không chạy đồng thời; mất kết nối/hủy trong lúc load xếp MainMenu sau lượt load hiện tại.

Khi thay HUD chờ, flow tắt HUD cũ trước rồi bảo đảm HUD mới có EventSystem hoạt động. `ClientPresentationRoot.ExitRequested` báo yêu cầu về menu; ClientMenuFlow xử lý session trong Arena, MatchSandbox xử lý thoát sandbox. Root không tự tạo menu flow hoặc session. HUD xóa thông báo kết quả hành động khi đổi lượt hoặc mất baseline.

Khoa/Khôi/Luật cần chọn một driver cho mỗi lần chuyển, tránh NGO và local loader cùng load/unload Arena. Server chỉ có Arena trong Scene List nên không mặc định server load Login hoặc Results cho Client.

### Menu chính và chọn trận offline

`MainMenuView` là màn hình gốc của client; mọi màn hình khác mở phủ lên và đóng thì quay lại đây, do `MenuScreens` giữ thứ tự. Play Online mở đăng nhập và phòng. Nút JOIN BY IP nối thẳng tới server trong `NetworkEndpointConfig` và chơi màn Desert. Trong Editor và bản development, nút này mở `ConnectScreen` điền sẵn địa chỉ đó để tester đổi sang server local hoặc Azure; bản release không cho gõ IP. Phòng online chỉ cho chọn các màn trong `MenuSessionController.OnlineArenaScenes` (hiện chỉ Desert, vì server dedicated chỉ có màn này); màn lạ từ server bị từ chối, không tự đổi sang Desert.

`OfflineSetupScreen` chọn màn, thể thức và tướng của từng người chơi (P1, P3 đội A; P2, P4 đội B) rồi gọi `MenuSessionController.Practice`. `OfflineArenaInstaller` đăng ký mỗi goblin với tướng của ghế đó; trận chơi tiếp từ checkpoint giữ tướng của từng goblin. Khóa màn theo thứ tự đã có trên giao diện nhưng hiện mở hết, chờ dữ liệu mở khóa của #111; mỗi ghế là người chơi hoặc AI (mặc định P1 là người chơi, các ghế còn lại là AI; bấm lại ghế đang chọn để đổi, luôn còn ít nhất một người chơi), ghế AI được chọn cả bốn tướng. Checkpoint lưu ghế nào do AI chơi; thắng một màn chỉ mở màn sau khi đội có người chơi thắng. Credits đọc `Content/UI/Credits.txt`; nội dung này phải khớp license register của DOC-001.

### Shop và Options

UI-007 mở Shop và Options như màn hình phủ, không chuyển scene. `ClientMenuFlow` mở cả hai từ menu chính; `ClientPresentationRoot` mở Options trên menu trong trận. Escape đóng Options trước, lần nhấn sau mới tới menu trận.

Shop chỉ biết port `IShopService`: gửi yêu cầu mua hoặc trang bị, rồi vẽ lại theo hồ sơ mà service trả về. `ShopHost` dùng `CachedShopService` chỉ đọc cho tới khi BE-005 gọi `ShopHost.Use(...)`. Khi chưa đăng nhập online, người chơi chỉ xem được hàng theo §4.7.1.

`GameSettings` giữ tùy chọn đang dùng. Mọi thay đổi có hiệu lực ngay qua `Changed` và được ghi bằng BE-004 khi đóng màn hình, đổi phím hoặc thoát game. VFX đọc `GameSettings.Current.ScreenShakeIntensity` trước khi rung camera. Phím trùng bị từ chối; Pause luôn là Escape.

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

Bootstrap chỉ nối mock tường minh trong sandbox/test. Production dùng adapter thật, không tự thay bằng mock khi mất mạng hoặc backend lỗi.

## Tiêu chí nghiệm thu Presentation

| Nhóm | Kết quả cần quan sát |
| --- | --- |
| Input | Binding khớp asset; UI focus chặn Enter/W/chuột/scroll vào gameplay; thả Move/mất focus dừng ý định cũ, không tự tiếp tục |
| Charge và Fire | Release/timeout theo lifecycle, một phát/ChargeId; hủy theo policy đã duyệt, UI timer không tự bắn; authority xác minh lực và canceled không giả thành release |
| HUD và state | Khởi tạo/mở lại đọc baseline, không mất cập nhật lúc bind; thiếu dữ liệu hiện chưa sẵn sàng, revision cũ không rollback; hai actor không dùng nhầm tài nguyên hoặc bị khóa chung |
| Yêu cầu UI | Pending chặn double-click đúng thao tác; Rejected không tự sửa kho; Accepted craft chỉ hiển thị giao dịch hoàn chỉnh; phản hồi offline tức thời/chậm/lỗi và callback đến muộn đều ghép đúng actor/request |
| Auth, lobby và scene | Login lỗi không chuyển menu; backend state/callback cũ không đưa sai trận; online có một driver và chờ readiness; offline không bắt đăng nhập hoặc dùng mock production; Results chỉ đọc kết quả chính thức |
| Vòng đời và hiển thị | Unload/đổi match bỏ callback/subscription; Pause không dừng server; camera/animation không sửa gameplay/timing; event lặp không phát nổ lần hai; mock cùng contract và UI vẫn dùng được bằng chuột/bàn phím khi đổi tỷ lệ |
