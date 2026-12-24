# Dữ liệu dùng chung giữa các module

**DES-002**, bước 3.4, phiên bản `0.2.1`, **Draft**, cập nhật 13/12/2026. Luật soạn, Khoa và Khôi review tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9).

## Phạm vi và cách đọc

Schema logic đề xuất cho [Gameplay](gameplay-contracts.md), [Networking](networking-backend-contracts.md) và [Presentation](presentation-contracts.md). Tên field/enum và kiểu mới đều **Draft**, không phải C# hoặc wire format đã duyệt. `?` là tùy chọn, `[]` là danh sách, `TBD` là chưa đủ quyết định. Các khối `text` ghi mỗi field một dòng.

State chỉ được module sở hữu sửa; Game State tổng hợp bản đọc bất biến. Online dùng Dedicated Server, offline dùng local simulation cùng luật. Các ID/model trao đổi, `AuthorityContext`, `OperationResult<T>` và `GameplayCommand` thuộc namespace `ScrappyGoblins.Shared`; chỉ kiểu nội bộ không đi qua ranh giới mới ở assembly tính năng. Shared không chứa NGO/Nakama/GameObject hoặc implementation. Cấu hình ở asset thuộc tính năng, không lưu Health/Energy/Inventory runtime trong asset dùng chung.

DEV-001 triển khai tập con dùng cho First Playable trong `Assets/_Game/Shared`: kiểu cơ bản, state trận/nhân vật, command đã rõ payload, result và các cổng dùng chung. Collection của snapshot được sao chép và chỉ đọc. `EnergyAmount` tạm giữ `double` trong bộ nhớ để không mất phần lẻ; đây không phải wire encoding, fixed-point, quy tắc làm tròn hay cách tính phí movement cuối cùng. Full control assignment, schema kỹ năng/loot và encoding mạng vẫn theo task chức năng và các TBD bên dưới; chưa được tự chốt từ mã nền này.

## Định danh, kiểu cơ bản và enums

UserId là tài khoản, PlayerId là người trong trận, EntityId là đối tượng runtime; CharacterId/WeaponId là khóa cấu hình. ID Client khai không chứng minh quyền điều khiển. Runtime ID dùng profile số Draft theo góp ý N1; wire format cuối cần review.

