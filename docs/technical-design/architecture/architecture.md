# Kiến trúc game Scrappy Goblins

**DES-001**, phiên bản `0.2.10`, trạng thái **Approved cho DES-001**

Luật phụ trách, phối hợp với Khoa và Khôi

Cập nhật ngày 11/12/2026 tại [task #8](https://github.com/Tienluat123/scrappy-goblins/issues/8)

## Phạm vi và công nghệ

Scrappy Goblins chia thành các module với trách nhiệm rõ ràng, trong đó server quyết định trạng thái chính thức của trận online. Kiến trúc, trách nhiệm và dependency ở bước 3.1–3.3 đã được nghiệm thu qua DES-001; các contracts chi tiết của DES-002 được review riêng ở bước 3.8.

| Thành phần | Lựa chọn hiện tại |
| --- | --- |
| Engine / Project | Unity **6000.3.30f1 LTS**, một project `ScrappyGoblins/` cho Client và Server |
| Đồ họa / Vật lý | Universal 2D (URP), C# và Unity Physics 2D |
| Online | Netcode for GameObjects, Unity Transport và Linux Dedicated Server |
| Backend / Source control | Nakama, GitHub và Git LFS |

Package được pin theo manifest/lock; cấu hình nền tảng theo [Project Settings](../unity/project-settings.md).

## Ranh giới hệ thống

![System Architecture: Client và Dedicated Server dùng chung Unity Project, kết nối dịch vụ Nakama; tích hợp server còn TBD.](../../assets/diagrams/system-architecture.svg)

| Thành phần | Trách nhiệm |
| --- | --- |
| **Game Client** | Nhận input, gửi yêu cầu rồi hiển thị state và hiệu ứng, còn Health, Energy, tài nguyên và kết quả online do server quyết định |
| **Dedicated Match Server** | Core/Gameplay kiểm tra luật và mô phỏng, network adapter quản lý kết nối, xác thực phiên và chuyển command vào cùng logic gameplay |
| **Nakama Backend** | Quản lý tài khoản, profile, lobby/matchmaking và dữ liệu lâu dài, cần tích hợp thêm để cấp phát server, xác thực tham gia và lưu kết quả tin cậy |

Sơ đồ thể hiện giao tiếp giữa các tiến trình, phần nét đứt là tích hợp còn **TBD** vì Nakama cần có cơ chế cấp phát mới khởi chạy được Unity Server

**Offline Practice** dùng cùng gameplay nhưng chạy cục bộ qua local adapter, AI cũng gửi command qua cùng cơ chế kiểm tra mà không bắt buộc đăng nhập hay kết nối NGO và Nakama. Dùng chung logic không bảo đảm physics cho kết quả giống nhau trên mọi máy

## Tổ chức module

28 module, mã MOD-01–MOD-28, tên, owner và quyền ghi state theo [Module Responsibilities](module-responsibilities.md). Shared và Bootstrap là ranh giới tổ chức code, không thêm module gameplay.

![Module Organization: bốn nhóm module và dữ liệu/contract dùng chung.](../../assets/diagrams/module-organization.svg)

| Nhóm | Module | Vai trò |
| --- | --- | --- |
| Core | MOD-01–04 | Vòng đời match, lượt/round, Resolve và bản đọc tổng hợp |
| Gameplay | MOD-05–16 | Nhân vật, chuyển động, tài nguyên, chiến đấu, thế giới và AI |
| Online & Backend | MOD-17–22 | Kết nối, state synchronization, tài khoản, lobby và lưu dữ liệu |
| Presentation | MOD-23–28 | Input, UI, camera, hình/âm thanh và scene |

AI dùng cho Offline Practice và bot tiếp quản online theo 4.1.6; milestone bot online còn TBD. Luật tích hợp Arena, cả nhóm kiểm thử xuyên module. MOD-20–22 gồm adapter Unity và phần dịch vụ tương ứng; Nakama không mô phỏng gameplay.

## Nguyên tắc và luồng hành động

| ID | Nguyên tắc |
| --- | --- |
| AP-01 | Mỗi module sở hữu state rõ ràng, Game State chỉ giữ trạng thái điều phối và dữ liệu đọc chung |
| AP-02 | Dedicated Server quyết định trạng thái chính thức của trận online |
| AP-03 | Client gửi command để server kiểm tra người gửi, lượt/pha, tham số và tài nguyên |
| AP-04 | UI đọc dữ liệu và gửi yêu cầu, không trực tiếp sửa gameplay state |
| AP-05 | Gameplay không phụ thuộc trực tiếp vào UI, Camera hoặc Audio/VFX |
| AP-06 | Adapter xử lý dịch vụ Nakama để gameplay không cần gọi SDK trực tiếp |
| AP-07 | Online và Offline dùng chung luật qua adapter và nơi thực thi tương ứng |
| AP-08 | Cấu hình tách khỏi runtime state, Health và Energy đang đổi không lưu trong ScriptableObject chung |
| AP-09 | Dependency có hướng và tránh vòng, event chỉ thông báo sau khi state được áp dụng |
| AP-10 | Kiểm thử từng module khi phù hợp và kiểm thử tích hợp ở ranh giới |

Khi bắn, Client gửi yêu cầu để server kiểm tra rồi trừ chi phí và tạo đạn một lần, sau đó mô phỏng va chạm, đồng bộ state và cập nhật hiển thị trên Client

Chi phí áp dụng khi chấp nhận bắn, còn damage và terrain cập nhật khi xử lý va chạm. Contract sẽ chốt thứ tự xử lý, chống lặp, tranh loot và phản hồi lỗi vì event tự nó không bảo đảm toàn bộ giao dịch

## Rủi ro và quyết định còn mở

| Điểm cần kiểm chứng | Nội dung | Phối hợp |
| --- | --- | --- |
| Terrain | Pixel mask/collider khớp; thứ tự revision và khôi phục state Client | Khoa + Khôi |
| 2v2 đồng thời | Energy riêng; không damage/loot/craft hai lần | Khoa + Khôi; Luật review luật |
| **150 ms RTT** | Cảm giác điều khiển và trạng thái sau đồng bộ/Resolve | Khôi + Khoa |
| Resolve | Điều kiện vật lý ổn định, projectile kẹt và timeout | Khoa + Luật |
| Nakama–Server | Cấp phát, xác thực tham gia, kết quả từ nguồn tin cậy; hosting TBD | Khôi |

Các mục trên cần được kiểm chứng bằng prototype, nhóm tiếp tục dùng NGO và Unity Transport. Theo proposal, FishNet là hướng dự phòng để đánh giá nếu prototype latency không đạt

| Bước tiếp theo | Nội dung cần chốt |
| --- | --- |
| Bước 3.2 và 3.3 của DES-001 | Đã nghiệm thu trách nhiệm, quyền ghi state và 6 ranh giới assembly; chưa xác nhận compile code foundation |
| Bước 3.4 đến 3.7 của DES-002 | Shared data và Gameplay/Network/Backend/Presentation contracts, cần luật DES-003 |
| Bước 3.8 | Đã xác nhận hướng xử lý review; hoàn thiện định nghĩa và triển khai theo [kết quả review](../reviews/architecture-review.md) |

## Tài liệu liên quan

[Responsibilities](module-responsibilities.md) xác định owner/state; [Dependencies](module-dependencies.md) quy định hướng assembly; [Online Architecture](online-architecture.md) mô tả luồng Client–Nakama–Dedicated Server; [Design Patterns](design-patterns.md) liệt kê các pattern kèm vị trí code; [Interface Contracts](../contracts/interface-contracts.md) dẫn tới schema và contract chi tiết. Các quyết định review được giữ tại [biên bản 3.8](../reviews/architecture-review.md).

Cấu hình nền tảng theo [Project Settings](../unity/project-settings.md), [Project Structure](../unity/project-structure.md) và [Scene Setup](../unity/scene-setup.md). Tích hợp server theo [Nakama session-based multiplayer](https://heroiclabs.com/docs/nakama/concepts/multiplayer/session-based/); cấp phát và hosting vẫn cần thiết kế.
