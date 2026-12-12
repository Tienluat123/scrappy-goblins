# Quy ước trao đổi giữa các module

**DES-002**, phiên bản `0.4.0`, **Draft**, cập nhật 12/12/2026. Luật, Khoa và Khôi review tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9).

## Phạm vi

Quy ước dùng chung cho [schema](shared-data-models.md), [Gameplay](gameplay-contracts.md), [Networking/Backend](networking-backend-contracts.md) và [Presentation](presentation-contracts.md). Luật hành vi theo [Core Rules](https://github.com/Tienluat123/scrappy-goblins/issues/10), giá trị theo [Game Data & Balance](https://github.com/Tienluat123/scrappy-goblins/issues/11); tài liệu này không định nghĩa lại các luồng riêng.

## Command và Result

Command rời rạc mang matchId, actorId, turnId, requestId, type và payload riêng. RequestId tạo một lần cho thao tác; MoveInput/ChargeAimInput là ý định liên tục có sequence, không trả CommandResult mỗi tick. Tên field và kiểu theo schema Draft.

CommandResult ghép đúng (matchId, actorId, requestId), chứa Accepted/Rejected, error và matchRevision. Accepted nghĩa thao tác đã commit, không nghĩa projectile đã nổ. Rejected phải có ActionError và không để lại thay đổi dở dang; lỗi nội bộ hoặc transport tách khỏi lỗi nghiệp vụ.

## Authentication và Authorization

Online: MOD-18 xác minh phiên/admission và roster trước khi tạo CommandContext; UserId/PlayerId/actorId Client khai không chứng minh quyền điều khiển. Gateway offline dùng local authority theo cùng luật, không bắt đăng nhập Nakama. AI chỉ gửi ý định cho actor đã được cấp quyền, không bỏ qua validation hoặc chi phí.

Chỉ module sở hữu được ghi state qua thao tác hợp lệ. Game State tổng hợp dữ liệu chỉ đọc; UI và networking không tính lại damage, chi phí, phần thưởng hoặc kết quả. Admission, bảo vệ credential và backend trust theo [Networking](networking-backend-contracts.md#kết-nối-vào-match-server).

## Validation và Error Handling

Sau xác thực và tra kết quả cũ, yêu cầu mới phải đúng match, actor, lượt/phase, trạng thái sống/chưa hoàn tất, tham số hữu hạn và miền cấu hình. Module tính năng kiểm tra grounded, ownership, target và tài nguyên riêng; phần tranh chấp kiểm tra lại tại commit.

| Nhóm | ActionError Draft |
| --- | --- |
| Không có quyền | Unauthorized |
| Mục tiêu/tham số không hợp lệ | InvalidTarget, InvalidArgument |
| Sai lượt hoặc không được hành động | StaleTurn, ActionNotAllowed |
| Không đủ tài nguyên/quyền sở hữu | InsufficientEnergy, InsufficientMaterials, ItemUnavailable |
| Công thức/kỹ năng không khả dụng | RecipeUnavailable, AbilityUnavailable |
| Nguồn loot hoặc định danh yêu cầu xung đột | LootUnavailable, RequestConflict |

Lỗi sau Accepted không đổi kết quả cũ thành Rejected. Authority theo dõi tác động/lỗi đang chờ trước khi hoàn tất Resolve; không báo thành công, hoàn tài nguyên hoặc chạy lại toàn bộ physics khi chưa biết kết quả. Phương án commit nguyên vẹn tại [Gameplay Contracts](gameplay-contracts.md#giao-dịch-tài-nguyên-và-spawn).

## Idempotency và Retry

Khóa đề xuất là (MatchId, EntityId, RequestId). Sau xác thực người gửi, tra cache **trước** khi kiểm tra lượt/tài nguyên hiện tại. Cùng ID và nội dung trả kết quả cũ, kể cả sau đổi lượt/reconnect; khác nội dung trả RequestConflict. Giữ kết quả suốt match; thời gian giữ sau trận và khôi phục qua server restart còn TBD.

Client chưa biết kết quả giữ Pending và đối chiếu cùng request, không tự hoàn tiền hoặc cấp ID mới cho cùng thao tác. Ghép theo actor để pending của một người không khóa cả đội. Phản hồi retry có thể mang revision cũ, chỉ đối chiếu request, không rollback state.

Một phát bắn còn cần khóa theo ChargeId cho release/timeout, một nguồn loot cần claim/grant identity và một lần bị loại cần identity chuyển đồ. Reliable delivery không thay các khóa chống áp dụng lặp này.

## Giới hạn request và cache

**Profile kỹ thuật Provisional để prototype, cần Khoa/Khôi review; không phải balance gameplay.** Áp dụng tại gateway trước khi cấp phát payload/cache:

| Thành phần | Giới hạn đề xuất |
| --- | --- |
| MatchId | 1–128 ký tự ASCII thuộc `[A-Za-z0-9._:-]`; giá trị phải khớp match đã admission |
| RequestId / TurnId / InputSequence | `uint` theo Shared Data Models; không nhận chuỗi tùy ý hoặc wrap trong match |
| ChargeId / OperationId nhận từ Client | 1–64 ký tự ASCII cùng tập trên; scope và quyền theo actor/turn |
| Command rời rạc | Tối đa 4 KiB payload mã hóa; giới hạn phải kiểm tra trước cấp phát/deserialize không giới hạn |
| Request đang xử lý | Tối đa 32/actor |
| Kết quả cache | Tối đa 4.096/actor/match; gồm kết quả Rejected đã nhận vào dispatcher |
| Request mới rời rạc | 10/giây/actor, burst 20; MoveInput/ChargeAimInput có giới hạn luồng riêng, không vào cache command |

Reserve slot pending và slot kết quả trước dispatch để commit luôn có chỗ lưu kết quả. Cùng key đang xử lý ghép vào Pending, không chạy lại; khác PayloadHash trả RequestConflict. Không ghi cache cho nguồn chưa xác thực hoặc gói chưa qua validation kích thước/định dạng. Dùng PayloadHash có kích thước cố định; không giữ payload tùy ý trong cache. Giữ kết quả đã commit đến hết match, không đẩy bản cũ ra rồi thực thi lại retry. Khi cache đầy, request mới bị chặn trước gameplay với ActionNotAllowed, không thêm entry; retry của key đã có vẫn trả kết quả cũ. Khi hết match phải có cleanup; việc lưu bền/TTL sau trận vẫn TBD trước hỗ trợ server restart.

## State, Revision và Event

Baseline là bản đủ để khởi tạo/resync; delta chỉ áp dụng trên đúng nền. ServerTick là nhịp mô phỏng, matchRevision là phiên bản trạng thái. Dữ liệu cũ/lặp không kéo state lùi. MatchRevision có thể nhảy số vì lọc riêng từng người nhận; không dùng bước nhảy này để phát hiện mất gói. Chỉ chuỗi delta có baseRevision bắt buộc khớp nền; thiếu nền thì lấy baseline thay vì đoán. Terrain có revision và collider progress riêng; khớp revision không tự chứng minh nội dung khớp.

Event báo việc đã xác nhận, có EventId để nhận ra lặp; không thay state và không tự trừ/cấp tài nguyên. Consumer đăng ký/đệm cập nhật, đọc baseline rồi nối các thay đổi để không mất khoảng giữa. HUD mở lại đọc state hiện tại, không chỉ phát lại event cũ.

Những phần tài nguyên của cùng giao dịch phải được nhận diện và công bố nhất quán. MOD-19 lọc dữ liệu theo quyền nhận trước khi gửi; không gửi Inventory đối thủ rồi chỉ ẩn bằng UI. Readiness chỉ có sau scene, baseline và collider cần thiết; load scene không tự cấp quyền hành động.

## Ví dụ trao đổi Fire

Ví dụ logic Draft, không phải wire format. Authority đã nhận StartCharge và đang giữ ChargeState; người chơi thả Space gửi Fire cùng ChargeId. Góc/lực là preview để đối chiếu, authority tính/xác minh theo [charge lifecycle](gameplay-contracts.md#charge-lifecycle).

![Firing Request Sequence: xác thực, kiểm tra, commit phí/spawn rồi trả kết quả và đồng bộ state.](../assets/diagrams/firing-sequence.svg)

```json
{
  "matchId": "match-demo",
  "actorId": 1,
  "turnId": 3,
  "requestId": 17,
  "type": "Fire",
  "payload": {
    "chargeId": "charge-7",
    "weaponId": "weapon-demo",
    "aimDegrees": 45,
    "power01": 0.65
  }
}
```

Authority xác minh rồi commit phí/spawn một lần. Ví dụ phản hồi:

```json
{
  "matchId": "match-demo",
  "actorId": 1,
  "requestId": 17,
  "status": "Accepted",
  "matchRevision": 42
}
```

StateUpdate xác nhận Energy/projectile; CommandResult và state có thể đến khác thứ tự. Thiếu Energy thì trả Rejected với InsufficientEnergy, không spawn hoặc tính phí. Gửi lại release giữ nguyên ID, trả kết quả đã lưu mà không tạo phát thứ hai.

Khi thay contract không tương thích, provider và consumer cùng review, cập nhật schema, registry và ví dụ trước khi merge.
