# Đồng bộ Gameplay và Terrain (NET-005)

**Issue:** [#84](https://github.com/Tienluat123/scrappy-goblins/issues/84) · **Assembly:** `ScrappyGoblins.Online` (`Assets/_Game/Online/Networking/`)

## Tổng quan

NET-005 đồng bộ state trận đấu, lượt/round/phase, nhân vật, Energy, vũ khí/charge, đạn, gió, kết quả trận và địa hình phá hủy từ Dedicated Server xuống các Client đã admission mà không chạy lại luật gameplay ở Client.

## Các message (`StateSyncCodec`)

| Message | Chiều | Delivery | Mục đích |
| --- | --- | --- | --- |
| `SG.StateBaseline` | S → C | `ReliableFragmentedSequenced` | Baseline đầy đủ theo quyền xem khi vào trận hoặc resync `FullState` |
| `SG.StateDelta` | S → C | `ReliableFragmentedSequenced` | Cập nhật state theo quyền xem kèm danh sách `ConfirmedGameplayEvent` đã commit |
| `SG.MotionSnapshot` | S → C | `Unreliable` | Mẫu vị trí/vận tốc nhân vật và đạn đang bay ở 20 Hz (lọc theo visibility) |
| `SG.TerrainDelta` | S → C | `ReliableFragmentedSequenced` | Phép khoét `TerrainCarve` xác thực theo `BaseRevision` → `TerrainRevision` |
| `SG.TerrainBaseline` | S → C | `ReliableFragmentedSequenced` | Baseline `TerrainMask` nén 2-bit/ô chia chunk kèm checksum FNV-1a |
| `SG.BaselineRequest` | C → S | `ReliableSequenced` | Client yêu cầu resync (`FullState` hoặc `Terrain`), giới hạn tốc độ ở server |

## Hành vi chính

- **Lọc theo người nhận (MOD-19):** `ServerStateSync` đọc `IStateSyncSource.ReadHudFor(actorId)` cho từng Client và lọc `EnergyChangedEvent` lẫn `MovementState` (theo `VisibleCharacters`), không để lộ Energy của đối thủ, vũ khí, charge hoặc vị trí/chuyển động của goblin đang ẩn (Vanish). Energy của đồng đội có trong state để HUD hiển thị; `EnergyChangedEvent` vẫn chỉ gửi cho chủ goblin.
- **Vanish (Core Rules 4.5.4):** `VisibleCharacters` của đội đối thủ không có Sneak đang Vanish, nên baseline, delta, motion snapshot và baseline khi kết nối lại đều không mang Health hay vị trí của nó. Trước khi buffer, mỗi event đi qua `IStateSyncSource.ProjectEventFor(actorId, event)`: `HealthChanged` của goblin bị ẩn bị bỏ, `DamageApplied` vào nó thành `HiddenHit` (chỉ `impactPosition`, cùng `EventId`) cho đội gây đòn, người khác không nhận. Khi Vanish hết, delta kế tiếp có lại `CharacterState` và `MovementState` hiện tại và Client đặt goblin thẳng tới đó, không phát lại gì trong lúc ẩn. Hotseat offline dùng cùng luật qua `ViewerEventSource` cho từng ghế; goblin bị ẩn với ghế đối thủ và hiện mờ với ghế cùng đội.
- **Dung hòa D8 và bước đi 50 Hz:** `EnergyChangedEvent` liên tiếp của cùng actor trong một cửa sổ gửi được gộp thành một event (`earliest.Previous` → `latest.Current` ở `latest.MatchRevision`) và gửi theo `DefaultStateSyncHz` (20 Hz). Các event rời rạc (`TurnStarted`, `DamageApplied`, `ProjectileSpawned`, `ProjectileExploded`, `TerrainChanged`, `MatchEnded`, v.v.) được flush một lần mỗi commit tại `HandleStateChanged`, sau khi mọi `SG.TerrainDelta` trong commit đã gửi đi.
- **Thứ tự tick và không trùng lặp:** `ClientStateReplica` chỉ nhận `MovementState` và cập nhật chuyển động đạn từ baseline/delta khi `serverTick >= _lastMotionTick` để delta đến trễ không ghi đè `SG.MotionSnapshot` mới hơn. Đạn được đối chiếu theo `ProjectileId` và không bị hồi sinh bởi motion snapshot trễ; `ConfirmedGameplayEvent` chống trùng theo `EventId` và `MatchEndedEvent` không phát lại sau khi đã có `Result`.
- **Phát hiện hụt revision terrain và resync:** `ServerStateSync` đẩy `SG.TerrainBaseline` trước `SG.StateBaseline` khi Client vào trận để tránh gửi trùng. `ClientTerrainReplica` áp dụng tuần tự các delta (`BaseRevision == Revision && TerrainRevision == Revision + 1`); khi hụt revision sẽ chuyển sang `TerrainSyncStatus.Resyncing`, giữ bộ đệm delta mới hơn, tạm tắt `ClientStateReplica.IsReady` và gửi `SG.BaselineRequest` (server xếp hàng trả lời nếu vượt rate limit thay vì bỏ rơi). Baseline chia chunk được kiểm tra FNV-1a trước khi thay mask và chạy lại delta đã đệm; tiến độ collider (`Pending`/`Ready`/`Faulted`) theo dõi riêng với revision của mask.
- **Mìn, vùng keo, tường, turret, Vanish và Decoy:** baseline và delta đều mang toàn bộ `EffectState` (danh sách nhỏ, gửi lại nguyên vẹn mỗi lần), kể cả Health của tường/turret/Decoy; mục Vanish không có vị trí; Client vẽ theo danh sách này, không tự tính sẵn sàng, hết hạn hay damage.
- **Kỹ năng của mình:** baseline và delta mang `OwnAbility` (kỹ năng chủ động và số lần còn) của riêng người nhận, không gửi cho Client khác.
- **Phiên bản layout:** mọi payload bắt đầu bằng `StateSyncCodec.WireVersion` (hiện là 16: xúc tu khổng lồ không có Health và cú quét của xúc tu, GP-016; 15 là toàn bộ `EnvironmentState` của màn, gồm Power Ring, các cảnh báo và goblin đang chịu gió, NET-010; 14 là bạch tuộc và xúc tu; 13 là trang bị cosmetic của từng actor trong `StateBaselineMessage`, NET-009; 10 là `GoblinToss`, 11 là `BlastFired`, 12 là boss nhỏ/lớn và đòn đánh boss); đổi layout thì tăng version và Client build cũ bị từ chối thay vì đọc sai giữa trận.
- **Cô lập lỗi sync:** Ngoại lệ trong `HandleEventReceived` / `HandleStateChanged` được bắt và log cảnh báo tại `ServerStateSync`, không làm gián đoạn commit của authority.

## Điểm nối tích hợp

- **Dedicated Server:** `DedicatedServerBootstrap.StateSync` (`ServerStateSyncRouter`, đồng thời trỏ qua `MatchSessionManager.ServerStateSync`) gọi `Tick` trong `FixedUpdate()` và tự bind/unbind cùng NGO server.
- **Online Client:** `MatchSessionManager.OnlineState` (`ClientStateReplica`) và `OnlineStateReceiver` (`ClientStateSyncReceiver`) được khởi tạo khi nhận seat assignment và hủy khi dừng/lỗi phiên.
- **Tích hợp tiếp theo (INT-001, [#88](https://github.com/Tienluat123/scrappy-goblins/issues/88)):** Triển khai `IStateSyncSource` phía authority, gọi `AttachSource(...)` trên `ServerStateSyncRouter`, và truyền `MatchSessionManager.OnlineState` vào `MatchComposition.CreateOnlineClient(...)`.
