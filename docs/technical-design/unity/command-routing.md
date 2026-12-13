# Command Routing (NET-004)

Tài liệu mô tả đường đi của yêu cầu người chơi từ Client tới gameplay authority cho [NET-004](https://github.com/Tienluat123/scrappy-goblins/issues/83), cài đặt tại `Assets/_Game/Online/Networking/`. Luật chung về ownership, idempotency và giới hạn request theo [Interface Contracts](../contracts/interface-contracts.md); danh sách message theo [Networking Contracts](../contracts/networking-backend-contracts.md#message-gameplay). Networking chỉ kiểm tra người gửi, request trùng và giới hạn kỹ thuật; luật gameplay, lượt và tài nguyên vẫn do `IActionDispatcher` của Core quyết định.

## Thành phần

| Thành phần | Chạy ở | Vai trò |
| --- | --- | --- |
| `CommandGateway` | Dedicated Server và Offline | Kiểm tra quyền, tra cache, áp giới hạn rồi gọi `IActionDispatcher` |
| `ServerCommandRouter` | Dedicated Server | Nhận named message, tạo `CommandContext` từ ghế đã admission và gửi kết quả về đúng Client |
| `NetworkActionRequestSender` | Online Client | Cài `IActionRequestSender`, gửi command/input lên server và phát `ResultReceived` |
| `LocalActionRequestSender` | Offline Practice, Tutorial | Cài `IActionRequestSender`, gọi cùng `CommandGateway` ngay trong tiến trình |
| `CommandCodec` | Cả hai phía | Mã hóa command, input và phản hồi; kiểm tra kích thước, version và định dạng ID |

Offline và Online dùng chung `GameplayCommand`, `MoveInput`, `ChargeAimInput` và `CommandResult` trong `ScrappyGoblins.Shared`, nên UI/Presentation chỉ làm việc với `IActionRequestSender` và không biết phiên đang chạy ở đâu.

## Thứ tự kiểm tra

`CommandGateway.Route` xử lý mỗi command theo đúng thứ tự contract yêu cầu: xác thực người gửi trước, tra kết quả cũ trước khi kiểm tra lượt hoặc tài nguyên, rồi mới áp giới hạn cho request mới.

| Bước | Điều kiện | Kết quả khi không đạt |
| --- | --- | --- |
| 1. Người gửi | `MatchId` của caller và command khớp trận; `ActorId` của command bằng actor caller đang điều khiển | `Rejected` / `Unauthorized`, không vào cache |
| 2. Control revision | `ControlRevision` của caller không thấp hơn revision mới nhất gateway đã thấy cho actor | `Rejected` / `Unauthorized`, không vào cache |
| 3. Cache | Đã có kết quả cho `(ActorId, RequestId)` | Cùng nội dung: trả kết quả cũ; khác nội dung: `Rejected` / `RequestConflict` |
| 4. Đang xử lý | Cùng `RequestId` đang được dispatch | Fault `request-pending`, không dispatch lần hai |
| 5. Giới hạn | Cache của actor chưa đủ 4.096 kết quả; còn token (10 request/giây, burst 20) | `Rejected` / `ActionNotAllowed`, không vào cache |
| 6. Dispatch | `IActionDispatcher.Dispatch` trả kết quả cho đúng request | Lưu kết quả vào cache rồi trả về |

Kết quả do gateway từ chối ở bước 1, 2 và 5 mang `MatchRevision = 0` vì request chưa chạm vào state trận. Kết quả `Rejected` do dispatcher trả về, ví dụ `StaleTurn` hay `InsufficientEnergy`, vẫn được lưu để lần gửi lại không chạy luật lần nữa. Lỗi nội bộ (dispatcher `Faulted`, ném exception hoặc trả kết quả của request khác) không được lưu, nên Client có thể gửi lại cùng `RequestId`.

PayloadHash là SHA-256 của bản mã hóa command, nên hai command cùng `RequestId` chỉ được coi là một khi mọi field đều giống nhau. Cache giữ suốt trận và không xóa khi Client rời ghế; khóa theo actor nên retry sau khi đổi lượt vẫn nhận kết quả cũ.

## Input liên tục

`MoveInput` và `ChargeAimInput` không vào cache và không trả `CommandResult`. Gateway kiểm tra người gửi như command, rồi chỉ chuyển mẫu mới hơn mẫu trước: lượt mới hoặc charge mới bắt đầu lại sequence, còn trong cùng lượt/charge thì `InputSequence` phải tăng. Mẫu cũ hoặc lặp bị bỏ qua. Client gửi input bằng `UnreliableSequenced`, command bằng `ReliableSequenced`.

Khi một ghế được giải phóng, `ServerCommandRouter` gọi `CommandGateway.ReleaseActor`, gateway gọi `IActionDispatcher.StopMoveInput` để goblin không tiếp tục chạy vì mất gói dừng, đồng thời đặt lại sequence input cho người điều khiển kế tiếp.

## Message trên NGO

| Named message | Chiều | Delivery | Nội dung |
| --- | --- | --- | --- |
| `SG.Command` | C → S | `ReliableSequenced` | `Jump`, `EndTurn`, `SelectWeapon`, `StartCharge`, `Fire`, `CancelCharge` |
| `SG.Input` | C → S | `UnreliableSequenced` | `MoveInput`, `ChargeAimInput` |
| `SG.CommandResult` | S → C | `ReliableSequenced` | `CommandResult` hoặc `CommandFault` cho người gửi |

Mỗi payload bắt đầu bằng `CommandCodec.WireVersion`; đổi layout thì tăng version. Server bỏ message lớn hơn 4 KiB trước khi cấp phát mảng, bỏ message từ kết nối chưa có ghế và kiểm tra `ChargeId`/`WeaponId` là 1–64 ký tự `[A-Za-z0-9._:-]`. Nếu đọc được header nhưng payload sai, server trả `Rejected` / `InvalidArgument` theo `RequestId` để Client không chờ mãi; nếu không đọc được header thì chỉ ghi log `[NET-004][WARN]`.

`CommandFault` báo request chưa được xử lý, không phải bị từ chối. `NetworkActionRequestSender.FaultReceived` phát mã lỗi, ví dụ `authority-unavailable` khi trận chưa gắn dispatcher; Client giữ request ở trạng thái chờ và gửi lại cùng `RequestId`.

## Gắn gameplay authority

Trên Dedicated Server, `DedicatedServerBootstrap.Commands` (hoặc `MatchSessionManager.ServerCommands`) nhận dispatcher qua `AttachDispatcher(IActionDispatcher)`. Trước khi gắn, mọi command nhận fault `authority-unavailable` và input bị bỏ qua. Việc gắn thuộc phần ghép `MatchComposition` khi phiên `Running`, hiện chưa chốt owner (xem [Match Session](match-session.md#phạm-vi-chưa-làm)).

Trên Online Client, `MatchSessionManager.OnlineActions` có giá trị khi phiên nhận được ghế và bị hủy khi phiên dừng hoặc lỗi; truyền nó vào `MatchComposition.CreateOnlineClient`. Offline dùng `MatchComposition.CreateOffline`, nơi `LocalActionRequestSender` tự tạo `CommandGateway` cho caller đã admission.

## Giới hạn bản First Playable

| Nội dung | Hiện trạng | Task phụ trách |
| --- | --- | --- |
| `DigCommand` | Shared chưa có payload nên codec từ chối `ActionType.Dig` | GP-003 chốt payload, rồi thêm vào codec |
| Giới hạn 32 request đang xử lý/actor | Dispatch chạy đồng bộ trên main thread nên chỉ chặn request trùng đang chạy | Xem lại nếu dispatcher chuyển sang bất đồng bộ |
| Giới hạn tần suất input liên tục | Chưa áp dụng, contract còn TBD | NET-005 hoặc TEST-001 khi đo tải |
| Cache sau reconnect | Khóa `(ActorId, RequestId)` giữ suốt trận; Client vào lại ghế phải tiếp tục `RequestId`, không bắt đầu lại từ 1 | NET-008 (#41) |
| Lưu cache khi server khởi động lại | Cache chỉ nằm trong bộ nhớ | Chưa có task |
