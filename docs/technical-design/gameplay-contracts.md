# Giao tiếp giữa các module gameplay

**DES-002**, bước 3.5, phiên bản `0.1.4`, trạng thái **Draft**, cập nhật 11/12/2026

Luật soạn, Khoa review gameplay, Khôi review quyền xử lý và đồng bộ tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9)

## Cách đọc và quy tắc chung

Khi người chơi bắn, Weapon kiểm tra yêu cầu rồi phối hợp trừ chi phí và tạo đạn. Khi đạn va chạm, Combat mới tính tác động và nhờ Character cập nhật Health. Vì vậy, chấp nhận bắn không có nghĩa là viên đạn đã nổ hoặc gây damage.

Bảng dưới đề xuất nơi cung cấp thao tác, bên gọi và kết quả cần bảo đảm. Giữ [trách nhiệm module](module-responsibilities.md), [hướng phụ thuộc](module-dependencies.md), [dữ liệu bước 3.4](shared-data-models.md) và [quy tắc request/retry](interface-contracts.md). Đây là bản để review, chưa tạo interface C# hoặc xác nhận compile.

| Quy tắc | Cách áp dụng |
| --- | --- |
| Quyền xử lý | Online dùng Dedicated Server, offline dùng local authority với cùng luật Core/Gameplay. Client và AI gửi yêu cầu, không tự áp dụng kết quả. |
| Đường gọi | Player/AI đi qua dispatcher. Thao tác nội bộ như áp dụng damage nhận ngữ cảnh do authority tạo, không mở thành quyền cho Client. Contract qua ranh giới đặt trong Shared khi cần, Bootstrap nối implementation. |
| Quyền ghi | Chỉ module sở hữu thay đổi state. Game State gom bản đọc; bên nhận không được sửa state gốc, kể cả danh sách con. |
| Kiểm tra | Xác thực quyền điều khiển, match, lượt/phase và tham số trước khi thực thi. Module tính năng kiểm tra điều kiện riêng; tài nguyên hoặc loot có tranh chấp phải kiểm tra lại khi áp dụng. |
| Chống lặp | Sau xác thực, tra kết quả theo `(MatchId, EntityId, RequestId)` trước khi kiểm tra lại lượt/tài nguyên hiện tại. Cùng request và payload trả kết quả cũ; đổi payload trả `RequestConflict`. Không trừ chi phí hoặc tạo hiệu ứng lần nữa. |
| Thất bại và event | Rejected không để lại thay đổi dở dang. Event báo thay đổi đã xác nhận, không báo craft/loot thành công khi các phần liên quan chưa hoàn tất. Lỗi sau Accepted cần xử lý riêng, không tự đổi kết quả cũ thành Rejected. |

`CommandContext` và các command/state giữ tên ở 3.4. `AuthorityContext`, `OperationResult<T>` và các kiểu chưa có được liệt kê cuối tài liệu, chưa được thêm vào Shared Data Models. `OperationResult<T>` đề xuất phân biệt thành công, từ chối với `ActionError`, và lỗi nội bộ. Với dispatcher, kết quả hợp lệ chứa `CommandResult` Accepted hoặc Rejected; lỗi nội bộ không được giả thành Accepted hoặc tự thêm mã lỗi Client.

## Interface đề xuất

Mỗi interface bên dưới tách riêng nơi cung cấp, bên gọi, phần khai báo hàm và điều kiện xử lý. Mỗi hàm nằm trong một khối C#, mỗi tham số một dòng để dễ đọc. Đây vẫn là chữ ký đề xuất, chưa phải mã đã triển khai.

### Core và điều phối

#### IMatchService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-01 |
| Bên gọi | host mô phỏng gọi |

```csharp
OperationResult<MatchState> Start(
    AuthorityContext authority,
    MatchSetup setup);
```

```csharp
OperationResult<MatchResult> Finish(
    AuthorityContext authority);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra cấu hình, roster, readiness và vòng đời trận. |
| Xử lý | Match đánh giá điều kiện kết thúc, không nhận đội thắng do Client khai. |
| State sở hữu | Sở hữu kết quả, phát `MatchStarted`/`MatchEnded` một lần. |

#### ITurnService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-02 |
| Bên gọi | Core/dispatcher gọi |

```csharp
OperationResult<TurnState> Advance(
    AuthorityContext authority);
```

```csharp
OperationResult<TurnState> RequestEnd(
    AuthorityContext authority,
    EndTurnCommand command);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Đọc tiến độ Resolution hiện tại, kiểm tra quyền và luật chuyển lượt. |
