# Dữ liệu dùng chung giữa các module

**DES-002**, bước 3.4, phiên bản `0.1.0`, trạng thái **Draft**

Luật soạn, Khoa và Khôi cùng review

Cập nhật ngày 11/12/2026 tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9)

## Phạm vi và cách đọc

Khoa thay đổi Energy khi goblin bắn, Khôi chuyển trạng thái đã xác nhận về Client và Luật hiển thị trên HUD. Cả ba dùng cùng định nghĩa `EnergyState`, nhưng chỉ Energy System được sửa dữ liệu gốc. Tài liệu này đề xuất các field cần trao đổi, còn trình tự gọi và xử lý lỗi theo [Interface Contracts](interface-contracts.md).

Mọi kiểu dữ liệu dưới đây là đề xuất để review, chưa phải class C# hoặc định dạng gói mạng. Quyền ghi giữ theo [Module Responsibilities](module-responsibilities.md), hướng tham chiếu giữ theo [Module Dependencies](module-dependencies.md). Shared chỉ chứa định nghĩa thật sự đi qua ranh giới module, không gom mọi class cấu hình hay state nội bộ vào đây.

Online dùng state chính thức trên Dedicated Server, Offline Practice dùng cùng luật ở mô phỏng cục bộ. Client chỉ giữ bản sao được phép nhận, còn Game State tổng hợp bản đọc và không trở thành nguồn dữ liệu có thể sửa độc lập.

## Định danh, kiểu cơ bản và enums

`UserId` xác định tài khoản, `PlayerId` xác định người tham gia trận, còn `EntityId` xác định một đối tượng đang tồn tại như goblin hoặc projectile. `CharacterId` và `WeaponId` chỉ loại cấu hình, không xác định một đối tượng runtime cụ thể.

| Kiểu đề xuất | Dữ liệu và quy tắc |
| --- | --- |
| `MatchId`, `RequestId`, `TurnId`: `string` | Mã trận, yêu cầu và lượt, không rỗng; giữ dạng string để khớp ví dụ DES-002, kiểu cuối cùng chờ review |
| `UserId`: `string` | ID từ Nakama được backend xác thực; có thể không có với người chơi offline hoặc AI |
| `PlayerId`: `int` | Duy nhất trong match, miền giá trị và ánh xạ vào roster còn TBD |
| `EntityId`: `ulong` | Duy nhất trong match, không tái sử dụng khi còn có thể nhận yêu cầu/event cũ; `actorId`, `projectileId`, `lootId`, `hazardId` dùng kiểu này |
| `CharacterId`, `WeaponId`, `ProjectileDefinitionId`, `ItemId`, `RecipeId`, `AbilityId`, `ArenaId`, `LootDefinitionId`, `HazardDefinitionId`: `string` | Khóa cấu hình không rỗng, phải tồn tại trong danh mục tương ứng |
| `TerrainId`: `string` | Định danh phần địa hình trong match, cách chia phần/chunk còn TBD |
| `Revision`, `ServerTick`, `InputSequence`: `ulong` | Phiên bản dữ liệu, nhịp mô phỏng và thứ tự mẫu input; không giảm trong phạm vi đang theo dõi, reset/reconnect còn TBD |
| `Vector2Data`: `x: float`, `y: float` | Hai số hữu hạn; vị trí dùng Unity world units, vận tốc dùng world units/s, hướng và lực có đơn vị riêng theo field |
| `EventId`: `string` | Mã thông báo để nhận ra bản gửi lại, phạm vi duy nhất và thời gian giữ còn TBD |

ID gameplay được Online ánh xạ sang kết nối NGO và tài khoản Nakama, không lấy Client ID hoặc NetworkObject ID làm quyền điều khiển. Server xác minh người gửi với roster và goblin trước khi xử lý `actorId`; Client tự khai PlayerId/UserId không chứng minh quyền hạn. ID dạng chữ trong JSON hiện tại chỉ minh họa, chưa biểu diễn cách mã hóa `EntityId` đề xuất.

