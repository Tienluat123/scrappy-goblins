# Giao tiếp giữa các module gameplay

**DES-002**, bước 3.5, phiên bản `0.2.0`, trạng thái **Draft**, cập nhật 12/12/2026

Luật soạn, Khoa review gameplay, Khôi review quyền xử lý và đồng bộ tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9)

## Quy tắc chung

Schema/chữ ký là **Draft**. Dùng [quy ước Command/Result, validation và retry](interface-contracts.md), [dữ liệu chung](shared-data-models.md), [quyền ghi state](../architecture/module-responsibilities.md) và [dependency](../architecture/module-dependencies.md). Online dùng authority trên Dedicated Server, offline dùng local simulation; AI cũng đi qua dispatcher. Tác động nội bộ nhận AuthorityContext do host tin cậy tạo, không mở thành quyền ghi cho Client.

Rejected không để lại thay đổi dở dang. Accepted xác nhận thao tác đã commit, không xác nhận projectile đã hoàn tất. Lỗi sau Accepted là lỗi xử lý tác động đang chờ, không đổi phản hồi cũ thành Rejected hoặc tua lại toàn bộ physics.

## Interface đề xuất

Mỗi interface ghi provider/consumer, chữ ký và bảo đảm riêng. Kiểu nội bộ theo [schema nội bộ](shared-data-models.md#kiểu-nội-bộ-và-kết-quả-xử-lý).

`IMatchService`, `IActionDispatcher`, `IActionAuthorization`, `IGameStateReader` và `IGameplayEventSource` là cổng trong `ScrappyGoblins.Shared`; Core cung cấp implementation, Bootstrap nối cho Online/Presentation. `AuthorityContext`, `OperationResult<T>`, `GameplayCommand` và các model đi qua các cổng này cũng thuộc Shared. Các service chi tiết còn lại là contract nội bộ Gameplay/Core, không bắt Online/Presentation tham chiếu implementation.

### Core và điều phối

#### IMatchService

**Provider:** MOD-01 · **Consumers:** host mô phỏng gọi.

```csharp
OperationResult<MatchState> Start(
    AuthorityContext authority,
    MatchSetup setup);

OperationResult<MatchResult> Finish(
    AuthorityContext authority);
```

- Kiểm tra cấu hình, roster, readiness và vòng đời trận.
- Match đánh giá điều kiện kết thúc, không nhận đội thắng do Client khai.
- Giữ Initial Max Health, điểm đội và kết thúc vì lỗi riêng với thắng/hòa; sở hữu kết quả, phát `MatchStarted`/`MatchEnded` một lần.

#### ITurnService

**Provider:** MOD-02 · **Consumers:** Core/dispatcher gọi.

```csharp
OperationResult<TurnState> Advance(
    AuthorityContext authority);

OperationResult<TurnState> RequestEnd(
    AuthorityContext authority,
    EndTurnCommand command);
```

- Đọc tiến độ Resolution hiện tại, kiểm tra quyền và luật chuyển lượt.
- Sở hữu đội, round, phase, timer; nhờ Energy phục hồi theo luật.
- Phát `TurnStarted`, `TurnEnded`, `PhaseChanged` sau thay đổi hợp lệ.
- Ghi ActorActionState riêng từng goblin theo [4.1.3](../../specifications/core-gameplay-rules.md#413-khi-nào-ngừng-hành-động); dừng ý định khi đóng pha, giữ đạn/knockback/collider trong Resolve. Reset Energy một lần theo TurnId.

#### IResolutionService

**Provider:** MOD-03 · **Consumers:** Turn/Match gọi.

```csharp
OperationResult<ResolutionState> Evaluate(
    AuthorityContext authority);
```

- Theo dõi toàn bộ projectile, chuyển động và terrain liên quan, không chạy lại physics.
- Còn việc chờ hoặc lỗi chưa xử lý thì chưa được coi là đủ điều kiện chuyển lượt.

#### IGameStateReader

**Provider:** MOD-04 · **Consumers:** Core, AI, đồng bộ và UI đọc.

```csharp
OperationResult<GameStateSnapshot> Read();

OperationResult<MatchReadModel> ReadHud();
```

- Gắn với match và quyền xem từ lúc nối hệ thống.
- Chỉ đọc, không phát event hoặc sửa gameplay.
- HUD dùng ReadHud và MatchReadModel; online đọc adapter bản sao đã lọc của MOD-19.
- Chính sách ẩn thông tin còn TBD.

#### IActionDispatcher

**Provider:** đề xuất thuộc điều phối Core MOD-01/02 · **Consumers:** gateway online/local và AI gọi.

```csharp
OperationResult<CommandResult> Dispatch(
    CommandContext caller,
    GameplayCommand command);

OperationResult<InputSequence> SubmitMoveInput(
    CommandContext caller,
    MoveInput input);

OperationResult<MovementState> StopMoveInput(
    AuthorityContext authority,
    EntityId actorId);

OperationResult<InputSequence> SubmitChargeAim(
    CommandContext caller,
    ChargeAimInput input);
```

- Xác thực, chống lặp và chuyển yêu cầu đến nơi thực thi.
- Không giữ bản sao Health/Energy hoặc mô phỏng physics.
- Kết quả nhận input dùng nội bộ, không quy định phản hồi mạng cho từng mẫu MoveInput. StopMoveInput chỉ nhận authority context tin cậy khi disconnect/lease hết hạn/đóng pha; không cho Client dừng actor khác.

#### IActionAuthorization

**Provider:** MOD-02 cung cấp qua Shared · **Consumers:** dispatcher và gameplay dùng.

```csharp
OperationResult<TurnState> Check(
    CommandContext caller,
    GameplayCommand command);

OperationResult<TurnState> CheckMove(
    CommandContext caller,
    MoveInput input);

bool MayAct(
    ulong actorId);
```

- Chỉ đọc quyền điều khiển và điều kiện match/lượt/phase.
- `MayAct` cho biết một goblin có đang được hành động hay không mà không cần caller, dùng cho luật xét goblin khác người gửi như đồng đội trong Goblin Toss. Yêu cầu của chính goblin vẫn đi qua `Check`.
- Có thể từ chối `Unauthorized`, `StaleTurn`, `ActionNotAllowed`; không trừ tài nguyên.
- Gameplay nhận abstraction qua Bootstrap, không tham chiếu Core implementation.

### Gameplay

#### ICharacterService

**Provider:** MOD-05 · **Consumers:** Combat và bên điều phối hiệu ứng gọi.

```csharp
OperationResult<CharacterState> ApplyDamage(
    AuthorityContext authority,
    DamageRequest damage);
```

- Kiểm tra mục tiêu và tác động tin cậy, cập nhật Health/trạng thái Character.
- Phát `HealthChanged`, `PlayerEliminated` theo luật; không tính damage vũ khí hoặc sửa Movement.

#### IMovementService

**Provider:** MOD-06 · **Consumers:** dispatcher, Combat và host gọi.

```csharp
OperationResult<InputSequence> SetInput(
    AuthorityContext authority,
    MoveInput input);

OperationResult<MovementState> StopInput(
    AuthorityContext authority,
    EntityId actorId);

OperationResult<MovementState> Jump(
    AuthorityContext authority,
    JumpCommand command);

OperationResult<MovementState> ApplyKnockback(
    AuthorityContext authority,
    KnockbackRequest effect);
```

- Kiểm tra sequence, quyền, điều kiện di chuyển/nhảy; phối hợp Energy khi có phí.
- Sở hữu chuyển động. Sequence cũ không thay ý định mới hoặc bị tính phí lại; expiry/sequence khi đổi kết nối còn TBD. Nhảy được chấp nhận phải cùng áp dụng chuyển động và phí.
- Dừng input không xóa vận tốc, trọng lực hoặc knockback.
- Nhịp mô phỏng là việc nội bộ, không thêm public Advance chỉ để bọc mỗi frame.

#### IEnergyService

**Provider:** MOD-07 · **Consumers:** Movement, Weapon, Crafting, Ability và Turn gọi.

```csharp
OperationResult<EnergyState> Apply(
    AuthorityContext authority,
    EnergyChange change);
```

- Kiểm tra chi phí/phục hồi theo cấu hình, sở hữu Energy hiện tại.
- Thiếu Energy thì không thay đổi.
- `EnergyChanged` chỉ xác nhận phần đã commit trong hành động liên quan.

#### ICombatService

**Provider:** MOD-08 · **Consumers:** Projectile, Ability và Environment gọi.

```csharp
OperationResult<ImpactResult> ResolveImpact(
    AuthorityContext authority,
    ImpactRequest impact);

OperationResult<ImpactResult> ResolveBlast(
    AuthorityContext authority,
    BlastRequest blast);

OperationResult<ImpactResult> ResolveHit(
    AuthorityContext authority,
    ImpactRequest impact);

OperationResult<ImpactResult> ResolvePull(
    AuthorityContext authority,
    PullRequest pull);
```

- Nhận tác động đã xác minh, tính damage rồi gọi Character/Movement/Terrain/Loot áp dụng.
- `ResolveBlast` xét mọi goblin còn sống khác người bắn có điểm collider gần nhất nằm trong tầm và nón, không bị đất chắn; mỗi goblin nhận damage một lần và bị đẩy theo hướng ngắm, không phá đất hay rương.
- `ResolveHit` dành cho projectile còn bay tiếp sau va chạm (Saw Disc): chỉ goblin bị chạm nhận damage trực tiếp và lực đẩy, rương bị chạm thì vỡ; không phá đất vì projectile tự cắt đường. Mỗi goblin chỉ bị một Saw Disc gọi một lần.
- `ResolvePull` kéo mọi goblin còn sống của cả hai đội có điểm collider gần nhất trong `PullRequest.Radius` về phía tâm, lực giảm theo khoảng cách như lực nổ và bị đất chắn; không gây damage.
- Sau mỗi `ResolveImpact`/`ResolveHit`, event C# `Struck(authority, impact, reach)` báo điểm và tầm tác động cho `EffectService` (vùng keo, mìn bị bắn trúng, damage cho tường/turret) mà Combat không phụ thuộc ngược vào nó.
- Shield Wall và Scrap Turret che vụ nổ, lực hút và Air Blaster như đất (layer Structure cùng Terrain là vật che).
- Không ghi state nội bộ của họ.
- Phát `DamageApplied` sau khi owner Health xác nhận: Character cho goblin, Environment cho boss. Health của tường/turret do `EffectService` trừ và đồng bộ trong `EffectState`, không có `DamageApplied` riêng.

#### IWeaponService

**Provider:** MOD-09 · **Consumers:** dispatcher gọi.

```csharp
OperationResult<ChargeState> StartCharge(
    AuthorityContext authority,
    StartChargeCommand command);

OperationResult<ChargeState> UpdateChargeAim(
    AuthorityContext authority,
    ChargeAimInput input);

OperationResult<ChargeState> CancelCharge(
    AuthorityContext authority,
    CancelChargeCommand command);

OperationResult<WeaponSelectionState> Select(
    AuthorityContext authority,
    SelectWeaponCommand command);

OperationResult<IReadOnlyList<ProjectileState>> Fire(
    AuthorityContext authority,
    FireCommand command);
```

- Kiểm tra sở hữu, cấu hình, góc/lực và Energy.
- Chi phí cùng spawn phải nhất quán, sau đó phát `ProjectileSpawned`.
- Projectile giữ nguồn/cấu hình riêng. ChargeState và nguồn tự bắn tại hạn theo [charge lifecycle](#charge-lifecycle); release và timeout cùng ChargeId chỉ tạo một phát.
- Danh sách trả về không tự thêm hành vi bắn nhiều đạn; số lượng theo cấu hình được duyệt.

#### IProjectileService

**Provider:** MOD-09 · **Consumers:** host physics gọi.

```csharp
OperationResult<ImpactResult> ResolveContact(
    AuthorityContext authority,
    ImpactRequest impact);
```

- Xác minh contact, vòng đời và [quy tắc đạn](../../game-design/projectile-interactions.md), chống lặp trước khi gọi Combat.
- Mìn là trigger trên layer Hazard: projectile chạm vào thì tác động như chạm rương; goblin đi xuyên qua và không đứng lên được. `Explode` cho mìn nổ tại chỗ bằng thông số projectile của nó, phát `ProjectileExploded` với id mới.
- Phát `ProjectileExploded` khi có nổ thật, không lặp tác động do nhiều callback.
- Cần theo dõi tiến độ lỗi, không bỏ dấu đã xử lý rồi chạy lại toàn bộ.

#### EffectService

**Provider:** MOD-09 · **Consumers:** `WeaponService` (Place), `AbilityService` (tường, turret, Vanish), `MatchService` (lượt và bước authority), `GameStateReader` (ai đang Vanish), host (checkpoint) gọi.

```csharp
OperationResult<EffectState> Place(
    AuthorityContext authority,
    EntityId actorId,
    ProjectileDefinitionId projectileDefinitionId,
    float aimDegrees,
    Facing facing,
    EnergyAmount cost);

ActionError? FindWallSpot(
    EntityId actorId,
    Facing facing,
    out Vector2 center);

ActionError? FindTurretSpot(
    EntityId actorId,
    float aimDegrees,
    Facing facing,
    out Vector2 center);

EffectState Build(
    EffectKind kind,
    EntityId actorId,
    Vector2 center);

bool TakeBackWall(EntityId actorId);

ActionError? CheckVanish(EntityId actorId);

void Vanish(EntityId actorId);

bool IsVanished(EntityId actorId);

bool Tick(
    AuthorityContext authority,
    bool acting);

void BeginTurn(TurnId turnId);
void EndTurn(TurnId turnId);
IReadOnlyList<EffectState> Read();
void Restore(IEnumerable<EffectState> effects);
```

- Sở hữu mìn, vùng keo, tường, turret, Vanish và Decoy (`EffectState`). `Place` đặt mìn nơi tia ngắm từ tâm goblin đầu tiên chạm đất trong `placeRange` rồi trừ phí; đủ `maxPerOwner` trả `ActionNotAllowed`, tia không chạm đất trả `InvalidTarget`, cả hai không trừ Energy.
- `Tick` chạy mỗi bước authority ở mọi phase: mìn sẵn sàng sau `armMs`, nổ khi goblin sống bất kỳ (kể cả người đặt) có collider trong `triggerRadius`; goblin trong vùng keo đi ngang với hệ số nhỏ nhất của các vùng đang chồng lên (không cộng dồn) qua `MovementService.SetControlScale`. Trả true khi state đổi mà không có event.
- Đòn có damage chạm tới mìn thì mìn nổ một lần; vụ nổ của mìn có thể kích nổ mìn khác. Mỗi mìn được gỡ trước khi nổ nên không nổ hai lần.
- `FindWallSpot` và `FindTurretSpot` chỉ kiểm tra, không đổi state; `AbilityService` gọi chúng trước khi trừ Energy, rồi gọi `Build` với vị trí trả về. Tường đặt tâm cách tâm goblin `placeDistance` theo hướng mặt, chân trên đất đứng được dưới cả hai cạnh, gần độ cao goblin, không có đất/tường/turret chắn giữa. Turret đáp tại điểm đầu tiên tia ngắm chạm đất đứng được trong `deployRange`; tia gặp goblin, tường hay turret trước thì `InvalidTarget`. Cả hai không chồng lên goblin, đất, tường hay turret (`InvalidTarget`); mỗi goblin một tường và một turret (`ActionNotAllowed` khi cái cũ còn).
- Tường và turret là hộp rắn trên layer Structure: goblin đứng lên được, projectile dừng tại đó (projectile nảy thì nảy, Drill Rocket nổ, Saw Disc dừng), không phải đất để đào. Vụ nổ trừ Health theo khoảng cách tới điểm gần nhất của hộp như với goblin và bị đất chắn; projectile không nổ chỉ trừ Health khi chạm hộp mà không trúng goblin. Hết Health thì gỡ một lần. `Tick` gỡ tường/turret của chủ đã bị loại.
- Khi `acting` (Act của đội bất kỳ, không phải Resolve), mỗi turret bắn goblin còn sống khác đội không đang Vanish hoặc Decoy khác đội gần nhất trong tầm, đo tới điểm collider gần nhất, không bị đất/tường/turret khác che; bằng khoảng cách thì id nhỏ hơn. Phát bắn là projectile thẳng của `ScrapTurretProfile.Shot`, nguồn là chủ turret, xuất phát ngoài hộp; cách nhau ít nhất `shotIntervalMs` và tối đa `shotsPerTurn` phát mỗi lượt đội (`BeginTurn` đặt lại). Đạn đã bắn vẫn bay tiếp khi turret bị gỡ.
- `CheckVanish` từ chối `ActionNotAllowed` khi goblin đang Vanish; `Vanish` tạo một `EffectState` Vanish (không thân, `position` bằng 0) và một Decoy tại vị trí goblin, cả hai có `expiresAfterTurnId` là lượt đội kế tiếp. Goblin giữ collider nên vẫn va chạm và vẫn trúng đòn. Decoy là hộp trigger cỡ goblin trên layer Hazard: goblin đi xuyên, projectile dừng tại đó như mìn, vụ nổ trừ Health như với tường. `Tick` gỡ Vanish và Decoy khi không `acting` ở lượt hết hạn, tức ngay sau Act của lượt đội đối phương kế tiếp, không chờ Resolve; chủ bị loại thì gỡ cả hai, Decoy hết Health thì chỉ gỡ Decoy.
- `MatchService` gọi `BeginTurn` khi bắt đầu lượt và `EndTurn` sau Resolve, trước Hand Over, để gỡ hiệu ứng hết `expiresAfterTurnId`. `GameStateSnapshot`, checkpoint offline và state sync mang danh sách đầy đủ; `StateSyncCodec.WireVersion` tăng vì layout đổi.

#### ITerrainService

**Provider:** MOD-10 · **Consumers:** điều phối Dig, Combat và Resolution gọi.

```csharp
OperationResult<TerrainCarve> PlanDig(
    Vector2Data origin,
    float directionDegrees,
    float range,
    float radius);

OperationResult<TerrainProgress> Destroy(
    AuthorityContext authority,
    TerrainCarve carve);

TerrainProgress ReadProgress();
```

GP-003 triển khai `TerrainService` cho một terrain mỗi trận. `TerrainMask` nằm ở Shared để authority, bản sao Client và phần hiển thị cùng áp dụng một phép khoét: chỉ xóa ô Destructible có tâm nằm trong hình tròn, ô Indestructible giữ nguyên. Mỗi lần khoét xóa được ít nhất một ô tăng revision thêm 1; khoét vào vùng đã trống vẫn thành công ở revision hiện tại.

`PlanDig` thuần kiểm tra: đoạn từ điểm đào tới tâm đào không được đi qua ô bất hoại và trong bán kính phải còn ô phá được, nếu không trả `InvalidTarget` để bên điều phối không trừ Energy. `DigService` (Gameplay) thực hiện một lần đào cho `WeaponService`, chủ của vật phẩm có `ItemEffect.Dig`: kiểm tra goblin còn sống, quyền lượt và đủ Energy, lấy vị trí từ Movement, rồi trừ phí và khoét trong cùng một operation. Góc và hướng mặt lấy từ charge hoặc `UseItemCommand` đã được `WeaponService` kiểm tra. Shovel là vật phẩm `Hold`: `WeaponService.Tick`, chạy mỗi bước Act của trận, đào một nhịp mỗi `HoldSliceMs` (200 ms) theo góc mới nhất, phí mỗi nhịp bằng `energyCost` × 0,2. Nhịp `InvalidTarget` không trừ phí và goblin vẫn giữ; thiếu Energy hoặc mất quyền thì charge chuyển Canceled. Trận không có terrain thì vật phẩm Dig trả `ActionNotAllowed`.

`TerrainColliderBuilder` dựng lại collider của các chunk bị ảnh hưởng ở FixedUpdate kế tiếp, chạy sau script khác nên kịp trước bước physics. Trước đó tiến độ là Pending; xong thì Ready với `ColliderRevision` bằng revision hiện tại; lỗi dựng chuyển Faulted. `TerrainChanged` phát khi commit, không chứng minh collider sẵn sàng; Resolution đọc `ReadProgress` trước khi chuyển lượt.

#### IInventoryService

**Provider:** MOD-11 · **Consumers:** Weapon, Crafting, Loot và Ability gọi.

```csharp
OperationResult<InventoryState> Apply(
    AuthorityContext authority,
    InventoryChange change);
```

- Kiểm tra MaterialId, số lượng, WeaponId duy nhất và revision; sở hữu nguyên liệu/vũ khí. MAT-01 chỉ có một số lượng.
- Không áp dụng một phần khi thất bại.
- Phát `InventoryChanged` sau commit.

#### ICraftingService

**Provider:** MOD-12 · **Consumers:** dispatcher gọi.

```csharp
OperationResult<InventoryState> Craft(
    AuthorityContext authority,
    CraftCommand command);
```

- Kiểm tra công thức/quyền mở, phối hợp Inventory/Energy tiêu hao và cấp sản phẩm thống nhất.
- Từ chối `RecipeUnavailable` khi không có công thức, vũ khí đầu ra chưa có trong dữ liệu trận hoặc goblin đã sở hữu nó; `InsufficientMaterials` và `InsufficientEnergy` khi thiếu. Từ chối thì không đổi gì.
- Thành công mới phát `WeaponCrafted` nếu là vũ khí. Bản C# hiện tại chưa phát event riêng này: client biết kết quả qua `CommandResult`, `InventoryChanged` và `EnergyChanged`.
- Không giữ kho tài nguyên riêng.

#### IAbilityService

**Provider:** MOD-13 · **Consumers:** dispatcher gọi.

```csharp
OperationResult<AbilityState> Use(
    AuthorityContext authority,
    UseAbilityCommand command);
```

- Kiểm tra theo thứ tự: người gọi điều khiển goblin, kỹ năng là của tướng đó và có trong `AbilityConfig` (`AbilityUnavailable`), goblin còn sống, quyền lượt, còn lần dùng, kiểm tra riêng của kỹ năng, rồi Energy. Chỉ khi mọi kiểm tra đạt mới trừ Energy và một lần dùng; từ chối không tốn gì.
- Ngoại lệ thu tường: khi Shield Wall của goblin còn đứng, Q (sau kiểm tra quyền) gỡ tường, không trừ Energy hay lần dùng và không cần còn lần đặt; không hoàn phí/lần đặt cũ.
- Sở hữu trạng thái sử dụng, nhờ nơi sở hữu áp dụng hiệu ứng: dash qua Movement, đường hầm qua Terrain, tường, turret, Vanish và Decoy qua `EffectService`.
- Phát `AbilityUsed` sau thành công; kiểu mục tiêu và phạm vi giao dịch còn TBD. Bản C# hiện tại chưa phát event này: client biết kết quả qua `CommandResult`, `EnergyChanged` và state đồng bộ.

#### ILootService

**Provider:** MOD-14 · **Consumers:** host tương tác, Combat hoặc dispatcher gọi tùy luật nhặt.

```csharp
OperationResult<LootState> Collect(
    AuthorityContext authority,
    LootClaim claim);
```

- Xác minh loot và tương tác hợp lệ.
- Nhận loot và cấp Inventory phải cùng thành công, trùng yêu cầu không cấp thêm.
- Phát `LootCollected` sau cấp.
- Crate phát loot một lần, Gold Chest không mở bằng đạn.

#### IEnvironmentService

**Provider:** MOD-15 · **Consumers:** điều phối lượt/round gọi.

```csharp
OperationResult<EnvironmentState> Advance(
    AuthorityContext authority);
```

- Cập nhật gió/vòng đời sự kiện theo luật và thời gian tin cậy, áp dụng tác động qua nơi sở hữu.
- Phát `WindChanged`, `HazardStarted`, `HazardEnded` sau xác nhận.
- Schema lịch và thông số Provisional theo 4.6.10; không bốc lại lịch khi reconnect, không bắt thực thể lâu dài tự giữ Resolve. Chính sách đòn mới trong Resolve vẫn TBD ở 4.5.13.

#### BotController

**Provider:** MOD-16 (`Gameplay/AI`, AI-001) · **Consumers:** host offline tạo một bot cho mỗi ghế AI; host authority online có thể tạo cho goblin được bot tiếp quản (NET-008).

```csharp
BotController(
    string matchId,
    ulong actorId,
    IActionRequestSender actions,
    IGameStateReader state,
    FirstPlayableGameData data,
    AiProfile profile,
    ISimulationClock clock,
    Rect arenaBounds,
    Random random = null);

void Tick();
```

- Bot chỉ đọc state qua `IGameStateReader` của ghế đó, nên không thấy goblin địch đang Vanish, và chỉ gửi command/MoveInput qua `IActionRequestSender` của ghế; authority vẫn kiểm tra lượt, Energy và mọi luật như với người chơi. Host gọi `Tick` mỗi bước mô phỏng, sau bước của authority.
- Mỗi lượt của mình, bot chờ `ThinkMs`, chế tạo vũ khí tốt nhất đủ tiền, đi về phía địch đến trong tầm giao chiến theo đường `BotNavigator` tìm trên collider địa hình hiện tại (đi bộ, trượt hoặc rơi xuống với sát thương rơi tối đa 10, nhảy, kể cả nhảy lấy đà; tránh nước; ưu tiên chỗ đứng không bị trần che; giữ đủ Energy cho phát bắn rẻ nhất sau khi đi), rồi tìm cú bắn bằng cách giải quỹ đạo theo trọng lực và gió rồi bay thử qua collider của scene; khi chưa có cú trúng có thể đi thêm trong quỹ thời gian đi còn lại của lượt. Sau đó nạp đúng thời gian cho lực đã chọn rồi bắn, bắn tiếp khi còn đủ Energy cho một cú đáng bắn, rồi kết thúc phần lượt của mình. Bot chưa dùng kỹ năng và không chấp nhận Goblin Toss.
- `AiProfile` (Shared) là dữ liệu độ khó Easy/Normal/Hard: sai số góc/lực, phần gió được bù, thời gian được đi, có chế tạo, chọn vũ khí và tránh bắn trúng đội mình hay không. Level 1/2/3 của Offline Practice dùng Easy/Normal/Hard. Số liệu là placeholder, chưa có trong DES-004.
- AI không sửa gameplay hoặc bỏ qua chi phí; dùng ControlAssignment hiện hành, không điều khiển đồng thời với người chơi. Milestone bot online còn TBD.

Truy vấn state chi tiết dùng bản đọc Game State khi phù hợp, không cần getter public cho mọi trường. Lỗi nghiệp vụ giữ bộ `ActionError` ở 3.4; lỗi mô phỏng/cấu hình/collider dùng nhánh lỗi nội bộ đề xuất, cách phục hồi còn chờ chốt.

## Charge lifecycle

**Provisional về cơ chế kỹ thuật.** StartCharge tạo ChargeState tại authority sau xác minh; mốc bắt đầu dùng clock authority. ChargeAimInput cập nhật góc hợp lệ mới nhất theo sequence, không nhận power Client như kết quả chính thức. Release gọi Fire với ChargeId; lực được tính/xác minh từ thời gian nạp và cấu hình 4.6. Góc/lực trong payload phục vụ đối chiếu preview.

| Mốc | Xử lý |
| --- | --- |
| Bắt đầu | Gắn charge với match, actor, TurnId và vũ khí; trạng thái tồn tại đến terminal state |
| Nhấn bắn lần hai | Xác minh charge, quyền, vũ khí, góc/lực và Energy; commit phí/spawn rồi đánh dấu Fired |
| Hết timer đội | Authority chụp charge/góc/lực hợp lệ tại deadline trước khi đóng Act; nếu đủ điều kiện thì đi cùng đường Fire nội bộ, sau đó Resolve |
| Release trùng timeout | Dùng khóa (match, actor, turn, chargeId) cho phát bắn; chỉ một chuyển Charging → Fired được commit, dù khác RequestId |
| Gửi lại sau đổi lượt | Trả kết quả đã lưu, không mở lại charge; request mới hết quyền bị từ chối |
| Không đủ Energy | Không spawn hoặc tính phí; terminal state/hiển thị charge cần review, không tự EndTurn |

**Luật charge:** đổi vũ khí thành công, EndTurn được chấp nhận, mở menu chặn điều khiển hoặc mất focus thì hủy nạp, không bắn/không trừ phí; nạp lại từ đầu. Input canceled không phải release. Auto-fire tại deadline được xử lý trước disable input vì chuyển pha, theo Core Rules 4.3.1–4.3.3.

**Luật cùng deadline:** chụp charge hợp lệ trước mô phỏng, xử lý PlayerId tăng dần và tạo các phát hợp lệ trước bước vật lý tiếp theo; dùng clock authority và góc hợp lệ đã nhận trước deadline, không chờ packet trễ. Chi tiết StartCharge admission, nhịp gửi/giới hạn cập nhật góc và bù trễ vẫn TBD; field/message giữ trạng thái Draft.

## Giao dịch tài nguyên và spawn

**Phương án Provisional:** authority điều phối một luồng ghi state mô phỏng, các module sở hữu chuẩn bị delta trên dữ liệu tạm. Chưa publish state/event hoặc bật projectile vào mô phỏng trong giai đoạn chuẩn bị. Không dùng hai lệnh Apply độc lập như bằng chứng giao dịch nguyên vẹn.

1. Xác thực, tra kết quả cũ và nhận OperationId ổn định. Kiểm tra lại quyền, revision, nguyên liệu, Energy, WeaponId/loot ngay trước commit.
2. Các owner chuẩn bị toàn bộ thay đổi và tài nguyên cần spawn trên dữ liệu tạm. Thất bại thì bỏ toàn bộ phần chuẩn bị; state chính thức không đổi.
3. Commit các delta cùng bản ghi OperationId/kết quả trong một ranh giới công bố tại authority, không có callback, network I/O hoặc hành động xen giữa. Owner vẫn là bên áp dụng state của mình.
4. Revision của các thay đổi gắn cùng commit; chỉ sau commit mới publish bản state nhất quán và event. Client nhận đủ nhóm cập nhật mới hiển thị giao dịch hoàn tất.

| Luồng | Phần phải cùng commit |
| --- | --- |
| Fire | Energy và projectile đã chuẩn bị; không tiêu hao vật liệu mỗi phát. Impact là giai đoạn xử lý tiếp theo, không nằm trong giao dịch spawn |
| Craft | Tất cả MaterialStack, Energy và quyền sở hữu WeaponId; kiểm tra trùng tại commit, thất bại không mất bất kỳ phần nào |
| Loot | Trạng thái nguồn/claim, vật liệu hoặc vũ khí/chuyển đổi trùng và Inventory; một nguồn chỉ có một người nhận theo phân xử 4.4.4 |
| Đồ rơi khi bị loại | Chuyển khỏi kho nguồn và tạo gói loot gắn cùng lần bị loại, không sinh hai bộ thưởng |

API prepare/commit, cách bảo đảm bước công bố không thất bại và cơ chế journal/recovery còn **TBD** trước code Craft/Fire/Loot. Nếu commit gặp lỗi bất ngờ, đóng mô phỏng và giữ OperationId/lỗi để phục hồi, không báo Accepted, hoàn tiền hoặc chạy lại toàn bộ một cách mù quáng. Cơ chế này là giao dịch runtime trong match; không thay transaction lưu kết quả backend.

Không khóa hành động của cả đội trong lúc chờ mạng. Chỉ serialize phần commit tại authority; thứ tự xử lý hành động cùng nhịp ngoài luật claim đã chốt còn TBD.