| State sở hữu | Sở hữu đội, round, phase, timer; nhờ Energy phục hồi theo luật. |
| Event | Phát `TurnStarted`, `TurnEnded`, `PhaseChanged` sau thay đổi hợp lệ. |
| Cần chốt | EndTurn cá nhân/đội còn TBD. |

#### IResolutionService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-03 |
| Bên gọi | Turn/Match gọi |

```csharp
OperationResult<ResolutionState> Evaluate(
    AuthorityContext authority);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Theo dõi toàn bộ projectile, chuyển động và terrain liên quan, không chạy lại physics. |
| Xử lý | Còn việc chờ hoặc lỗi chưa xử lý thì chưa được coi là đủ điều kiện chuyển lượt. |

#### IGameStateReader

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-04 |
| Bên gọi | Core, AI, đồng bộ và UI đọc |

```csharp
OperationResult<GameStateSnapshot> Read();
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Gắn với match và quyền xem từ lúc nối hệ thống. |
| Xử lý | Chỉ đọc, không phát event hoặc sửa gameplay. |
| Xử lý | HUD online dùng adapter bản sao của MOD-19. |
| Cần chốt | Chính sách ẩn thông tin còn TBD. |

#### IActionDispatcher

| Vai trò | Module |
| --- | --- |
| Cung cấp | đề xuất thuộc điều phối Core MOD-01/02 |
| Bên gọi | gateway online/local và AI gọi |

```csharp
OperationResult<CommandResult> Dispatch(
    CommandContext caller,
    GameplayCommand command);
```

```csharp
OperationResult<InputSequence> SubmitMoveInput(
    CommandContext caller,
    MoveInput input);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Xác thực, chống lặp và chuyển yêu cầu đến nơi thực thi. |
| Ranh giới | Không giữ bản sao Health/Energy hoặc mô phỏng physics. |
| Xử lý | Kết quả nhận input dùng nội bộ, không quy định phản hồi mạng cho từng mẫu MoveInput. |

#### IActionAuthorization

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-02 cung cấp qua Shared |
| Bên gọi | dispatcher và gameplay dùng |

```csharp
OperationResult<TurnState> Check(
    CommandContext caller,
    GameplayCommand command);
```

```csharp
OperationResult<TurnState> CheckMove(
    CommandContext caller,
    MoveInput input);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Chỉ đọc quyền điều khiển và điều kiện match/lượt/phase. |
| Xử lý | Có thể từ chối `Unauthorized`, `StaleTurn`, `ActionNotAllowed`; không trừ tài nguyên. |
| Xử lý | Gameplay nhận abstraction qua Bootstrap, không tham chiếu Core implementation. |

### Gameplay

#### ICharacterService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-05 |
| Bên gọi | Combat và bên điều phối hiệu ứng gọi |

```csharp
OperationResult<CharacterState> ApplyDamage(
    AuthorityContext authority,
    DamageRequest damage);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra mục tiêu và tác động tin cậy, cập nhật Health/trạng thái Character. |
| Event | Phát `HealthChanged`, `PlayerEliminated` theo luật; không tính damage vũ khí hoặc sửa Movement. |

#### IMovementService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-06 |
| Bên gọi | dispatcher, Combat và host gọi |

```csharp
OperationResult<InputSequence> SetInput(
    AuthorityContext authority,
    MoveInput input);
```

```csharp
OperationResult<MovementState> StopInput(
    AuthorityContext authority,
    EntityId actorId);
```

```csharp
OperationResult<MovementState> Jump(
    AuthorityContext authority,
    JumpCommand command);
```

```csharp
OperationResult<MovementState> ApplyKnockback(
    AuthorityContext authority,
    KnockbackRequest effect);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra sequence, quyền, điều kiện di chuyển/nhảy; phối hợp Energy khi có phí. |
| State sở hữu | Sở hữu chuyển động. |
| Xử lý | Dừng input không xóa vận tốc, trọng lực hoặc knockback. |
| Xử lý | Nhịp mô phỏng là việc nội bộ, không thêm public Advance chỉ để bọc mỗi frame. |

#### IEnergyService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-07 |
| Bên gọi | Movement, Weapon, Crafting, Ability và Turn gọi |