| Enum | Giá trị đề xuất hoặc phần chờ chốt |
| --- | --- |
| `GameMode` | `Online`, `OfflinePractice` |
| `MatchFormat` | `OneVsOne`, `TwoVsTwo` |
| `TeamId` | `None`, `TeamA`, `TeamB`; `None` không phải đội đang được hành động |
| `MatchStatus` | `Waiting`, `Running`, `Finished`; vòng đời chi tiết chờ DES-003 |
| `CharacterStatus` | `Alive`, `Eliminated`; điều kiện chuyển trạng thái chờ DES-003 |
| `ActionStatus` | `Accepted`, `Rejected`; chưa biểu thị hành động đã hoàn tất |
| `ActionType` | `Jump`, `Fire`, `Dig`, `Craft`, `SelectWeapon`, `UseAbility`, `EndTurn`; `MoveInput` là luồng input liên tục riêng |
| `TurnPhase`, `MatchOutcome` | Tập giá trị và điều kiện chuyển còn TBD theo DES-003, phải bao quát Resolve và kết quả thắng/thua/hòa |

Không dùng string tùy ý cho trạng thái có tập giá trị cố định. Tên phase trong bản đề xuất 3.4 chưa thay thế luật lượt đã chốt hoặc tự bổ sung giai đoạn Planning.

## Cấu hình và runtime state

Cấu hình mô tả vũ khí gây bao nhiêu damage, còn runtime state ghi Energy hiện tại hoặc viên đạn đang ở đâu. ScriptableObject dùng để chỉnh cấu hình trong Inspector, không lưu Health, Energy hay Inventory đang thay đổi của nhiều goblin vào cùng asset.

### Dữ liệu cấu hình cần trao đổi

Các nhóm dưới đây là phần dữ liệu dự kiến cần đọc qua contract. Asset và định nghĩa riêng vẫn thuộc tính năng sở hữu, chỉ đưa phần cần chia sẻ sang Shared. Trường chưa có luật chính thức tiếp tục TBD; số balance cụ thể thuộc DES-004.

| Model và nơi sở hữu | Field đề xuất |
| --- | --- |
| `MatchConfig`, MOD-01/02 | `format: MatchFormat`, thời gian thao tác và giới hạn Resolve theo `int` mili giây; số round, điều kiện giới hạn và giá trị còn TBD |
| `CharacterDefinition`, MOD-05 | `characterId: CharacterId`, `maxHealth: int`, `abilityId: AbilityId?`; movement stats do MOD-06 cung cấp qua cấu hình riêng |
| `EnergyConfig`, MOD-07 | `maxEnergy: int`, `actionCosts: (ActionType, int)[]`; cách tính di chuyển, phục hồi và chi phí theo vũ khí/kỹ năng cần thống nhất, không giữ hai nguồn chi phí |
| `WeaponDefinition`, MOD-09 | `weaponId: WeaponId`, `projectileDefinitionId: ProjectileDefinitionId`, `energyCost: int`, `aimRangeDegrees: (float, float)`, `shotPowerRange: (float, float)`, `baseDamage: int`, `blastRadius: float` theo world units |
| `ProjectileDefinition`, MOD-09 | `projectileDefinitionId: ProjectileDefinitionId`, `gravityScale: float`, `lifetimeMs: int`, `behaviorId: string`; hành vi và miền giá trị cụ thể còn TBD |
| `RecipeDefinition`, MOD-12 | `recipeId: RecipeId`, `scrapCost: int`, `ingredients: ItemStack[]`, sản phẩm dạng `WeaponId` hoặc `ItemId` và số lượng `int`; quy tắc mở công thức còn TBD |
| `AbilityDefinition`, MOD-13 | `abilityId: AbilityId`, `energyCost: int`, `effectId: string`; kiểu mục tiêu và giới hạn dùng theo DES-003/004 |
| `ArenaDefinition`, nội dung arena và Terrain | `arenaId: ArenaId`, `bounds: (Vector2Data min, Vector2Data max)`, `spawnPositions: (TeamId, Vector2Data)[]`; luật ra ngoài bản đồ còn TBD |
| `LootDefinition`, MOD-14 | `lootDefinitionId: LootDefinitionId`, `scrapAmount: int`, phần thưởng vật phẩm/vũ khí và số lượng `int`; cách chọn phần thưởng còn TBD |
| `EnvironmentConfig`, MOD-15 | Thông số gió và danh sách sự kiện tham chiếu `HazardDefinitionId`; field, đơn vị gió và lịch kích hoạt còn TBD |

