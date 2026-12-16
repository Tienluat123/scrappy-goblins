# Quy tắc phụ thuộc giữa các module

**DES-001**, bước 3.3, phiên bản `0.1.3`, trạng thái **Approved cho DES-001**. Luật phụ trách, Khoa và Khôi phối hợp review. Cập nhật ngày 13/12/2026 tại [task #8](https://github.com/Tienluat123/scrappy-goblins/issues/8)

## Phạm vi

Ranh giới 6 assembly, tức 6 nhóm code biên dịch riêng, cho 28 module đã có trong [architecture](architecture.md). Shared và Bootstrap hỗ trợ tổ chức code, không thêm module gameplay

**Compile-time dependency** là tham chiếu để dùng kiểu/class của nhóm khác, còn **runtime interaction** là trao đổi khi game chạy, có thể thông qua contract mà không biết class cụ thể

## Tham chiếu được phép

Tên `Shared` tương ứng `ScrappyGoblins.Shared`, các nhóm còn lại dùng cùng tiền tố. **A → B** nghĩa là A được phép tham chiếu B, cùng cách đọc hàng sử dụng và cột được tham chiếu trong Dependency Matrix

![Assembly Dependencies: sáu assembly với hướng tham chiếu từ bên sử dụng đến bên được tham chiếu.](../../assets/diagrams/assembly-dependencies.svg)

| Assembly | Phần việc | Được tham chiếu nội bộ |
| --- | --- | --- |
| Shared | Định nghĩa chung qua ranh giới module | Không có |
| Gameplay | Cơ chế chơi và Physics 2D | Shared |
| Core | Match, Turn & Round, Resolution, dữ liệu đọc | Shared, Gameplay |
| Online | Adapter NGO, Transport, Nakama và đồng bộ | Shared |
| Presentation | Input, UI, Camera, animation, Audio/VFX | Shared |
| Bootstrap | Khởi tạo và ghép implementation | Shared, Gameplay, Core, Online, Presentation |

Shared chứa interface và dữ liệu trao đổi thực sự dùng chung, ưu tiên C# thuần, không chứa gameplay implementation, SDK/UI types trong public contract hay state toàn game cho mọi module cùng sửa. Cấu hình riêng của tính năng vẫn thuộc tính năng, kiểu dữ liệu và chữ ký cụ thể theo [DES-002](../contracts/interface-contracts.md)

Bootstrap là nơi ghép hệ thống, còn gọi là composition root, tạo và giải phóng các implementation theo Online/Offline, không xử lý luật chơi hay thay phần mở/đóng scene của Scene Management. Dùng constructor, hàm khởi tạo hoặc serialized reference khi phù hợp; không yêu cầu framework DI

## Giao tiếp khi chạy

Gameplay dùng contract quyền hành động đặt ở Shared, Core cung cấp phần kiểm tra và Bootstrap gắn implementation vào nơi cần dùng, nên Gameplay không cần tham chiếu ngược Core. Các phối hợp cụ thể giữ theo [trách nhiệm bước 3.2](module-responsibilities.md)

| Cách trao đổi | Mục đích |
| --- | --- |
| Command | Yêu cầu một hành động, bên xử lý kiểm tra rồi thực hiện |
| Query | Đọc trạng thái mà không sửa dữ liệu |
| Event | Thông báo sau khi module sở hữu đã áp dụng thay đổi |

Mũi tên event tới UI/Audio/VFX mô tả trao đổi khi chạy qua contract, không cho Gameplay tham chiếu Presentation, online cần chuyển thông báo qua đồng bộ mạng trước khi Client hiển thị. Combat chỉ báo damage đã áp dụng sau khi nơi sở hữu dữ liệu xác nhận, các chuỗi tiêu hao/cấp tài nguyên vẫn cần luồng thực thi nhất quán, không dựa vào event để tự hoàn tất giao dịch

## Online và Offline

| Phần việc | Online | Offline Practice |
| --- | --- | --- |
| Nguồn hành động | Người chơi qua Network adapter hoặc bot tại authority | Người chơi hoặc AI qua Local adapter |
| Core và Gameplay chạy ở | Dedicated Match Server | Mô phỏng cục bộ |
| Nguồn dữ liệu cho UI | State đã đồng bộ về Client | State cục bộ |
| Nakama | Tài khoản, lobby và kết nối trận | Không bắt buộc để mô phỏng trận |

Hai chế độ tái sử dụng code Core/Gameplay, mỗi trận có state riêng. Nếu ghi trong sơ đồ thì dùng nhãn **Reusable Core & Gameplay**, không nhầm với assembly Shared chỉ chứa định nghĩa chung

Bootstrap gắn nguồn đọc phù hợp cho HUD, online đọc bản đã đồng bộ thay vì EnergySystem trên server, offline đọc nguồn cục bộ. Server không khởi tạo UI, Camera hay Audio của Client

## Quy tắc review

| ID | Quy tắc |
| --- | --- |
| DEP-01 | Shared không tham chiếu runtime assembly nội bộ khác |
| DEP-02 | Gameplay chỉ tham chiếu Shared, không tham chiếu Core, Online hay Presentation |
| DEP-03 | Core điều phối Gameplay và dùng Shared cho contract chung |
| DEP-04 | Online dùng contract, không gọi gameplay implementation trực tiếp |
| DEP-05 | Presentation đọc dữ liệu và gửi yêu cầu, không tự sửa gameplay state |
| DEP-06 | Bootstrap ghép implementation, không nhận phần luật chơi của module khác |
| DEP-07 | Đồ thị tham chiếu assembly không có vòng |
| DEP-08 | Chỉ module sở hữu state thay đổi nó qua operation hợp lệ |
| DEP-09 | Online và Offline dùng chung Core/Gameplay |
| DEP-10 | Package ngoài chỉ được tham chiếu ở nơi cần sử dụng |

## Vị trí assembly và trạng thái

DEV-001 tạo 6 runtime assembly tại `Assets/_Game/<Group>/ScrappyGoblins.<Group>.asmdef`. Shared chứa contract C# thuần, không tham chiếu Unity hoặc SDK. Online tham chiếu thêm NGO, Transport và Network Simulator đang dùng; các nhóm khác chỉ nhận package khi cần. Không giữ bản contract trùng ở `Core/Common/`

`ScrappyGoblins.Tests.EditMode` chứa test mới và test mạng hiện có; runtime không tham chiếu test. `ScrappyGoblins.Online.Editor` tách build runner khỏi runtime Online, `ScrappyGoblins.Bootstrap.Editor` chứa MapValidator. Cả ba chỉ biên dịch trong Editor. UI-001 bổ sung `ScrappyGoblins.Tests.PlayMode` cho Input System; assembly này chỉ có khi bật test, không thuộc bản phát hành thường

Presentation tham chiếu thêm Input System, Cinemachine và UGUI cho UI-001; tham chiếu nội bộ vẫn chỉ tới Shared. `Bootstrap/ClientPresentationRoot` nối prefab input/camera sau khi có session, không tự tạo gameplay hoặc transport

`Bootstrap/MatchComposition` ghép các implementation được cung cấp: offline dùng `LocalActionRequestSender` và authority cục bộ, server chỉ giữ authority, client dùng adapter và bản đọc đã lọc. `MatchCompositionHost` giữ và giải phóng composition theo vòng đời đối tượng. Session gọi phần ghép sau khi sẵn sàng; DEV-001 chưa gắn host vào scene hoặc thay `DedicatedServerBootstrap`/phần NET-003 đang review

Reference package và khởi tạo Client/Server cần kiểm chứng khi tạo assembly/build; đồ thị tài liệu không thay cho compile/build.

Theo [Unity Manual về assembly references](https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/script-compilation/assembly-definition-files/assembly-definitions-referencing), không được tạo vòng tham chiếu hoặc để custom assembly tham chiếu kiểu trong predefined assembly như `Assembly-CSharp`