| Kiểu | Kiểu cơ bản | Quy tắc |
| --- | --- | --- |
| `MatchId` | `string` | Mã Nakama/allocation hoặc offline-guid; giới hạn tại Interface Contracts |
| `RequestId` | `uint` | Profile Draft theo N1: bắt đầu 1, tăng theo (match, actor), giữ nguyên khi retry/reconnect |
| `TurnId` | `uint` | Profile Draft theo N1: tăng trong match, giữ qua bốn pha |
| `UserId` | `string` | ID từ Nakama được backend xác thực; có thể không có với người chơi offline hoặc AI |
| `PlayerId` | `int` | Duy nhất trong match, miền giá trị và ánh xạ vào roster còn TBD |
| `EntityId` | `ulong` | Duy nhất trong match, không tái sử dụng khi còn có thể nhận yêu cầu/event cũ; `actorId`, `projectileId`, `lootId`, `hazardId` dùng kiểu này |
| `CharacterId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `WeaponId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `ProjectileDefinitionId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `ItemId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `RecipeId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `AbilityId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `ArenaId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `LootDefinitionId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `HazardDefinitionId` | `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `TerrainId` | `string` | Định danh phần địa hình trong match, cách chia phần/chunk còn TBD |
| `Revision` | `ulong` | Phiên bản dữ liệu; không giảm trong phạm vi đang theo dõi, reset/reconnect còn TBD |
| `ServerTick` | `ulong` | Nhịp mô phỏng; không giảm trong phạm vi đang theo dõi, reset/reconnect còn TBD |
| `InputSequence` | `uint` | Profile Draft theo N1: tăng theo (match, actor); baseline/reconnect phải cung cấp mốc nối tiếp hoặc epoch đã xác nhận |
| `EventId` | `ulong` | Profile Draft theo N1: tăng theo match; dedupe theo (matchId, eventId) |
| `MaterialId` | `string` | Khóa MAT-01–MAT-07, không rỗng; ItemId dành cho item khác nếu có |
| `ChargeId` | `string` | Duy nhất trong (match, actor, turn); giữ nguyên khi release/timeout/retry |
| `OperationId` | `string` | Định danh tác động/giao dịch nội bộ chống lặp; phạm vi và lưu bền còn TBD |
| `SimulationTimeMs` | `long` | Mốc mili giây của clock mô phỏng authority; không phải giờ UTC Client |

Không wrap hoặc tái sử dụng ID khi còn request/event trong match. Nếu hết miền ID, dừng nhận thao tác liên quan theo lỗi kỹ thuật đã định nghĩa; không reset counter vì reconnect. Giới hạn nhận request và lưu cache theo [Interface Contracts](interface-contracts.md#giới-hạn-request-và-cache).

### Vector2Data

```text
float x
float y
```

Số hữu hạn. Vị trí u, vận tốc u/s; hướng/lực ghi đơn vị theo field.

## Enums

| Enum | Giá trị Draft |
| --- | --- |
| GameMode | Online, OfflinePractice |
| MatchFormat | OneVsOne, TwoVsTwo |
| TeamId | None, TeamA, TeamB; None không có quyền hành động |
| MatchStatus | Waiting, Running, Finished, Faulted |
| CharacterStatus | Alive, Eliminated; Health về 0 thì loại theo Core Rules 4.2.3 |
| ActionStatus | Accepted, Rejected; Accepted không có nghĩa impact đã xong |
| ActionType | Jump, StartCharge, Fire, CancelCharge, UseItem, Craft, SelectWeapon, UseAbility, EndTurn, CollectLoot, GoblinToss |
| TurnPhase | Plan, ActTogether, Resolve, HandOver |
| MatchOutcome | Winner, Draw; Winner cần winnerTeamId |
| MatchTerminationReason | TeamEliminated, FinalHealthScore, SimultaneousElimination, TechnicalFailure; mapping cuối cần review |
| WeaponCategory | Basic, Light, Heavy |
| MaterialRarity | Common, Uncommon, Rare, Epic |

Tên enum là đề xuất biểu diễn luật ở [4.1–4.5](../../specifications/core-gameplay-rules.md), không tạo thêm luật. MoveInput và cập nhật góc khi nạp là ý định liên tục, tách khỏi command rời rạc.

### EnergyAmount

Đại lượng logic giữ phần Energy lẻ; encoding còn **TBD**. Phương án fixed-point **Provisional**: 1 Energy = 1.000 đơn vị nguyên, 100 Energy = 100.000. Nếu chọn phương án này, cost, state và event cùng dùng một đơn vị; tích lũy phần dư của phép tính theo thời gian, không làm tròn mỗi tick. Phép chia/làm tròn hiển thị và bước cuối thiếu phí cần Khoa/Khôi duyệt trước triển khai.

## Dữ liệu cấu hình cần trao đổi

Giá trị và trạng thái phê duyệt theo [Game Data & Balance](../../specifications/game-data-balance.md). ID không rỗng/trùng, tham chiếu tồn tại; chi phí/số lượng không âm, Health/Mass dương, số thực hữu hạn, min ≤ max. Mỗi giá trị có một nguồn, Client chỉ đọc phần được phép; quy tắc phiên bản cấu hình giữa Client/server còn TBD.

### MatchConfig

**Sở hữu:** MOD-01/02.

```text
MatchFormat format
int maximumRounds
int teamTurnsPerRound
int teamTurnDurationMs
int resolutionTimeoutMs
int disconnectDetectionMs
int? readyTimeoutMs
string configurationVersion
```

Giá trị theo [4.6.1](../../specifications/game-data-balance.md#461-match-configuration); ready timeout và cách kiểm tra configurationVersion còn Provisional. Đội đầu do authority chọn một lần, không nhận từ Client.

### CharacterDefinition

**Sở hữu:** MOD-05.

```text
CharacterId characterId
int maxHealth
AbilityId activeAbilityId
AbilityId passiveAbilityId
```

Movement dùng cấu hình riêng của MOD-06. Một active và một passive; tác dụng chưa duyệt giữ TBD ở 4.5.

### MovementConfig

**Sở hữu:** MOD-06.

```text
float speed
float jumpImpulse
float mass
Vector2Data colliderSize
TBD activeControlParameters
```

u/s, N·s và kg; miền điều khiển/giảm tốc/blocked cần prototype. Không lưu vận tốc runtime trong asset.

### EnergyConfig

**Sở hữu:** MOD-07.

```text
EnergyAmount maxEnergy
(ActionType, EnergyAmount)[] actionCosts
EnergyAmount movementCostPerSecond
```

Chi phí craft, fire và ability đọc từ cấu hình tính năng, không chép thành hai nguồn giá. Đơn vị theo [EnergyAmount](#energyamount).

Tập con C# của DATA-001 dùng `MaxEnergy`, `MovementCostPerSecond` và `JumpCost`; chưa triển khai danh sách `actionCosts` tổng quát. Air Control dùng cùng phí Movement và không bị tính thêm lần nữa. Fire và Shovel đọc giá từ từng `WeaponDefinition`, craft đọc từ `RecipeDefinition`, kỹ năng chủ động đọc từ `AbilityDefinition` trong `AbilityConfig`. Đây là profile triển khai hiện tại, không thay schema mở rộng hoặc chốt wire encoding.

### MaterialDefinition

MOD-11/14. `MaterialId materialId; MaterialRarity rarity`

### MaterialStack

MOD-11/14. `MaterialId materialId; int quantity`

### WeaponDefinition

**Sở hữu:** MOD-09.

```text
WeaponId weaponId
ProjectileDefinitionId projectileDefinitionId
EnergyAmount energyCost
(float, float) aimRangeDegrees
(float, float) shotPowerRange
int projectilesPerShot
float spreadDegrees
WeaponCategory category
ItemUse use
ItemEffect effect
BlastProfile? blast
```

Bán kính dùng world units; góc dùng độ, lực chuẩn hóa 0–1. `use` là Charged (góc và lực), Click (một lần, theo góc) hoặc Hold (liên tục khi giữ); `effect` là Projectile, Dig, Blast, Place hoặc Hook. Hold chỉ đi với Dig, Charged không đi với Dig, Place và Hook chỉ đi với Click. `projectileDefinitionId` bắt buộc với Projectile và Place, bỏ trống với Dig/Blast/Hook; projectile của Place phải có `mine` và không được bắn ra: Place đặt mìn nơi tia ngắm đầu tiên chạm đất trong `placeRange`. Các projectile của một phát chia đều trong `spreadDegrees`, tính giữa hai viên ngoài cùng và đối xứng quanh góc ngắm. `blast` bắt buộc với Blast: `FloatRange range` là tầm ở lực thấp nhất và cao nhất, `float coneDegrees` là độ mở toàn phần của nón, cùng `int damage` và `float impulse` đẩy theo hướng ngắm; Blast không tạo projectile. `hook` bắt buộc với Hook: `float range`, `float speed` lúc kéo và `float hop` là vận tốc nảy lên khi hết dây. Với Hold, `energyCost` là phí mỗi giây giữ. Nhóm Basic/Light/Heavy không phải rarity nguyên liệu.

### ProjectileDefinition

**Sở hữu:** MOD-09.

```text
ProjectileDefinitionId projectileDefinitionId
float minSpeed
float maxSpeed
float gravityScale
bool affectedByWind
int lifetimeMs
int damagePerHit
Direct | Explosion | None damageApplication
float damageRadius
float terrainDestructionRadius
float maxImpulse
ProjectileDefinitionId? childProjectileDefinitionId
int childCount
int? durationTeamTurns
string behaviorId
TBD effectParameters
```

Damage lưu trên mỗi projectile/thành phần, không lưu thêm tổng damage trong WeaponDefinition. Shotgun bắn 5 projectile ×8 HP; Cluster tạo một bom mẹ 0 HP, tách 3 projectile con ×20 HP. Các thông số lấy từ 4.6, tổng ở Weapon Overview là suy ra. Speed dùng u/s, radius dùng u, impulse dùng N·s; tốc độ nằm trong min..max, góc/lực nạp thuộc WeaponDefinition. Schema effectParameters còn Draft/TBD; các giá trị ở 4.6 không có nghĩa là schema đặc thù đã hoàn tất:

| Profile | Tham số schema còn cần định nghĩa trước triển khai |
| --- | --- |
| Shotgun | Góc tỏa và cách rải các viên |
| Cluster, nổ trễ | Hướng từng bom con, fuse và điều kiện tách/nổ |
| Air Blaster | Góc hình nón, tầm tối thiểu/tối đa và truy vấn vật chắn |

Giá trị lấy từ Special Behavior/Physics Configuration; encoding còn TBD, không chép thành một bộ balance thứ hai.

Tập con C# hiện tại đã có tham số cho nảy, fuse và tách bom con, chưa dùng `childProjectileDefinitionId`, `durationTeamTurns`, `behaviorId` hay `effectParameters`. `float restitution` lớn hơn 0 làm projectile nảy khỏi vật rắn và goblin, giữ phần vận tốc này theo pháp tuyến, thay vì tác động ở lần chạm đầu. `bool detonatesOnExpiry` là fuse: hết lifetime trong vùng mô phỏng thì tác động tại chỗ thay vì biến mất. `Submunitions? submunitions` gồm `ProjectileDefinition projectile`, `int count` và `float spreadDegrees`; khi có, tác động của projectile là tách thành các viên con ở tốc độ tối đa của chúng, chia đều quanh hướng bay, và bom mẹ không gây damage. Góc tỏa Shotgun và nón Air Blaster nằm ở `WeaponDefinition`.

Mỗi projectile có tối đa một cơ chế đặc biệt trong các cơ chế nảy, tách, xuyên, khoan, neo, mìn và vùng. `PierceProfile? pierce` gồm `float range`: projectile xuyên qua đất có thể phá và goblin, cắt đường rộng `terrainDestructionRadius` mỗi bên, gây damage trực tiếp một lần cho mỗi goblin rồi dừng không tác động khi hết tầm, hết lifetime hoặc gặp đất không thể phá; projectile xuyên phải là `Direct`. `DrillProfile? drill` gồm `float speed`, `float maxDepth` và `float tunnelRadius`: chạm đất có thể phá thì đi thẳng ở `speed`, không gravity/gió, khoét đường hầm phía sau tâm và nổ khi tâm đã vào đất rồi ra khỏi đất, khi đủ `maxDepth` hoặc khi chạm goblin, rương, vật rắn khác hay đất không thể phá. `AnchorProfile? anchor` gồm `int warningMs`, `float pullRadius`, `float pullImpulse` và `int detonateDelayMs`: chạm vật rắn thì đứng yên tại điểm chạm, sau `warningMs` kéo goblin một lần rồi nổ sau `detonateDelayMs`; lifetime chỉ giới hạn lúc bay. `MineProfile? mine` gồm `float placeRange`, `int armMs`, `float triggerRadius`, `int maxPerOwner` và `int teamTurns`: mìn nằm yên, sẵn sàng sau `armMs`, nổ theo các thông số damage của projectile khi goblin sống bất kỳ vào `triggerRadius` hoặc khi bị đòn có damage chạm tới. `ZoneProfile? zone` gồm `float radius`, `int teamTurns` và `float controlScale` trong (0, 1]: khi projectile chạm vật rắn, tại điểm chạm để lại vùng bán kính `radius` nhân tốc độ di chuyển ngang của goblin bên trong với `controlScale`. Projectile khoan, neo hoặc mìn phải là `Explosion`; projectile vùng không được là `Explosion`.

### RecipeDefinition

**Sở hữu:** MOD-12.

```text
RecipeId recipeId
MaterialStack[] ingredients
EnergyAmount energyCost
WeaponId outputWeaponId
```

Đầu ra một vũ khí, thành phần cố định, không có scrapCost song song với MAT-01. Điều kiện mở công thức và schema availability còn TBD.

### AbilityDefinition

**Sở hữu:** MOD-13.

```text
AbilityId abilityId
EnergyAmount energyCost
int? maxUsesPerMatch
int? durationTeamTurns
string effectId
TBD effectParameters
```

Passive không trực tiếp mất Energy; remainingUses chỉ áp dụng nơi có giới hạn. Chi phí/số lần và thông số hiệu ứng chưa duyệt vẫn Provisional.

Tập con C# hiện tại là `AbilityConfig` trong `FirstPlayableGameData.Abilities`: danh sách `AbilityDefinition` của kỹ năng chủ động (`abilityId`, `displayName`, `energyCost`, `maxUsesPerMatch`) và mỗi kỹ năng một profile thay cho `effectId`/`effectParameters`. `DrillRushProfile` gồm tầm, tốc độ và bán kính đường hầm; `ShieldWallProfile` gồm Health, rộng, cao, khoảng đặt phía trước và số lượt đội; `ScrapTurretProfile` gồm Health, cạnh thân, tầm phóng, tầm bắn, khoảng cách giữa hai phát (ms), số phát mỗi lượt đội, số lượt đội và `ProjectileDefinition` của phát bắn (damage một phát); `VanishProfile` gồm Health, rộng và cao của Decoy, còn thời hạn Vanish là luật (hết Act của lượt đội đối phương kế tiếp) nên không có trong profile. Hệ số bị động (Heavy Body, Magnetic Collector, Hidden Treasure) cũng nằm trong `AbilityConfig`. Kỹ năng của tướng không có trong danh sách thì Q bị từ chối `AbilityUnavailable`. `durationTeamTurns` nằm trong profile của kỹ năng tạo thực thể.

### ArenaDefinition

**Sở hữu:** Arena/Terrain.

```text
ArenaId arenaId
(Vector2Data min, Vector2Data max) bounds
(TeamId, Vector2Data)[] spawnPositions
```

Bounds mô tả vùng mô phỏng; vùng rơi xuống vực khác với mép trái/phải. Hình vùng, spawn validity và chia terrain cần prototype.

### LootDefinition

**Sở hữu:** MOD-14.

```text
LootDefinitionId lootDefinitionId
MaterialRollRange[] baseMaterials
LootStage[] bonusStages
bool scaleBaseByTeamSize
bool scaleBonusByTeamSize
WeaponCategory? weaponRewardCategory
```

Gồm bảng trọng số theo round, số lần bốc và tập vũ khí thưởng của [4.6.7](../../specifications/game-data-balance.md#467-loot-tables). Base material dùng phân bố nguyên đều từ minQuantity đến maxQuantity; min = max là phần thưởng cố định. scaleBase/Bonus áp dụng hệ số số người mỗi đội của 4.6.7, không nhân đôi lần nữa khi sinh thêm Supply Crate. RNG thuộc authority, kết quả được giữ theo lootId trước claim, không bốc lại khi retry. Encoding mạng còn Draft.

### MaterialRollRange và LootStage

```text
MaterialRollRange
  MaterialId materialId
  int minQuantity
  int maxQuantity