`?` nghĩa là có thể không có, `[]` nghĩa là danh sách; cách biểu diễn trong C# hoặc qua mạng sẽ chốt sau. Health tối đa phải dương, chi phí và số lượng không âm, số thực phải hữu hạn và khoảng min không lớn hơn max. Các điều kiện này là đề xuất validation, giới hạn trên và giá trị mặc định chờ DES-003/004. Chưa chốt phân loại vũ khí hoặc giới hạn số lần dùng nên không thêm `WeaponCategory`, `MaxUses` hay cơ chế nạp đạn như yêu cầu chính thức.

### Trạng thái trong trận

Mỗi model được nhận diện trong `MatchId`. Trong bảng, `actorId` luôn là EntityId của goblin; dữ liệu theo actor không dùng PlayerId thay thế vì danh tính người chơi và đối tượng được điều khiển là hai việc khác nhau.

| Model, nơi có quyền ghi | Field đề xuất và nơi đọc |
| --- | --- |
| `MatchState`, MOD-01 | `matchId: MatchId`, `mode: GameMode`, `format: MatchFormat`, `arenaId: ArenaId`, `status: MatchStatus`; Core, đồng bộ và UI đọc |
| `PlayerState`, roster của MOD-01 | `playerId: PlayerId`, `userId: UserId?`, `teamId: TeamId`, `actorIds: EntityId[]`; xác thực, gameplay và UI đọc, số actor được điều khiển theo luật |
| `TurnState`, MOD-02 | `turnId: TurnId`, `roundNumber: int`, `activeTeam: TeamId`, `phase: TurnPhase`, `remainingTimeMs: int`; gameplay, AI, đồng bộ và HUD đọc |
| `CharacterState`, MOD-05 | `actorId: EntityId`, `characterId: CharacterId`, `currentHealth: int`, `maxHealth: int`, `status: CharacterStatus`; Combat, Match và Presentation đọc |
| `MovementState`, MOD-06 | `actorId: EntityId`, `position: Vector2Data`, `velocity: Vector2Data`, `isGrounded: bool`, hướng nhìn có kiểu còn TBD; vật lý, Resolution, đồng bộ và Presentation đọc |
| `EnergyState`, MOD-07 | `actorId: EntityId`, `currentEnergy: int`, `maxEnergy: int`; bên kiểm tra chi phí, AI, đồng bộ và HUD đọc |
| `InventoryState`, MOD-11 | `actorId: EntityId`, `revision: Revision`, `scrapCount: int`, `items: ItemStack[]`, `weapons: WeaponState[]`; Crafting, Weapon, Loot và UI được phép đọc |
| `ItemStack`, dữ liệu con của Inventory hoặc cấu hình | `itemId: ItemId`, `quantity: int`; cấu hình phần thưởng/công thức dùng giá trị riêng, không tham chiếu kho có thể sửa |
| `WeaponState`, dữ liệu con của Inventory | `weaponId: WeaponId`, `quantity: int`; cách nhận diện nhiều bản sao, vũ khí dùng vô hạn/hữu hạn và field tương ứng còn TBD |
| `WeaponSelectionState`, MOD-09 | `actorId: EntityId`, `selectedWeaponId: WeaponId?`, `aimDegrees: float`, trạng thái tích lực được xác nhận có field còn TBD; không sở hữu danh sách vũ khí trong Inventory |
| `ProjectileState`, MOD-09 | `projectileId: EntityId`, `sourceActorId: EntityId`, `weaponId: WeaponId`, `projectileDefinitionId: ProjectileDefinitionId`, `position: Vector2Data`, `velocity: Vector2Data`, trạng thái vòng đời còn TBD; Combat, Resolution và đồng bộ đọc |
| `TerrainState`, MOD-10 | `terrainId: TerrainId`, `revision: Revision`; mask/collider do Terrain giữ, dữ liệu truyền đầy đủ hay delta cần prototype và contract 3.6 |
| `AbilityState`, MOD-13 | `actorId: EntityId`, `abilityId: AbilityId`, trạng thái hoặc số lần dùng có kiểu còn TBD theo luật; gameplay và UI đọc |
| `LootState`, MOD-14 | `lootId: EntityId`, `lootDefinitionId: LootDefinitionId`, `position: Vector2Data`, `available: bool`, trạng thái crate/chest và đã phát loot còn TBD; Inventory không tự đổi trạng thái này |
| `HazardState`, MOD-15 | `hazardId: EntityId`, `hazardDefinitionId: HazardDefinitionId`, vị trí nếu có và trạng thái vòng đời còn TBD; hiệu ứng chạm vẫn do module sở hữu áp dụng |
| `EnvironmentState`, MOD-15 | Dữ liệu gió có kiểu/đơn vị còn TBD, `activeHazards: HazardState[]`; Weapon, Resolution, đồng bộ và HUD đọc |
| `ResolutionState`, MOD-03 | `turnId: TurnId`, `pendingProjectiles: EntityId[]`, `movementSettled: bool`, `terrainReady: bool`; Turn & Round đọc, tiêu chí ổn định/timeout theo DES-003 |
| `MatchResult`, MOD-01 | `matchId: MatchId`, `outcome: MatchOutcome`, `winnerTeamId: TeamId?`, người tham gia và lý do có kiểu còn TBD; UI và Persistent Data nhận từ nguồn server tin cậy |

