# Kết quả review kiến trúc và contracts

**DES-002**, bước 3.8, phiên bản `0.1.0`, cập nhật 11/12/2026

**Trạng thái:** Luật xác nhận nhóm đã chốt các hướng xử lý bên dưới. Việc xác nhận này chưa nghiệm thu code hoặc thay các field, chữ ký còn TBD thành định nghĩa hoàn chỉnh.

Tài liệu được review trong [Draft PR #21](https://github.com/Tienluat123/scrappy-goblins/pull/21), theo [báo cáo đợt 1](https://github.com/Tienluat123/scrappy-goblins/issues/9#issuecomment-7622517595). Luật tích hợp, Khoa phụ trách gameplay, Khôi phụ trách networking/backend. Theo dõi tiến độ và deadline tại [DES-002](https://github.com/Tienluat123/scrappy-goblins/issues/9).

## Những phần đã chốt

Giữ 28 module, tên và phân công trong [Architecture](../architecture/architecture.md), quyền ghi state theo [Module Responsibilities](../architecture/module-responsibilities.md), cùng 6 ranh giới assembly và 10 tham chiếu không có vòng trong [Module Dependencies](../architecture/module-dependencies.md).

Online dùng Dedicated Server quyết định gameplay; Offline Practice dùng cùng logic qua local simulation. Game State tổng hợp dữ liệu chỉ đọc, Presentation không sửa gameplay, networking không viết lại luật chơi.

| ID | Hướng xử lý đã chốt | Phụ trách |
| --- | --- | --- |
| R1 | Định nghĩa đủ ID, command, context và kết quả lỗi trước khi tạo interface phụ thuộc; dispatcher không có hai cách trả cùng một lỗi nghiệp vụ | Khoa + Khôi |
| R2 | Ghép kết quả chính xác với match, actor và request; retry giữ định danh và không áp dụng hành động hai lần | Khôi + Khoa |
| R3 | HUD dùng bản đọc bất biến có trạng thái sẵn sàng và phiên bản; event không thay baseline hoặc tạo nguồn state thứ hai | Luật + Khoa + Khôi |
| R4 | Mỗi hành động phối hợp tài nguyên phải cùng thành công hoặc cùng không áp dụng; chỉ phát event xác nhận sau khi các phần liên quan hoàn tất | Khoa + Khôi |
| R5 | Chốt request/result và interface auth, lobby, connection cần dùng; admission phải xác minh quyền trước khi điều khiển | Khôi + Luật |
| R6 | Mỗi lần chuyển Arena chỉ có một bên điều phối load; Offline Practice có đường vào không bắt đăng nhập online | Luật + Khôi + Khoa |

Baseline là **Unity 6000.3.30f1**. Giữ `MoveInput`, `CommandResult` và `EnergyState.actorId: EntityId`.

## Chi tiết cần hoàn thiện trước phần code phụ thuộc

Các điểm dưới đây **Blocking** đối với phần triển khai phụ thuộc.

| Phần còn thiếu | Nơi cập nhật | Phụ trách |
| --- | --- | --- |
| Kiểu ID cuối cùng, field của context/command và các nhánh kết quả/lỗi | [3.4](../contracts/shared-data-models.md), [3.5](../contracts/gameplay-contracts.md) | Khoa + Khôi |
| Chọn thêm actor vào phản hồi hay bảo đảm RequestId đủ duy nhất để tra actor | 3.4, [3.7](../contracts/presentation-contracts.md) | Khôi + Khoa |
| Field bản đọc HUD, readiness/version, event envelope và dữ liệu cấu hình được phép xem | 3.4, 3.7 | Luật + Khoa + Khôi |
| Cách phối hợp commit, xử lý lỗi và phát event giữa các module sở hữu tài nguyên | 3.5 | Khoa + Khôi |
| Request/result, chữ ký dịch vụ và cơ chế bảo vệ/xác minh admission | [3.6](../contracts/networking-backend-contracts.md), 3.7 | Khôi + Luật |
| Chọn driver load Arena và điểm vào offline trong các scene hiện có | 3.7 | Luật + Khôi + Khoa |

Hành vi phase, EndTurn, reset Energy, charge, targeting và Resolve theo [Core Rules](../../specifications/core-gameplay-rules.md); giá trị theo [Game Data & Balance](../../specifications/game-data-balance.md). [Schema hiện hành](../contracts/shared-data-models.md) và [cơ chế commit/charge Draft](../contracts/gameplay-contracts.md) vẫn cần Khoa/Khôi review; R1–R6 không tự phê duyệt các phương án mới. Terrain encoding, tần suất đồng bộ và kiểm tra nội dung chờ prototype.

BE-001 kiểm tra nền Nakama/PostgreSQL cục bộ. Cấp phát trận và lưu kết quả tin cậy cần task triển khai phù hợp được xác định sau, không tự mở rộng điều kiện hoàn thành BE-001.