WeightedMaterialEntry
  MaterialId materialId
  int weight
  int unitsPerDraw

LootStage
  int fromRound
  int toRound
  int drawCount
  WeightedMaterialEntry[] entries
```

Miền min/max là số nguyên không âm, min ≤ max; weight không âm, tổng weight > 0; các stage không chồng và phủ các round cần dùng. Mỗi draw chọn một entry theo trọng số, nhận unitsPerDraw; gộp các MaterialId trùng. Stage và hệ số phần thưởng được giữ lúc nguồn xuất hiện.

### EnvironmentConfig

**Sở hữu:** MOD-15.

```text
TBD windParameters
HazardDefinitionId[] hazardDefinitions
TBD scheduleParameters
```

Tham số gió và lịch theo 4.6.10; đơn vị gió u/s² là đề xuất của profile, lịch chưa được phê duyệt.

### FallDamageConfig

**Sở hữu:** MOD-06/08.

```text
TBD impactMeasurement
float threshold
TBD damageFormula
```

Movement nhận diện mỗi lần tiếp đất, Combat tính rồi Character áp dụng một lần. Ngưỡng/công thức còn Provisional ở 4.6.9.4.

### MatchSetup

**Sở hữu:** MOD-01.

```text
MatchId matchId
MatchConfig config
ArenaId arenaId
PlayerState[] roster
(EntityId, Vector2Data)[] spawnAssignments
TBD readiness
```

## Trạng thái trong trận

Các state nằm trong một MatchId; actorId luôn là EntityId của goblin, không dùng PlayerId thay thế. Consumers đọc qua projection phù hợp, không giữ nguồn mutable thứ hai.

### MatchState

**Sở hữu:** MOD-01.

```text
MatchId matchId
GameMode mode
MatchFormat format
ArenaId arenaId
MatchStatus status
```

### PlayerState

**Sở hữu:** MOD-01.

```text
PlayerId playerId
UserId? userId
TeamId teamId
EntityId actorId
ControlAssignment control
```

Đúng một goblin/người. Online ánh xạ NGO → UserId → PlayerId → actorId sau admission; đổi người/bot không tạo goblin mới.

### TurnState

**Sở hữu:** MOD-02.

```text
TurnId turnId
int roundNumber
TeamId activeTeam
TurnPhase phase
int remainingTimeMs
SimulationTimeMs? actionDeadlineMs
ActorActionState[] actorActions
```

MOD-02 giữ đồng hồ. TurnId giữ qua bốn pha; RoundNumber tăng sau hai lượt hoàn tất nếu còn trận. actorActions ghi riêng từng goblin; người bị loại không bị chờ EndTurn.

### CharacterState

**Sở hữu:** MOD-05.

```text
EntityId actorId
CharacterId characterId
int currentHealth
int maxHealth
CharacterStatus status
int initialMaxHealth
```

Initial Max Health giữ nguyên để tính điểm, kể cả bị loại; bắt đầu đầy Max Health, Health về 0 thì loại theo 4.2.3.

### MovementState

**Sở hữu:** MOD-06.

```text
EntityId actorId
Vector2Data position
Vector2Data velocity
bool isGrounded
Facing facing
```

`facing` (Right/Left) theo `facing` của `MoveInput` được chấp nhận gần nhất, không phụ thuộc chiều `axis`; mẫu dừng chỉ đổi hướng khi goblin còn quyền hành động. Ngoại lệ là khi đang có charge: lúc đó hướng mặt giữ theo `facing` của StartCharge/ChargeAimInput/Fire/UseItem. Góc ngắm của các lệnh này tính theo `facing` gửi kèm. Dữ liệu nhận diện cú rơi/tiếp đất, lực và làm chậm: schema TBD. Passive physics không bị xóa khi StopInput hoặc đóng lượt.

### EnergyState

**Sở hữu:** MOD-07.

```text
EntityId actorId
EnergyAmount currentEnergy
EnergyAmount maxEnergy
TurnId? lastResetTurnId
```

Reset đầy một lần ở đầu lượt đội theo TurnId; giữ phí lẻ trong lượt, không âm/không vượt Max Energy. Bước đi cuối thiếu phí và hiển thị làm tròn: TBD.

### InventoryState

**Sở hữu:** MOD-11.

```text
EntityId actorId
Revision revision
MaterialStack[] materials
WeaponState[] weapons
```

Một MaterialId có một số lượng; Scrap là MAT-01, không có scrapCount độc lập. Không giới hạn số loại vũ khí; mỗi WeaponId xuất hiện tối đa một lần. Không gửi Inventory đối thủ nếu không được phép.

### ItemStack

Inventory/cấu hình. `ItemId itemId; int quantity`

Chỉ dùng nếu có item ngoài bảy nguyên liệu; không giữ thêm bản MAT-01 có quyền sửa độc lập. Cấu hình dùng giá trị riêng, không trỏ vào kho runtime.

### WeaponState

MOD-11. `WeaponId weaponId`

Đại diện quyền sở hữu, không có quantity/ammo/durability. Lựa chọn hiện tại do WeaponSelectionState giữ.

### WeaponSelectionState

**Sở hữu:** MOD-09.

```text
EntityId actorId
WeaponId? selectedWeaponId
float aimDegrees
```

Không sở hữu danh sách vũ khí. ChargeState quản lý lần nạp riêng; đổi lựa chọn không sửa projectile đã tồn tại.

### ProjectileState

**Sở hữu:** MOD-09.

```text
EntityId projectileId
EntityId sourceActorId
WeaponId weaponId
ProjectileDefinitionId projectileDefinitionId
Vector2Data position
Vector2Data velocity
TurnId? expiresAfterTurnId
```

Nguồn/cấu hình giữ theo lần spawn; lifecycle và dấu cường hóa Power Ring cần schema TBD, chống impact lặp. Combat/Resolution/đồng bộ chỉ đọc.

### TerrainState

MOD-10. `TerrainId terrainId; Revision revision`

Mask/collider thuộc MOD-10; full/delta, content hash/check và encoding theo prototype. Revision khớp không đủ chứng minh nội dung khớp.

### AbilityState

**Sở hữu:** MOD-13.

```text
EntityId actorId
AbilityId abilityId
int? remainingUses
EntityId? deploymentId
TurnId? expiresAfterTurnId
TBD effectState
```

State tạo/thu tường và hiệu ứng dài hạn tách khỏi việc kích hoạt đang chờ. Bộ đếm không reset vì reconnect hoặc bot. effectState/visibility còn TBD.

Tập con C# hiện tại chỉ có `actorId`, `abilityId` và `remainingUses`; chỉ người điều khiển goblin nhận state này (`OwnAbility` trong state sync), checkpoint offline lưu số lần đã dùng (`abilityUsesSpent`). Tường và turret đang đứng là `EffectState` thuộc MOD-09, không nằm trong `AbilityState` qua `deploymentId`.

### LootState

**Sở hữu:** MOD-14.

```text
EntityId lootId
LootDefinitionId lootDefinitionId
Vector2Data position
bool available
TBD spawnStage
MaterialStack[] selectedMaterials
TBD weaponReward
OperationId? grantOperationId
OperationId? sourceEliminationId
TBD containerState
```

Gói nguyên liệu/giai đoạn lưu lúc nguồn xuất hiện; vũ khí rương chọn khi mở/phá hợp lệ. Trạng thái cấp thưởng chưa rõ phải giữ pending, không cấp lại hoặc bốc lại. Đồ rơi liên kết một lần bị loại.

### EffectState

**Sở hữu:** MOD-09.

```text
EntityId effectId
Mine | Glue | Wall | Turret | Vanish | Decoy kind
string definitionId
EntityId ownerActorId
Vector2Data position
bool armed
TurnId expiresAfterTurnId
int health
```

Mìn, vùng keo, Shield Wall và Scrap Turret đang nằm trên bản đồ, cả hai đội đều thấy. Mìn và vùng keo có `definitionId` là `ProjectileDefinitionId`, thông số lấy từ `mine`/`zone` của projectile; tường và turret có `definitionId` là `AbilityId`, thông số lấy từ profile tương ứng trong `AbilityConfig`, `position` là tâm hộp. Vanish và Decoy có `definitionId` là `vanish`/`decoy`; Vanish không có thân và `position` bằng 0, chỉ cho biết ai đang ẩn, còn `position` của Decoy là tâm hộp tại chỗ Sneak đứng lúc Vanish. Chỉ mìn có thể chưa `armed`. `health` là Health còn lại của tường/turret/Decoy (lớn hơn 0) và bằng 0 với mìn, vùng keo, Vanish. Hiệu ứng bị gỡ sau Resolve của `expiresAfterTurnId`, trước Hand Over, riêng Vanish và Decoy bị gỡ ngay khi Act của lượt đó kết thúc; mìn và vùng keo ở lại khi người đặt bị loại, còn tường, turret, Vanish và Decoy bị gỡ cùng chủ. Mục Vanish gửi cho cả hai đội vì nó không chứa vị trí; đội đối thủ chỉ biết goblin đang ẩn, điều vốn thấy được khi nó biến mất. Checkpoint offline và mọi bản đồng bộ đều mang danh sách đầy đủ; mìn chưa sẵn sàng khi khôi phục tính lại thời gian sẵn sàng từ đầu, turret khôi phục có lại số phát của lượt. Checkpoint giữ tên trường JSON `projectileDefinitionId` cho `definitionId` để bản lưu cũ vẫn đọc được.

### HazardState

**Sở hữu:** MOD-15.

```text
EntityId hazardId
HazardDefinitionId hazardDefinitionId
Vector2Data? position
int? health
int? expiresAtRound
TurnId? expiresAfterTurnId
TBD warning
TBD lifecycle
```

Boss nhỏ/lớn có Health; cảnh báo và tiến độ khác nhau theo loại. Tác động đi qua module sở hữu; không gửi dữ liệu ẩn không được phép.

### EnvironmentState

**Sở hữu:** MOD-15.

```text
HazardState[] activeHazards
WindState wind
EventScheduleState schedule
```

### ResolutionState

**Sở hữu:** MOD-03.

```text
TurnId turnId
EntityId[] pendingProjectiles
OperationId[] pendingEffects
bool movementSettled
TerrainProgress[] terrainProgress
SimulationTimeMs deadlineMs
Pending | Ready | Faulted | TimedOut status
InternalFailure? failure
```

Theo dõi cả lỗi và tác động còn chờ; không chỉ projectile. Deadline không reset vì đòn mới. Timeout/lỗi kỹ thuật không được biến thành hòa hoặc Resolve thành công.

### MatchResult

**Sở hữu:** MOD-01.

```text
MatchId matchId
MatchOutcome? outcome
TeamId? winnerTeamId
MatchTerminationReason terminationReason
PlayerState[] participants
TeamHealthScore[] teamScores
```

Điểm giữ tử số/mẫu số để so sánh chính xác, không so số float đã làm tròn. Goblin bị loại góp 0 Current Health nhưng giữ Initial Max Health. Khi lỗi kỹ thuật: outcome/winner không có giá trị; schema lý do còn Draft. Kết quả phát/lưu một lần.

### ControlAssignment

**Sở hữu:** MOD-18 xác minh, authority áp dụng (`ServerDisconnectController`, NET-008).

```text
SeatControllerKind controller   // Human | Bot
ulong controlRevision
SeatConnectionState connectionState // Connected | Disconnected | Abandoned
bool resumeAtTeamTurn
```

MOD-18 xác minh phiên, authority chuyển quyền theo 4.1.6. Chỉ một nguồn điều khiển; chuyển quyền không reset state hoặc quyền hành động. Khi trả quyền cho người chơi kết nối lại ở đầu lượt kế tiếp của đội mình, bot dừng trước rồi `ControlRevision` tăng thêm 1.

### ActorActionState

MOD-02. `EntityId actorId; Acting | Finished | Eliminated status`

### ChargeState

**Sở hữu:** MOD-09.

```text
ChargeId chargeId
EntityId actorId
TurnId turnId
WeaponId weaponId
SimulationTimeMs startedAtMs
float latestAimDegrees
InputSequence lastAimSequence
Charging | Fired | Canceled status
```

Authority giữ mốc bắt đầu và góc hợp lệ mới nhất để tính lực tại deadline. Client chỉ preview. Mốc authority/aim cutoff và ordering hai người cùng hạn theo [charge lifecycle](gameplay-contracts.md#charge-lifecycle).

### WindState

MOD-15. `int roundNumber; Vector2Data acceleration`

### EventScheduleState

**Sở hữu:** MOD-15.

```text
string scheduleId
TBD slots
TBD progress
```

Lịch chọn một lần theo match, không bốc lại khi đổi lượt/reconnect. Slots và tiến độ là schema Provisional theo lịch 4.6.10.

### TerrainProgress

**Sở hữu:** MOD-10.

```text
TerrainId terrainId
Revision requiredRevision
Revision? colliderRevision
Pending | Ready | Faulted status
```

Ready chỉ khi collider đã hoàn tất revision đang cần; TerrainChanged không thay cho kiểm tra này.

### TeamHealthScore

MOD-01 tổng hợp. `TeamId teamId; long currentHealthSum; long initialMaxHealthSum`

### GoblinTossState

**Sở hữu:** MOD-06 (`MovementService`), chỉ nằm trên authority.

```text
EntityId throwerId
EntityId targetId
SimulationTimeMs expiresAtMs
```

Mỗi trận chỉ có một đề nghị chờ, vì chỉ hai goblin của đội đang có lượt được hành động. Đề nghị không vào snapshot hay checkpoint; Client biết qua event `GoblinToss`. Mỗi bước mô phỏng của người ném kiểm tra lại hạn, quyền hành động, việc cả hai đứng trên đất, tầm, chỗ trống trên đầu người ném và Energy của người ném; điều kiện nào hỏng thì hủy, không mất phí. Bot không tự đồng ý.

### GameStateSnapshot

Bản tổng hợp chỉ đọc của MOD-04.

| Thành phần | Dữ liệu |
| --- | --- |
| `match` | `MatchState` |
| `turn` | `TurnState` |
| `players` | `PlayerState[]` |
| State theo actor | Các state của từng goblin |
| `environment` | `EnvironmentState` |
| `resolution` | `ResolutionState` |
| Projectile | Danh sách projectile |
| Loot | Danh sách loot |
| Effects | `EffectState[]`: mìn, vùng keo, tường, turret, Vanish và Decoy |
| Terrain | Các terrain revision |
| `result` | `MatchResult?` |

### MatchReadModel

MOD-04 tổng hợp; online do MOD-19 cung cấp bản sao đã lọc. Projection tối thiểu Draft:

```text
MatchId matchId
Revision matchRevision
ServerTick serverTick
bool isReady
MatchState match
TurnState turn
PlayerState[] players
CharacterState[] visibleCharacters
EnergyState[] permittedEnergy
InventoryState? ownInventory
WeaponSelectionState? ownWeaponSelection
ChargeState? ownCharge
AbilityState[] permittedAbilities
WindState wind
ResolutionState resolution
MatchResult? result
```

Readiness chỉ đúng sau baseline/scene/collider cần thiết. Event không thay baseline; dữ liệu thiếu không biến thành số 0. Visibility và chi tiết recipe/weapon/ability projection còn TBD tại Presentation. Không gửi toàn bộ Inventory đối thủ hoặc toàn bộ snapshot mỗi frame.

Với phản hồi trúng Sneak đang Vanish, MOD-19 không chuyển nguyên payload DamageApplied cho đội đối thủ. Chỉ công bố điểm tác động cố định và định danh phản hồi để chống lặp; bỏ actorId/targetId ẩn, Health, số damage và mọi cập nhật vị trí theo thời gian. Đây là ngoại lệ phản hồi có chủ đích của Core Rules 4.5.4, không cho phép gửi state ẩn còn lại. Bản C# hiện tại: `GameStateReader.CanSee(viewer, actor)` chỉ trả false với goblin đối thủ đang Vanish, nên `ReadHudFor` bỏ nó khỏi `visibleCharacters`; `GameStateReader.ProjectEventFor(viewer, event)` bỏ `HealthChanged` của goblin ấy và đổi `DamageApplied` thành `HiddenHit` (`EventId` của damage, `impactPosition`) cho người xem cùng đội với `sourceActorId`, người khác không nhận gì.

DamageApplied mang impactPosition do authority xác định: điểm va chạm cho đòn trực tiếp, điểm nhận tác động cho AoE hoặc tiếp đất. Phát sau khi owner xác nhận trừ máu, không phụ thuộc ProjectileExploded. MOD-19 dùng sourceActorId để xác định đội tấn công và lọc thành phản hồi ! chỉ gồm điểm tác động cố định cùng EventId; không gửi targetId, sourceActorId ẩn, Health hoặc số damage cho đối thủ. Điểm tác động không cập nhật theo di chuyển sau đó; không phát dấu ! cho bắn hụt hoặc damage bằng 0.

## Yêu cầu hành động và phản hồi

### CommandContext

Authority tạo từ phiên đã xác thực, không nhận quyền Client tự khai.

```text
MatchId matchId
PlayerId playerId
EntityId actorId
Revision controlRevision
```

Control revision là phương án Draft để phân biệt lần cấp quyền người/bot. Cách phát/kiểm tra còn cần review; ngữ cảnh không chứa mật khẩu/token.

### Metadata chung của command

```text
MatchId matchId
RequestId requestId
TurnId turnId
EntityId actorId
ActionType type
```

### Command registry

| Payload | Nơi nhận | Field riêng Draft / điều kiện |
| --- | --- | --- |
| JumpCommand | MOD-06 | Không thêm payload; kiểm tra grounded và quyền |
| StartChargeCommand | MOD-09 | ChargeId chargeId, WeaponId weaponId, float aimDegrees, Facing facing; dùng cho vật phẩm Charged và Hold |
| FireCommand | MOD-09 | ChargeId chargeId, WeaponId weaponId, float aimDegrees, Facing facing, float power01; góc/lực Client chỉ là ý định/preview, authority xác minh theo charge; chỉ vật phẩm Charged |
| CancelChargeCommand | MOD-09 | ChargeId chargeId, lý do hủy TBD; chính sách hủy theo [charge lifecycle](gameplay-contracts.md#charge-lifecycle) |
| UseItemCommand | MOD-09 | WeaponId weaponId, float aimDegrees, Facing facing; chỉ vật phẩm Click đang chọn. Authority tự lấy vị trí, kiểm tra tầm góc ngắm; Client không gửi điểm tác dụng |
| CraftCommand | MOD-12 | RecipeId recipeId; không nhận giá do Client khai |
| SelectWeaponCommand | MOD-09 | WeaponId weaponId; đối chiếu Inventory |
| UseAbilityCommand | MOD-13 | AbilityId abilityId; mục tiêu/ngắm và tạo/thu deployment TBD theo kỹ năng |
| EndTurnCommand | MOD-02 | Không thêm payload; chỉ hoàn tất actor yêu cầu |
| CollectLootCommand | MOD-14 | EntityId lootId cho E; nguyên liệu nhặt thụ động do mô phỏng phát hiện |
| GoblinTossCommand | MOD-06 | Không thêm payload. Nếu đang có đề nghị chờ chính goblin gửi thì là đồng ý; nếu không thì là đề nghị ném đồng đội gần nhất trong tầm. Authority tự chọn đồng đội và hướng ném nên không ai đồng ý thay người khác |

### MoveInput

```text
MatchId matchId
EntityId actorId
TurnId turnId
InputSequence inputSequence
float axis
Facing facing
```

Axis hữu hạn trong [-1, 1]. `facing` là phía con trỏ người chơi đang chỉ. Mẫu mới thay mẫu cũ, không nhận CommandResult mỗi tick. Input expiry, nhịp gửi và sequence khi reconnect còn TBD trong Networking.

### ChargeAimInput

```text
MatchId matchId
EntityId actorId
TurnId turnId
ChargeId chargeId
InputSequence inputSequence
float aimDegrees
Facing facing
```

Ý định góc trong miền cấu hình; authority giữ mẫu hợp lệ mới nhất, không nhận power tùy ý để quyết định auto-fire. Thời điểm cutoff, nhịp gửi và độ trễ cần prototype.

### CommandResult

```text
MatchId matchId
EntityId actorId
RequestId requestId
ActionStatus status
ActionError? error
Revision matchRevision
```

Thêm actorId để ghép kết quả rõ ràng theo (match, actor, request). Rejected bắt buộc error; Accepted không có error và chưa có nghĩa impact đã hoàn tất. [Quy tắc retry](interface-contracts.md#idempotency-và-retry) áp dụng cả sau đổi lượt và reconnect.

### ActionError

Unauthorized, InvalidTarget, InvalidArgument, StaleTurn, ActionNotAllowed, InsufficientEnergy, InsufficientMaterials, ItemUnavailable, RecipeUnavailable, AbilityUnavailable, LootUnavailable, RequestConflict.

Lỗi nội bộ/transport tách khỏi ActionError, không giả thành Accepted hoặc thêm lỗi nghiệp vụ tùy ý.

## Kiểu nội bộ và kết quả xử lý

Các kiểu dưới đây là **schema Draft**, chỉ dùng trong authority qua ranh giới module, không phải payload Client có quyền tự tạo. Kiểu mục tiêu/nguồn chi tiết và API prepare/commit vẫn TBD tại chức năng liên quan.

| Kiểu | Thành phần logic Draft |
| --- | --- |
| AuthorityContext | MatchId matchId, OperationId operationId, nguồn Player/AI/System, CommandContext? caller; host tin cậy cấp, cơ chế capability TBD |
| InternalFailure | Mã lỗi kỹ thuật, dữ liệu chẩn đoán không chứa credential; kiểu và recovery TBD |
| OperationResult&lt;T&gt; | Success với T, Rejected với ActionError, hoặc Faulted với InternalFailure; các nhánh loại trừ nhau |
| GameplayCommand | Metadata chung và một payload thuộc Command registry; không chứa quyền do Client tự khai |
| AiProfile | Độ khó Easy/Normal/Hard của bot (AI-001): ThinkMs, sai số góc/lực, phần gió được bù, số phát mỗi lượt, thời gian đi, có chế tạo/chọn vũ khí/tránh bắn đội mình; bot gửi GameplayCommand/MoveInput qua sender của ghế, dispatcher kiểm tra như với người chơi |
| DamageRequest | EntityId targetId, int damage và nguồn đã xác minh; OperationId đi trong AuthorityContext; không nhận trực tiếp từ Client |
| KnockbackRequest | OperationId, EntityId actorId, lực/hướng và đơn vị TBD; nguồn combat hoặc simulation đã xác minh |
| EnergyChange | EntityId actorId, EnergyAmount amount, Spend/Reset và TurnId khi cần; OperationId đi trong AuthorityContext; reset một lần theo TurnId, TurnId cũ hơn bị từ chối |
| InventoryChange | OperationId, actorId, expectedRevision, (MaterialId, int delta)[] materialChanges và WeaponId thêm/bỏ; kiểm tra đủ và duy nhất tại commit |
| ImpactRequest | OperationId, projectileId, mục tiêu, contact/position do physics authority xác nhận |
| ImpactResult | OperationId và tiến độ các tác động đã áp dụng/còn chờ/lỗi; không chạy lại tác động đã xác nhận |
| TerrainCarve | Vector2Data center, float radius tính bằng đơn vị thế giới; chỉ authority tạo cho thay đổi tin cậy |
| TerrainProgress | TerrainId, RequiredRevision, ColliderRevision và Pending/Ready/Faulted; Ready phải khớp collider revision |
| LootClaim | OperationId, actorId, lootId và nguồn Passive/Interact/CrateBreak/Elimination; bằng chứng kiểm tra từ authority |

Dispatcher trả lỗi nghiệp vụ bằng CommandResult.Rejected nằm trong OperationResult.Success; không trả cùng lỗi thêm một nhánh Rejected bên ngoài. Faulted báo lỗi nội bộ. Các service tính năng có thể dùng OperationResult.Rejected trước commit; sau commit phải theo dõi lỗi tác động, không giả thành từ chối ban đầu.

## Event và dữ liệu đồng bộ

Event chỉ phát sau commit tại nơi sở hữu; không phải event nào cũng gửi qua mạng. Envelope Draft gồm MatchId matchId, EventId eventId, Revision matchRevision, loại và payload. Vòng đời/phạm vi EventId còn TBD; consumer đọc state hiện tại khi khởi tạo rồi nối cập nhật không mất khoảng giữa.

### Event registry

| Event | Publisher | Payload Draft | Điều kiện |
| --- | --- | --- | --- |
| MatchStarted | MOD-01 | MatchId matchId | Sau thay đổi được xác nhận |
| MatchEnded | MOD-01 | MatchId matchId, MatchResult result | Sau thay đổi được xác nhận |
| TurnStarted | MOD-02 | TurnId turnId, TeamId teamId, int roundNumber | Sau thay đổi được xác nhận |
| TurnEnded | MOD-02 | TurnId turnId, TeamId teamId | Sau thay đổi được xác nhận |
| PhaseChanged | MOD-02 | TurnId turnId, TeamId teamId, TurnPhase previousPhase, TurnPhase newPhase | Sau thay đổi được xác nhận |
| HealthChanged | MOD-05 | EntityId actorId, int previous, int current | Sau thay đổi được xác nhận |
| EnergyChanged | MOD-07 | EntityId actorId, EnergyAmount previous, EnergyAmount current | Sau thay đổi được xác nhận |
| PlayerEliminated | MOD-05 | EntityId actorId | Tên chỉ goblin bị loại, không phải rời trận; naming cần review |
| HiddenHit | MOD-19 lọc từ DamageApplied | Vector2Data impactPosition | Chỉ gửi cho đội gây đòn khi mục tiêu là goblin họ không được thấy (Vanish); cùng EventId với DamageApplied |
| DamageApplied | MOD-08 sau owner Health xác nhận | EntityId targetId, int appliedDamage, Vector2Data impactPosition, EntityId? sourceActorId | Owner Health là MOD-05/13/15 theo loại mục tiêu; sourceActorId là goblin gây đòn (turret dùng chủ), null cho tác động không thuộc goblin |
| ProjectileSpawned | MOD-09 | EntityId projectileId, EntityId sourceActorId, Vector2Data position | Sau thay đổi được xác nhận |
| BlastFired | MOD-09 | EntityId sourceActorId, WeaponId weaponId, Vector2Data origin, float degrees | Mỗi lần dùng item đẩy hình nón (Air Blaster), dù trúng ai hay không; không tạo projectile. `degrees` là hướng nón trong world |
| ProjectileExploded | MOD-09 | EntityId projectileId, EntityId sourceActorId, Vector2Data position | Chỉ khi nổ thật, một lần/projectile |
| TerrainChanged | MOD-10 | TerrainId terrainId, Revision terrainRevision, TerrainCarve carve | Chỉ phát khi có ô bị xóa; bản sao áp dụng carve trên revision liền trước. Không chứng minh collider sẵn sàng |
| InventoryChanged | MOD-11 | EntityId actorId, Revision revision | State/delta theo revision |
| WeaponCrafted | MOD-12 | EntityId actorId, WeaponId weaponId | Sau giao dịch nguyên vẹn |
| GoblinToss | MOD-06 | EntityId throwerId, EntityId targetId, GoblinTossStage stage (Offered, Thrown, Cancelled) | Gửi cho mọi người; chỉ G của target mới đồng ý |
| AbilityUsed | MOD-13 | EntityId actorId, AbilityId abilityId | Sau các thay đổi liên quan hoàn tất |
| LootCollected | MOD-14 | EntityId actorId, EntityId lootId | Sau cấp Inventory thành công |
| WindChanged | MOD-15 | WindState wind (schema Draft) | Sau thay đổi được xác nhận |
| HazardStarted | MOD-15 | EntityId hazardId, HazardDefinitionId hazardDefinitionId | Sau thay đổi được xác nhận |
| HazardEnded | MOD-15 | EntityId hazardId, HazardDefinitionId hazardDefinitionId | Sau thay đổi được xác nhận |

### StateUpdate

```text
MatchId matchId
ServerTick serverTick
Revision matchRevision
Baseline | Update kind
string baselineId
OperationId? operationId
TBD payload
```

MOD-19 tạo bản đồng bộ. Cách tạo baselineId, chia gói và nhóm revision tài nguyên cần review; operationId là phương án nhận diện các phần của cùng giao dịch, không đủ để tự bảo đảm atomic state trên Client.

### TerrainUpdate

```text
TerrainId terrainId
Revision baseRevision
Revision terrainRevision
TBD terrainData
```

Chỉ áp dụng delta đúng nền; nội dung/encoding và request resync theo [Networking](networking-backend-contracts.md#đồng-bộ-terrain). Client theo dõi collider riêng, không coi baseline từng phần là sẵn sàng.

### BaselineRequest

Payload đồng bộ **Draft**, tách khỏi GameplayCommand:

```text
MatchId matchId
Revision? knownMatchRevision
TerrainId? terrainId
Revision? knownTerrainRevision
TBD reason
```

MOD-17 gửi từ kết nối đã admission; MOD-18/19 xác minh quyền và giới hạn request trước khi gửi lại baseline. Match revision đã lọc có thể nhảy số, không tự tạo yêu cầu resync chỉ vì thiếu một số.