Đề xuất Health và Energy nằm trong khoảng 0 đến mức tối đa, Scrap và số lượng không âm, round đang chạy từ 1 và thời gian còn lại không âm. Ý nghĩa overkill, vượt Energy tối đa, giới hạn Inventory và thời điểm loại goblin cần DES-003 chốt trước implementation.

Trong 2v2, hai đồng đội đang có lượt dùng chung TurnState và timer nhưng mỗi goblin có Energy, Inventory và WeaponSelectionState riêng. Mỗi projectile giữ nguồn bắn và cấu hình của lần tạo đó, đổi vũ khí không ghi đè viên đạn đã tồn tại. Chọn nhiều loại đạn cho cùng một vũ khí còn TBD.

`GameStateSnapshot` là bản tổng hợp chỉ đọc của MOD-04, gồm `match: MatchState`, `turn: TurnState`, `players: PlayerState[]`, các state theo actor, `environment: EnvironmentState`, `resolution: ResolutionState`, danh sách projectile, loot, terrain revision và `result: MatchResult?`. `MatchReadModel` là phần dữ liệu cần cho UI lấy từ bản tổng hợp này. Không tạo kho Health/Energy thứ hai, không mặc định gửi toàn bộ snapshot mỗi frame hoặc công khai Inventory đối thủ; MOD-19 lọc dữ liệu theo quyền nhận và gắn revision/tick khi đồng bộ.

## Yêu cầu hành động và phản hồi

Giữ tên `requestId`, `CommandResult` và bộ lỗi đã có trong DES-002 để tránh thêm một bộ `CommandId`/`ActionResult` trùng nghĩa. `CommandContext` do nơi có quyền xử lý tạo từ phiên đã xác thực, gồm `matchId`, `playerId`, `actorId` và quyền thao tác; không nhận quyền hạn do Client tự khai.

Command rời rạc có `matchId: MatchId`, `requestId: RequestId`, `turnId: TurnId`, `actorId: EntityId`, `type: ActionType` và payload dưới đây. Tên command dùng để mô tả logic, chưa chốt tên API hoặc RPC.

