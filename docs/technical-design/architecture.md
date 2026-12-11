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

Thiết kế dùng Unity 6.3 LTS làm phiên bản mục tiêu theo quyết định ngày 11/12/2026. Việc chuyển Editor/package và xác nhận môi trường theo dõi riêng tại [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7), không nằm trong phạm vi tài liệu DES-001 này

Nhóm tiếp tục dùng package đã pin và [cấu hình Unity hiện tại](project-settings.md), với scene và menu là phần nền tảng, còn multiplayer và backend bên dưới là thiết kế để triển khai sau

## Ranh giới hệ thống

![System Architecture: Client và Dedicated Server dùng chung Unity Project, kết nối dịch vụ Nakama; tích hợp server còn TBD.](../assets/diagrams/system-architecture.svg)

| Thành phần | Trách nhiệm |
| --- | --- |
| **Game Client** | Nhận input, gửi yêu cầu rồi hiển thị state và hiệu ứng, còn Health, Energy, tài nguyên và kết quả online do server quyết định |
| **Dedicated Match Server** | Core/Gameplay kiểm tra luật và mô phỏng, network adapter quản lý kết nối, xác thực phiên và chuyển command vào cùng logic gameplay |
| **Nakama Backend** | Quản lý tài khoản, profile, lobby/matchmaking và dữ liệu lâu dài, cần tích hợp thêm để cấp phát server, xác thực tham gia và lưu kết quả tin cậy |

Sơ đồ thể hiện giao tiếp giữa các tiến trình, phần nét đứt là tích hợp còn **TBD** vì Nakama cần có cơ chế cấp phát mới khởi chạy được Unity Server

**Offline Practice** dùng cùng gameplay nhưng chạy cục bộ qua local adapter, AI cũng gửi command qua cùng cơ chế kiểm tra mà không bắt buộc đăng nhập hay kết nối NGO và Nakama. Dùng chung logic không bảo đảm physics cho kết quả giống nhau trên mọi máy

## Tổ chức module

Kiến trúc giữ **28 module logic** dưới đây, với mã từ `MOD-01` đến `MOD-28` dùng cho tài liệu kiến trúc, còn mã task và thư mục ở bước 2.6 vẫn giữ nguyên.

![Module Organization: bốn nhóm với 28 module logic; shared contracts/configuration còn chờ thiết kế.](../assets/diagrams/module-organization.svg)

### Core (4 module)

| ID | Module | Trách nhiệm | Phụ trách đề xuất |
| --- | --- | --- | --- |
| MOD-01 | Match System | Vòng đời, điều phối và kết quả trận | Khoa; Luật review luật |
| MOD-02 | Turn & Round | Lượt đội, timer và round | Khoa |
| MOD-03 | Resolution | Chờ đạn, knockback và vật lý ổn định | Khoa |
| MOD-04 | Game State | Trạng thái điều phối, dữ liệu đọc chung | Khoa + Khôi/Luật |

### Gameplay (12 module)

| ID | Module | Trách nhiệm | Phụ trách đề xuất |
| --- | --- | --- | --- |
| MOD-05 | Character | Health, stats và trạng thái goblin | Khoa |
| MOD-06 | Movement | Di chuyển, nhảy, kiểm tra mặt đất | Khoa |
| MOD-07 | Energy | Kiểm tra, tiêu hao, phục hồi Energy riêng | Khoa |
| MOD-08 | Combat | Đòn đánh, damage và knockback | Khoa |
| MOD-09 | Weapon & Projectile | Vũ khí, ngắm/lực bắn, đạn và va chạm | Khoa |
| MOD-10 | Terrain | Pixel mask, đào/phá và cập nhật collider | Khoa |
| MOD-11 | Inventory | Scrap, vũ khí và vật phẩm trong trận | Khoa |
| MOD-12 | Crafting | Công thức, nguyên liệu và tạo vũ khí | Khoa |
| MOD-13 | Ability | Kỹ năng goblin và điều kiện sử dụng | Khoa |
| MOD-14 | Loot | Supply Crate, Gold Chest và Pickup | Luật + Khoa |
| MOD-15 | Environment | Gió, Boss, Meteor, Power Ring | Luật + Khoa |
| MOD-16 | AI | Command cho đối thủ Offline Practice | Khoa; nhóm review phạm vi |

### Online & Backend (6 module)

