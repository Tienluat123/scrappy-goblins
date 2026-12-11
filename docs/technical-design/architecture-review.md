# Kết quả review kiến trúc và contracts

**DES-002**, bước 3.8, phiên bản `0.1.0`, cập nhật 11/12/2026

**Trạng thái:** Luật xác nhận nhóm đã chốt các hướng xử lý bên dưới. Việc xác nhận này chưa nghiệm thu code hoặc thay các field, chữ ký còn TBD thành định nghĩa hoàn chỉnh.

Tài liệu được review trong [Draft PR #21](https://github.com/Tienluat123/scrappy-goblins/pull/21), theo [báo cáo đợt 1](https://github.com/Tienluat123/scrappy-goblins/issues/9#issuecomment-7622517595). Luật tích hợp, Khoa phụ trách gameplay, Khôi phụ trách networking/backend; deadline DES-002 giữ ngày **12/12/2026**.

## Những phần đã chốt

Giữ 28 module, tên và phân công trong [Architecture](architecture.md), quyền ghi state theo [Module Responsibilities](module-responsibilities.md), cùng 6 ranh giới assembly và 10 tham chiếu không có vòng trong [Module Dependencies](module-dependencies.md).

Online dùng Dedicated Server quyết định gameplay; Offline Practice dùng cùng logic qua local simulation. Game State tổng hợp dữ liệu chỉ đọc, Presentation không sửa gameplay, networking không viết lại luật chơi.

| ID | Hướng xử lý đã chốt | Phụ trách |
| --- | --- | --- |
| R1 | Định nghĩa đủ ID, command, context và kết quả lỗi trước khi tạo interface phụ thuộc; dispatcher không có hai cách trả cùng một lỗi nghiệp vụ | Khoa + Khôi |
| R2 | Ghép kết quả chính xác với match, actor và request; retry giữ định danh và không áp dụng hành động hai lần | Khôi + Khoa |
| R3 | HUD dùng bản đọc bất biến có trạng thái sẵn sàng và phiên bản; event không thay baseline hoặc tạo nguồn state thứ hai | Luật + Khoa + Khôi |
| R4 | Mỗi hành động phối hợp tài nguyên phải cùng thành công hoặc cùng không áp dụng; chỉ phát event xác nhận sau khi các phần liên quan hoàn tất | Khoa + Khôi |
| R5 | Chốt request/result và interface auth, lobby, connection cần dùng; admission phải xác minh quyền trước khi điều khiển | Khôi + Luật |
| R6 | Mỗi lần chuyển Arena chỉ có một bên điều phối load; Offline Practice có đường vào không bắt đăng nhập online | Luật + Khôi + Khoa |

Baseline là **Unity 6000.3.30f1**. Giữ `MoveInput`, `CommandResult` và `EnergyState.actorId: EntityId`; không lấy tên hoặc Editor cũ trong ví dụ 3.8 làm định nghĩa mới.

## Chi tiết cần hoàn thiện trước phần code phụ thuộc

Các hướng trên đã được xác nhận, nhưng chưa chọn thay nhóm những phương án kỹ thuật chưa có trong báo cáo. Mỗi điểm dưới đây vẫn là **Blocking** đối với phần sử dụng nó, theo task [DES-002 #9](https://github.com/Tienluat123/scrappy-goblins/issues/9).

| Phần còn thiếu | Nơi cập nhật | Phụ trách |
| --- | --- | --- |
| Kiểu ID cuối cùng, field của context/command và các nhánh kết quả/lỗi | [3.4](shared-data-models.md), [3.5](gameplay-contracts.md) | Khoa + Khôi |
| Chọn thêm actor vào phản hồi hay bảo đảm RequestId đủ duy nhất để tra actor | 3.4, [3.7](presentation-contracts.md) | Khôi + Khoa |
| Field bản đọc HUD, readiness/version, event envelope và dữ liệu cấu hình được phép xem | 3.4, 3.7 | Luật + Khoa + Khôi |
| Cách phối hợp commit, xử lý lỗi và phát event giữa các module sở hữu tài nguyên | 3.5 | Khoa + Khôi |
| Request/result, chữ ký dịch vụ và cơ chế bảo vệ/xác minh admission | [3.6](networking-backend-contracts.md), 3.7 | Khôi + Luật |
| Chọn driver load Arena và điểm vào offline trong các scene hiện có | 3.7 | Luật + Khôi + Khoa |

Luật phase, EndTurn, reset Energy, charge, targeting và Resolve được **Deferred** sang [DES-003 #10](https://github.com/Tienluat123/scrappy-goblins/issues/10). Balance thuộc [DES-004 #11](https://github.com/Tienluat123/scrappy-goblins/issues/11). Terrain encoding, tần suất đồng bộ và kiểm tra nội dung chờ prototype; chưa tự chọn enum, ngưỡng hoặc giá trị mặc định để lấp chỗ thiếu.

BE-001 kiểm tra nền Nakama/PostgreSQL cục bộ. Cấp phát trận và lưu kết quả tin cậy cần task triển khai phù hợp được xác định sau, không tự mở rộng điều kiện hoàn thành BE-001.

## Tiến độ thực tế

| Phần việc | Trạng thái |
| --- | --- |
| 3.8.1 Review tài liệu | Đã thực hiện |
| Xác nhận hướng xử lý R1–R6 | Đã chốt theo xác nhận của Luật |
| 3.8.2 Hoàn thiện định nghĩa còn thiếu | Chưa hoàn tất; giữ các Blocking ở trên |
| 3.8.3 Phân loại quyết định | Đã tách phần chặn code và phần chuyển bước sau |
| 3.8.4–3.8.6 Assembly, models và interface C# | Chưa triển khai |
| 3.8.7 Unity compilation và Play Mode | Chưa kiểm tra cho code foundation |
| 3.8.8 PR và merge | Đã mở Draft PR #21, chưa merge |
| 3.8.9 Đồng bộ cả nhóm | Chưa thực hiện cho DES-002 |

DES-001 và SET-007 đã hoàn thành theo task tương ứng. DES-002 tiếp tục In Progress; bước 3.8 chỉ hoàn tất khi phần triển khai, kiểm chứng và đồng bộ đã được nghiệm thu.