```csharp
OperationResult<EnergyState> Apply(
    AuthorityContext authority,
    EnergyChange change);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra chi phí/phục hồi theo cấu hình, sở hữu Energy hiện tại. |
| Khi thất bại | Thiếu Energy thì không thay đổi. |
| Xử lý | `EnergyChanged` chỉ xác nhận phần đã commit trong hành động liên quan. |

#### ICombatService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-08 |
| Bên gọi | Projectile, Ability và Environment gọi |

```csharp
OperationResult<ImpactResult> ResolveImpact(
    AuthorityContext authority,
    ImpactRequest impact);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Nhận tác động đã xác minh, tính damage rồi gọi Character/Movement/Terrain/Loot áp dụng. |
| Ranh giới | Không ghi state nội bộ của họ. |
| Event | Phát `DamageApplied` sau khi Character xác nhận áp dụng. |

#### IWeaponService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-09 |
| Bên gọi | dispatcher gọi |

```csharp
OperationResult<WeaponSelectionState> Select(
    AuthorityContext authority,
    SelectWeaponCommand command);
```

```csharp
OperationResult<IReadOnlyList<ProjectileState>> Fire(
    AuthorityContext authority,
    FireCommand command);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra sở hữu, cấu hình, góc/lực và Energy. |
| Xử lý | Chi phí cùng spawn phải nhất quán, sau đó phát `ProjectileSpawned`. |
| Xử lý | Projectile giữ nguồn/cấu hình riêng. |
| Xử lý | Danh sách trả về không tự thêm hành vi bắn nhiều đạn; số lượng theo cấu hình được duyệt. |

#### IProjectileService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-09 |
| Bên gọi | host physics gọi |

```csharp
OperationResult<ImpactResult> ResolveContact(
    AuthorityContext authority,
    ImpactRequest impact);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Xác minh contact, vòng đời và [quy tắc đạn](../game-design/projectile-interactions.md), chống lặp trước khi gọi Combat. |
| Event | Phát `ProjectileExploded` khi có nổ thật, không lặp tác động do nhiều callback. |
| Xử lý | Cần theo dõi tiến độ lỗi, không bỏ dấu đã xử lý rồi chạy lại toàn bộ. |

#### ITerrainService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-10 |
| Bên gọi | điều phối Dig, Combat và Resolution gọi |

```csharp
OperationResult<TerrainChangeReceipt> Dig(
    AuthorityContext authority,
    DigCommand command);
```

```csharp
OperationResult<TerrainChangeReceipt> Destroy(
    AuthorityContext authority,
    TerrainChange change);
```

```csharp
OperationResult<TerrainChangeReceipt> ReadProgress(
    TerrainId terrainId,
    Revision revision);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra mục tiêu/revision, sở hữu mask và dựng collider. |
| Xử lý | Phân biệt đang chờ, sẵn sàng và lỗi. |
| Xử lý | `TerrainChanged` báo thay đổi/revision, không tự chứng minh collider sẵn sàng. |
| Cần chốt | Thời điểm phát event so với dựng collider cần chốt; Resolution đọc tiến độ riêng. |

#### IInventoryService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-11 |
| Bên gọi | Weapon, Crafting, Loot và Ability gọi |

```csharp
OperationResult<InventoryState> Apply(
    AuthorityContext authority,
    InventoryChange change);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra ID, số lượng, tài nguyên và revision khi cần; sở hữu Scrap/vũ khí/vật phẩm. |
| Ranh giới | Không áp dụng một phần khi thất bại. |
| Event | Phát `InventoryChanged` sau commit. |

#### ICraftingService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-12 |
| Bên gọi | dispatcher gọi |

```csharp
OperationResult<InventoryState> Craft(
    AuthorityContext authority,
    CraftCommand command);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra công thức/quyền mở, phối hợp Inventory/Energy tiêu hao và cấp sản phẩm thống nhất. |
| Xử lý | Thành công mới phát `WeaponCrafted` nếu là vũ khí. |
| Ranh giới | Không giữ kho tài nguyên riêng. |

#### IAbilityService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-13 |
| Bên gọi | dispatcher gọi |

```csharp
OperationResult<AbilityState> Use(
    AuthorityContext authority,
    UseAbilityCommand command);
```

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra | Kiểm tra kỹ năng, mục tiêu, giới hạn dùng và Energy. |
| State sở hữu | Sở hữu trạng thái sử dụng, nhờ nơi sở hữu áp dụng hiệu ứng. |
| Event | Phát `AbilityUsed` sau thành công; kiểu mục tiêu và phạm vi giao dịch còn TBD. |

#### ILootService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-14 |
| Bên gọi | host tương tác, Combat hoặc dispatcher gọi tùy luật nhặt |

```csharp
OperationResult<LootState> Collect(
    AuthorityContext authority,
    LootClaim claim);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Xác minh loot và tương tác hợp lệ. |