| ID | Module | Trách nhiệm | Phụ trách đề xuất |
| --- | --- | --- | --- |
| MOD-17 | Network Client | Gửi command, nhận state/phản hồi | Khôi |
| MOD-18 | Match Server | Kết nối, xác thực, lifecycle, gọi gameplay | Khôi |
| MOD-19 | State Synchronization | Đồng bộ state/event và bản sao Client | Khôi |
| MOD-20 | Authentication & Profile | Tích hợp tài khoản, session và profile | Khôi |
| MOD-21 | Lobby & Matchmaking | Phòng chờ, tìm trận, phối hợp cấp phát | Khôi |
| MOD-22 | Persistent Data | Lưu dữ liệu lâu dài từ nguồn tin cậy | Khôi |

### Presentation (6 module)

| ID | Module | Trách nhiệm | Phụ trách đề xuất |
| --- | --- | --- | --- |
| MOD-23 | Input | Context UI/gameplay, thao tác → command | Luật + Khoa |
| MOD-24 | UI & HUD | Menu, HUD, Inventory/Crafting UI | Luật |
| MOD-25 | Camera | Follow, pan/zoom và giới hạn camera | Luật |
| MOD-26 | Character Presentation | Sprite và animation | Nhóm; Luật tích hợp |
| MOD-27 | Audio & VFX | Âm thanh và hiệu ứng | Nhóm; Luật tích hợp |
| MOD-28 | Scene Management | Chuyển scene, lifecycle Client/services | Luật + Khôi |

Danh mục này chia rõ hơn nhóm 17 module trước đó và giữ nguyên phạm vi tính năng, với Luật phụ trách tích hợp Arena và cả nhóm kiểm thử xuyên suốt các module, còn kết quả Loot và Environment vẫn do server quyết định

MOD-20 đến MOD-22 bao gồm adapter Unity và phần backend tương ứng khi cần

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
| Bước 3.8 | Đã xác nhận hướng xử lý review; hoàn thiện định nghĩa và triển khai theo [kết quả review](architecture-review.md) |

## Review và tham chiếu

| Nội dung cần review | Trạng thái |
| --- | --- |
| Danh mục 28 module và owner | Đã nghiệm thu DES-001 |
| Responsibilities 3.2 và Dependencies 3.3 | Đã nghiệm thu DES-001 |
| Hướng xử lý review DES-002 | Đã chốt theo xác nhận của Luật; schema/chữ ký và luật DES-003 còn phần cần hoàn thiện |

Bước này mới soạn thiết kế, chưa tạo code, interface hay assembly

Trách nhiệm, đầu vào/đầu ra và quyền ghi dữ liệu của 28 module nằm trong [Module Responsibilities bước 3.2](module-responsibilities.md), hướng tham chiếu cùng 6 ranh giới assembly nằm trong [Module Dependencies bước 3.3](module-dependencies.md). DES-001 đã được review và merge qua PR #17; việc xác nhận này không thay cho kiểm chứng C# hoặc `.asmdef` của DES-002.

Phần định nghĩa dữ liệu nằm trong [Shared Data Models bước 3.4](shared-data-models.md), các interface gameplay đề xuất nằm trong [Gameplay Contracts bước 3.5](gameplay-contracts.md), giao tiếp Client/Server/Nakama nằm trong [Networking & Backend Contracts bước 3.6](networking-backend-contracts.md), giao tiếp Input/UI/Camera/Scene nằm trong [Presentation Contracts bước 3.7](presentation-contracts.md), còn luồng trao đổi chung nằm trong [Interface Contracts của DES-002](interface-contracts.md). Các bản nháp còn chờ nhóm review và luật gameplay được chốt

Nghiệm thu môi trường đã hoàn thành tại [SET-007](https://github.com/Tienluat123/scrappy-goblins/issues/7). Code foundation mới của DES-002 cần kiểm tra riêng, deadline đồ án vẫn là **23/12/2026**.

Tài liệu dựa trên `Scrappy Goblins Game Proposal.pdf`, phần luật ở §1, offline ở §2.3, kỹ thuật và rủi ro ở §3, phân công ở §5.1

Các quyết định liên quan nằm trong [cấu trúc project](project-structure.md), [scene setup](scene-setup.md) và [quy tắc đạn đã chốt](../game-design/projectile-interactions.md)

Phần tích hợp server tham khảo [Nakama Session-based multiplayer](https://heroiclabs.com/docs/nakama/concepts/multiplayer/session-based/) cùng tài liệu authority và ownership đi kèm NGO **2.14.0**