| Command và nơi nhận | Payload ngoài metadata chung |
| --- | --- |
| `JumpCommand`, MOD-06 | Không cần thêm payload ở mức hiện tại |
| `FireCommand`, MOD-09 | `weaponId: WeaponId`, `aimDegrees: float`, `power01: float` |
| `DigCommand`, MOD-10 qua điều phối gameplay | Hướng hoặc điểm đào và kiểu mục tiêu còn TBD |
| `CraftCommand`, MOD-12 | `recipeId: RecipeId` |
| `SelectWeaponCommand`, MOD-09 | `weaponId: WeaponId`, phải đối chiếu Inventory |
| `UseAbilityCommand`, MOD-13 | `abilityId: AbilityId`, mục tiêu/ngắm theo contract từng kỹ năng, còn TBD |
| `EndTurnCommand`, MOD-02 | Ý nghĩa kết thúc cá nhân hay kết thúc lượt đội khi hai đồng đội cùng hành động còn TBD |
| `CollectLootCommand`, MOD-14 | `lootId: EntityId`, chỉ nếu luật chọn tương tác chủ động; nhặt tự động có thể do mô phỏng phát hiện, còn TBD |

`MoveInput` do MOD-06 nhận riêng với `matchId`, `actorId`, `turnId`, `inputSequence: InputSequence` và `axis: float` trong [-1, 1]. Mẫu này biểu diễn ý định di chuyển liên tục, không dùng cơ chế trả kết quả cho mỗi bước như FireCommand. Thời hạn input, nhịp gửi, dừng khi mất kết nối hoặc đổi phase và sequence khi reconnect cần chốt ở 3.5/3.6.

Góc dùng độ, `power01` hữu hạn trong [0, 1], nhưng góc cho phép và cách xác minh thời gian giữ Space còn TBD. Client không gửi damage, Energy sau khi bắn hay vị trí nổ tự tính. Impact và yêu cầu thay đổi gameplay do mô phỏng tạo; điểm va chạm, mục tiêu và projectile nguồn đi qua contract nội bộ, không thành quyền gây sát thương của Client.