| Xử lý | Nhận loot và cấp Inventory phải cùng thành công, trùng yêu cầu không cấp thêm. |
| Event | Phát `LootCollected` sau cấp. |
| Xử lý | Crate phát loot một lần, Gold Chest không mở bằng đạn. |

#### IEnvironmentService

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-15 |
| Bên gọi | điều phối lượt/round gọi |

```csharp
OperationResult<EnvironmentState> Advance(
    AuthorityContext authority);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Cập nhật gió/vòng đời sự kiện theo luật và thời gian tin cậy, áp dụng tác động qua nơi sở hữu. |
| Event | Phát `WindChanged`, `HazardStarted`, `HazardEnded` sau xác nhận. |
| Cần chốt | Lịch và điều kiện kết thúc còn TBD. |

#### IAIController

| Vai trò | Module |
| --- | --- |
| Cung cấp | MOD-16 |
| Bên gọi | host offline gọi |

```csharp
OperationResult<AIIntent> Decide(
    CommandContext caller,
    GameStateSnapshot state);
```

| Nội dung | Quy định |
| --- | --- |
| Xử lý | Chọn không hành động, command hoặc MoveInput cho actor được điều khiển. |
| Xử lý | Host chuyển qua dispatcher để kiểm tra state mới nhất. |
| Xử lý | AI không sửa gameplay hoặc bỏ qua chi phí. |

Truy vấn state chi tiết dùng bản đọc Game State khi phù hợp, không cần getter public cho mọi trường. Lỗi nghiệp vụ giữ bộ `ActionError` ở 3.4; lỗi mô phỏng/cấu hình/collider dùng nhánh lỗi nội bộ đề xuất, cách phục hồi còn chờ chốt.

## Phối hợp một hành động

### Move

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization kiểm tra quyền, Movement nhận input và phối hợp Energy |
| State ảnh hưởng | Movement/Energy. |
| Bảo đảm | Sequence cũ không thay input mới hoặc bị tính phí lại. |
| Bảo đảm | Hết hạn input, mất quyền, disconnect hoặc đóng pha điều khiển cần dừng ý định; thời hạn và cách tính phí còn TBD. |

### Jump

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Movement kiểm tra, Movement phối hợp Energy rồi nhảy |
| State ảnh hưởng | Movement/Energy. |
| Bảo đảm | Không trừ phí mà không áp dụng lần nhảy được chấp nhận, hoặc nhảy khi không trả được phí. |

### Fire

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Weapon kiểm tra, Weapon phối hợp phí/spawn; Projectile/Combat xử lý impact sau |
| State ảnh hưởng | Energy, Inventory nếu luật yêu cầu, và Projectile; impact mới tác động Character/Movement/Terrain/Loot. |
| Bảo đảm | Rejected không trừ phí/spawn. |
| Bảo đảm | Accepted không nghĩa đạn đã hoàn tất. |

### Dig

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Terrain kiểm tra, điều phối authority ghép terrain với phí/phần thưởng nếu có |
| State ảnh hưởng | Terrain/Energy/Inventory theo luật. |
| Bảo đảm | Không trừ/cấp một phần khi từ chối. |
| Bảo đảm | Collider chưa dựng xong thì Resolution chờ đúng revision. |

### Craft

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Crafting kiểm tra, Inventory/Energy xác minh tài nguyên khi áp dụng |
| State ảnh hưởng | Inventory/Energy. |
| Bảo đảm | Tiêu hao, chi phí và sản phẩm cùng thành công hoặc cùng không áp dụng. |
| Bảo đảm | Retry không tạo thêm sản phẩm. |

### Ability

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Ability kiểm tra, Ability phối hợp phí, lượt dùng và hiệu ứng |
| State ảnh hưởng | Ability/Energy cùng nơi sở hữu hiệu ứng. |
| Bảo đảm | Không tiêu hao một phần khi từ chối; phạm vi hoàn tất tác động còn TBD. |

### Loot

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Loot xác minh tương tác/quyền nhận, phối hợp Inventory; nhặt chủ động thì thêm Authorization |
| State ảnh hưởng | Loot/Inventory. |
| Bảo đảm | Một loot chỉ cấp một lần dù nhiều người cùng nhận. |
| Bảo đảm | Cấp thất bại không làm mất pickup; thứ tự chọn người nhận còn TBD. |

### EndTurn

| Nội dung | Quy định |
| --- | --- |
| Kiểm tra và thực thi | Authorization/Turn kiểm tra, Turn quyết định theo luật và phối hợp dừng input khi đóng pha |
| State ảnh hưởng | Turn/Movement; Energy đổi ở mốc reset được chốt. |
| Bảo đảm | Chưa mặc định kết thúc cả đội hay chỉ đánh dấu một người sẵn sàng. |
| Bảo đảm | Đạn, knockback và dựng terrain tiếp tục được theo dõi trong Resolve. |

### Quy tắc phối hợp chung

Hai đồng đội đang có lượt được cùng hành động, dùng chung timer nhưng có Energy, Inventory và lựa chọn vũ khí riêng. Không thêm khóa một hành động cho cả đội. Thứ tự xử lý cùng nhịp và tranh loot/tài nguyên còn TBD, không coi thứ tự callback/gói mạng là luật đã duyệt.

Cơ chế bảo đảm thay đổi tài nguyên cùng thành công cần thiết kế, chỉ kiểm tra trước rồi trừ từng nơi độc lập là chưa đủ. Không yêu cầu tua lại mọi physics nếu lỗi xảy ra sau Accepted; cần theo dõi/phục hồi trước khi Resolution hoàn tất. MOD-19 đồng bộ state/event đã xác nhận, không tính lại damage/chi phí; chi tiết mạng thuộc 3.6.

## Dữ liệu cần bổ sung và phần chờ chốt

Các tên sau chưa có định nghĩa ở 3.4. Đây là đề xuất để review, không phải model được duyệt hoặc được sửa ngầm trong tài liệu đó.

| Kiểu hoặc phần cần bổ sung | Nội dung |
| --- | --- |
| `AuthorityContext` | Ngữ cảnh ghi state do authority tạo; cách cấp quyền còn TBD. |
| `OperationResult<T>` | Phân biệt thành công, từ chối và lỗi nội bộ; phân loại lỗi/phục hồi còn TBD. |
| `GameplayCommand` | Gom command rời rạc hiện có, không thêm hành động mới. |
| `AIIntent` | Không hành động, command hoặc MoveInput cho AI. |
| `MatchSetup` | Cấu hình, arena, roster và khởi tạo actor cho Start; chọn nhân vật, spawn và readiness chưa đủ luật để chốt field. |
| `DamageRequest` | Tác động damage nội bộ có nguồn tin cậy, actor và dữ liệu áp dụng. |
| `KnockbackRequest` | Tác động knockback nội bộ có nguồn tin cậy, actor và dữ liệu áp dụng. |
| `EnergyChange` | Thay đổi Energy nội bộ có nguồn tin cậy, actor và dữ liệu áp dụng. |
| `InventoryChange` | Thay đổi Inventory nội bộ có nguồn tin cậy, actor và dữ liệu áp dụng. |
| `ImpactRequest` | Nguồn tác động và contact/mục tiêu do authority xác nhận. |
| `ImpactResult` | Kết quả/tiến độ chống lặp; phục hồi khi một số tác động đã xảy ra còn TBD. |
| `TerrainChange` | Thao tác terrain tin cậy theo revision. |
| `TerrainChangeReceipt` | Tiến độ Pending/Ready/Faulted theo revision. |
| `ResolutionState` | Cần review mở rộng lỗi/revision đang chờ, chưa tự thay field hiện có. |
| `LootClaim` | Actor/loot và bằng chứng tương tác; nếu nhặt chủ động phải đối chiếu CollectLootCommand với ActionType chưa có CollectLoot. |
| `EndTurn theo cá nhân` | Chỉ thêm readiness theo actor nếu nhóm chọn EndTurn cá nhân. |

Các tác động nội bộ cần thống nhất đơn vị, định danh thao tác và cách ghép thay đổi. Chúng không cho Client tự đặt Health/Energy.

[DES-003](https://github.com/Tienluat123/scrappy-goblins/issues/10) chốt phase, reset Energy, dừng/hết hạn input, EndTurn, điều kiện nhặt, mục tiêu/giới hạn kỹ năng, hành động đồng thời và điều kiện/timeout Resolve. [DES-004](https://github.com/Tienluat123/scrappy-goblins/issues/11) chốt chi phí, khoảng giá trị và balance. Cách phối hợp tài nguyên, chống lặp tác động và phục hồi lỗi do Khoa/Khôi review trong DES-002, không đẩy quyết định kỹ thuật thành thông số balance.

Chưa thấy xung đột quyền sở hữu với bản 3.2. Vị trí dispatcher, chữ ký và model bổ sung vẫn là đề xuất; giữ ID, phân công và hướng phụ thuộc. Bản này chưa nghiệm thu DES-002, còn review và xác nhận ở 3.8.