`CommandResult` do nơi xử lý trả về có `matchId: MatchId`, `requestId: RequestId`, `status: ActionStatus`, `error: ActionError?`, `matchRevision: Revision`. `error` bắt buộc với Rejected, không có với Accepted như [ví dụ JSON hiện tại](interface-contracts.md#server-kiểm-tra-và-trả-kết-quả). Accepted chỉ xác nhận đã áp dụng thao tác được chấp nhận, viên đạn có thể còn đang bay.

`ActionError` giữ 12 giá trị đã đề xuất: `Unauthorized`, `InvalidTarget`, `InvalidArgument`, `StaleTurn`, `ActionNotAllowed`, `InsufficientEnergy`, `InsufficientMaterials`, `ItemUnavailable`, `RecipeUnavailable`, `AbilityUnavailable`, `LootUnavailable`, `RequestConflict`. Ý nghĩa từng nhóm lỗi, retry theo `(MatchId, EntityId, RequestId)` và thứ tự xác thực/tra kết quả cũ giữ trong DES-002. Trả lại kết quả không tạo thêm đạn, trừ chi phí lần nữa hoặc ghi đè state mới bằng revision cũ.

## Event và dữ liệu đồng bộ

Event chỉ phát sau khi nơi sở hữu đã áp dụng thay đổi. Đề xuất thông báo đi qua ranh giới có `matchId: MatchId`, `eventId: EventId`, loại event và payload; MOD-19 gắn phiên bản đồng bộ phù hợp nếu cần. Event nội bộ không bắt buộc gửi qua mạng, HUD mới mở vẫn phải đọc state hiện tại trước khi theo dõi thông báo.

| Event và bên phát | Payload chính đề xuất |
| --- | --- |
| `MatchStarted`, `MatchEnded`, MOD-01 | `matchId`; khi kết thúc kèm `result: MatchResult` |
| `TurnStarted`, `TurnEnded`, `PhaseChanged`, MOD-02 | `turnId`, `teamId`; bắt đầu kèm `roundNumber`, đổi phase kèm `previousPhase`, `newPhase: TurnPhase` |
| `HealthChanged`, MOD-05; `EnergyChanged`, MOD-07 | `actorId: EntityId`, `previous: int`, `current: int` |
| `PlayerEliminated`, MOD-05 | `actorId: EntityId`; tên event cần review để phân biệt goblin bị loại với người chơi rời trận |
| `DamageApplied`, MOD-08 sau xác nhận của MOD-05 | `targetId: EntityId`, `appliedDamage: int`, nguồn gây damage có kiểu còn TBD; không phát trước khi cập nhật Health |
| `ProjectileSpawned`, `ProjectileExploded`, MOD-09 | `projectileId`, `sourceActorId: EntityId`, `position: Vector2Data`; nổ một lần theo quy tắc đạn |
| `TerrainChanged`, MOD-10 | `terrainId: TerrainId`, `revision: Revision` |
| `InventoryChanged`, MOD-11 | `actorId: EntityId`, `revision: Revision`; state/delta lấy theo contract đồng bộ |
| `WeaponCrafted`, MOD-12; `AbilityUsed`, MOD-13 | `actorId: EntityId`, `weaponId: WeaponId` hoặc `abilityId: AbilityId`, sau khi toàn bộ thay đổi liên quan thành công |
| `LootCollected`, MOD-14 | `actorId: EntityId`, `lootId: EntityId`, sau khi cấp Inventory thành công |
| `WindChanged`, `HazardStarted`, `HazardEnded`, MOD-15 | Dữ liệu gió hoặc `hazardId: EntityId`, `hazardDefinitionId: HazardDefinitionId`; chi tiết gió còn TBD |

`StateUpdate` do MOD-19 tạo với `matchId`, `serverTick: ServerTick`, `matchRevision: Revision`, loại baseline/update và payload có schema còn TBD. `TerrainUpdate` có thêm `terrainId`, `baseRevision`, `terrainRevision` và dữ liệu địa hình còn TBD. Baseline là bản đầy đủ để bắt đầu hoặc khôi phục, dữ liệu thay đổi chỉ được áp dụng khi đúng nền phiên bản. Phải nhận diện các thay đổi tài nguyên thuộc cùng một hành động để không hiển thị kết quả craft/loot chỉ hoàn tất một phần.

Online chuyển các định nghĩa này sang kiểu dữ liệu truyền qua mạng, không đưa NGO, Nakama, GameObject, component Presentation hoặc implementation gameplay vào Shared. Dữ liệu phiên đăng nhập, cấp phát server và profile chi tiết sẽ thiết kế ở 3.6 theo ranh giới backend, không sao chép kiểu SDK hoặc thông tin xác thực vào state gameplay.

## Phần cần nhóm chốt

| Nội dung | Người phối hợp và nơi chốt |
| --- | --- |
| Kiểu ID cuối cùng, null/optional, miền giá trị, đơn vị gió/lực và kiểu mục tiêu | Khoa + Khôi, Luật review nhu cầu hiển thị ở 3.5–3.7 |
| Phase, giới hạn trận, Resolve, reset Energy, EndTurn 2v2 và kết quả | Luật + Khoa theo DES-003, không tự lấy enum từ proposal làm luật chính thức |
| Nhiều bản sao vũ khí, số lần dùng, chọn loại đạn và giới hạn kho | Khoa + Luật theo DES-003/004, Khôi review đồng bộ |
| Ordering cùng nhịp, input liên tục, retry/reconnect, vòng đời revision/event và tính nhất quán tài nguyên | Khoa + Khôi ở 3.5/3.6 |
| Quyền xem từng phần snapshot, terrain baseline/delta và giới hạn gói | Khôi + Khoa ở 3.6 và prototype |
| Read model/event tối thiểu cho HUD, lỗi và hiệu ứng | Luật phối hợp Khoa + Khôi ở 3.7 |

Bản 3.4 này đủ làm đầu vào review và tiếp tục 3.5–3.7, chưa nghiệm thu DES-002. Chưa tạo C#, interface, RPC, `.asmdef` hoặc thư mục Shared, chưa chốt tần suất và định dạng serialization hay số balance. Sau khi nhóm chốt 3.8 mới triển khai cấu trúc code phù hợp.
