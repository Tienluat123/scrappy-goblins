# Trách nhiệm của các module

**DES-001**, bước 3.2, phiên bản `0.1.4`, trạng thái **Draft**

Luật phụ trách tài liệu, Khoa và Khôi cùng review

Cập nhật ngày 11/12/2026 tại [task #8](https://github.com/Tienluat123/scrappy-goblins/issues/8)

## Phạm vi và quyền xử lý

Khi đạn trúng goblin, Combat tính damage rồi nhờ Character cập nhật Health, còn UI chỉ hiển thị kết quả. Bản này làm rõ mỗi module nhận gì, trả gì và được sửa dữ liệu nào, giữ 28 mã, tên, nhóm và phân công đề xuất trong [Architecture](architecture.md). Kiểu dữ liệu và thao tác cụ thể thuộc [DES-002](https://github.com/Tienluat123/scrappy-goblins/issues/9), hướng phụ thuộc thuộc [bước 3.3](module-dependencies.md), các ranh giới vẫn chờ nhóm review.

Chỉ module sở hữu được thay đổi dữ liệu gốc qua thao tác hợp lệ. Online dùng Dedicated Match Server quyết định gameplay, Offline Practice dùng cùng Core/Gameplay trong mô phỏng cục bộ mà không bắt buộc kết nối NGO hay Nakama. Client gửi yêu cầu rồi hiển thị state đã xác nhận, không tự quyết định damage, chi phí, phần thưởng hoặc kết quả trận. Gameplay độc lập với Presentation và Nakama.

## Core

| Module và người phụ trách | Trách nhiệm, đầu vào và đầu ra | Dữ liệu sở hữu | Ranh giới |
| --- | --- | --- | --- |
| `MOD-01` Match System (Khoa; Luật review luật) | Nhận cấu hình, roster và kết quả của nhân vật để khởi tạo, điều phối vòng đời và trả kết quả chính thức của trận | Vòng đời trận, danh sách người tham gia và kết quả chính thức | Không xác thực tài khoản, tìm trận hoặc tính damage |
| `MOD-02` Turn & Round (Khoa) | Nhận tiến độ match/Resolution và thời gian, cung cấp đội đang hành động, round, phase, timer và quyền thao tác | Đội đang hành động, số round, mã lượt, phase và thời gian còn lại | Yêu cầu phục hồi qua Energy, không tự sửa Energy |
| `MOD-03` Resolution (Khoa) | Theo dõi projectile, Movement và Terrain cần chờ trong toàn trận, báo còn việc đang xử lý hay đã đủ điều kiện chuyển lượt | Tiến độ Resolve | Không mô phỏng lại vật lý hoặc coi một viên đạn kết thúc là mọi hoạt động đã xong |
| `MOD-04` Game State (Khoa + Khôi/Luật) | Gom state từ nơi sở hữu thành bản đọc cho UI, AI và đồng bộ | Bản tổng hợp chỉ đọc | Không tạo nguồn Health, Energy, Inventory hoặc terrain có thể sửa độc lập thứ hai |

## Gameplay

| Module và người phụ trách | Trách nhiệm, đầu vào và đầu ra | Dữ liệu sở hữu | Ranh giới |
| --- | --- | --- | --- |
| `MOD-05` Character (Khoa) | Nhận cấu hình và thay đổi hợp lệ, cung cấp Health, stats theo cấu hình và trạng thái sống/bị loại | Danh tính, Health hiện tại và trạng thái nhân vật | Không sở hữu Energy, Inventory, chuyển động hoặc kết quả trận |
| `MOD-06` Movement (Khoa) | Nhận ý định di chuyển/nhảy, quyền thao tác và knockback hợp lệ, cập nhật chuyển động và báo tiếp đất/tiến độ | Vị trí, vận tốc và trạng thái di chuyển của từng goblin | Phối hợp chi phí qua Energy, không tự sửa Energy hoặc phá địa hình |
| `MOD-07` Energy (Khoa) | Nhận yêu cầu kiểm tra, tiêu hao hoặc phục hồi theo luật, trả thành công/thất bại và Energy hiện tại | Energy riêng của từng goblin, mức tối đa và luật chi phí lấy từ cấu hình | Không quyết định chuyển lượt, thực hiện bắn hoặc gọi UI/networking |
| `MOD-08` Combat (Khoa) | Nhận đòn đánh/impact đã xác minh, tính damage rồi phối hợp Character, Movement, Terrain hoặc nơi sở hữu mục tiêu áp dụng tác động | Kết quả tính đòn đánh, không có Health độc lập | Không ghi trực tiếp Health, vận tốc, terrain mask hoặc tài nguyên của module khác |
| `MOD-09` Weapon & Projectile (Khoa) | Nhận yêu cầu chọn vũ khí/bắn, cấu hình và môi trường, kiểm tra bắn, tạo đạn và báo impact hợp lệ | Vũ khí đang chọn, trạng thái ngắm/tích lực theo goblin và từng projectile riêng | Inventory giữ vũ khí sở hữu, Energy áp dụng chi phí, Combat tính damage |
| `MOD-10` Terrain (Khoa) | Nhận yêu cầu đào/phá hợp lệ, cập nhật địa hình, tái tạo collider và cung cấp state/thay đổi | Terrain mask và collider tương ứng | Không tự trừ Energy, cấp Scrap hoặc quyết định damage nhân vật |
| `MOD-11` Inventory (Khoa) | Nhận yêu cầu truy vấn, tiêu hao hoặc cấp vật phẩm hợp lệ, trả tồn kho và kết quả thay đổi | Scrap, vũ khí/vật phẩm sở hữu và số lượng theo goblin | Không quyết định công thức, quyền nhận thưởng hoặc hành vi đạn |
| `MOD-12` Crafting (Khoa) | Nhận yêu cầu công thức và quyền thao tác, kiểm tra điều kiện rồi phối hợp Inventory/Energy, trả kết quả craft | Cấu hình công thức và điều kiện mở theo luật, không giữ bản sao tài nguyên | Không trực tiếp sửa Inventory/Energy hoặc cấp sản phẩm ngoài Inventory |
| `MOD-13` Ability (Khoa) | Nhận yêu cầu kỹ năng, mục tiêu và thông tin kiểm tra, phối hợp nơi sở hữu áp dụng hiệu ứng rồi trả kết quả | Trạng thái sử dụng kỹ năng theo goblin và luật | Không trực tiếp sửa dữ liệu nội bộ của Character, Movement, Energy hoặc Inventory |
| `MOD-14` Loot (Luật + Khoa) | Nhận tương tác, điều kiện nhặt hoặc phá crate đã xác minh, xác định quyền nhận và cấp qua Inventory | Trạng thái pickup/crate/chest và việc loot đã được nhận hoặc phát | Không tự sửa Inventory, tin phần thưởng Client khai hoặc mở Gold Chest bằng đạn |
| `MOD-15` Environment (Luật + Khoa) | Nhận tiến độ lượt/round và cấu hình sự kiện, cung cấp gió/hazard rồi phối hợp tác động qua Combat, Terrain hoặc Loot | Gió và vòng đời hazard/sự kiện đang hoạt động | Không trực tiếp sửa Health, terrain mask hoặc Inventory |
| `MOD-16` AI (Khoa; nhóm review phạm vi) | Đọc state trận, chọn hành động Offline Practice và gửi qua cùng cơ chế kiểm tra | Trạng thái ra quyết định cục bộ | Không bỏ qua lượt, Energy hoặc tự áp dụng kết quả gameplay |

## Online & Backend

| Module và người phụ trách | Trách nhiệm, đầu vào và đầu ra | Dữ liệu sở hữu | Ranh giới |
| --- | --- | --- | --- |
| `MOD-17` Network Client (Khôi) | Gửi yêu cầu hành động từ Client, nhận kết quả/state và chuyển cho nơi sử dụng | Kết nối Client và yêu cầu đang chờ | Không tự quyết định damage, chi phí hoặc kết quả chính thức |
| `MOD-18` Match Server (Khôi) | Nhận kết nối và thông tin xác thực, kiểm tra quyền tham gia/điều khiển, tạo ngữ cảnh tin cậy rồi chuyển yêu cầu vào Core/Gameplay | Phiên, kết nối và ánh xạ người chơi với goblin được điều khiển | Không viết bộ luật damage/Energy thứ hai, MOD-01 quyết định kết quả trận |
| `MOD-19` State Synchronization (Khôi) | Nhận state/event từ nơi sở hữu, cung cấp baseline, cập nhật đúng thứ tự và bản sao Client | Phiên bản/thứ tự đồng bộ và state bản sao Client | Không tính lại gameplay hoặc biến bản sao thành state chính thức |
| `MOD-20` Authentication & Profile (Khôi) | Xử lý yêu cầu đăng nhập/profile qua Nakama, trả dữ liệu phiên và profile | Phiên đăng nhập và bản đọc profile phía Client, Nakama giữ dữ liệu tài khoản gốc | Không sở hữu Health/Energy trong trận hoặc lấy ID Client tự khai làm quyền điều khiển |
| `MOD-21` Lobby & Matchmaking (Khôi) | Xử lý yêu cầu phòng/tìm trận, trả trạng thái lobby/matchmaking và thông tin cấp phát/kết nối | Trạng thái lobby/matchmaking và thông tin server từ dịch vụ | Không mô phỏng trận hoặc mặc định Nakama tự khởi chạy Unity Server |
| `MOD-22` Persistent Data (Khôi) | Xử lý truy vấn lưu trữ hợp lệ và kết quả từ server tin cậy, trả dữ liệu đã lưu hoặc lỗi | Profile, lịch sử và kết quả lâu dài trong backend | Không nhận kết quả Client tự khai làm chính thức hoặc lưu cùng match thành hai kết quả khi gửi lại |

MOD-20–22 gồm adapter Unity và dịch vụ Nakama/backend tương ứng. Profile phía Client là bản đọc, không phải nguồn lưu trữ lâu dài thứ hai.

## Presentation

| Module và người phụ trách | Trách nhiệm, đầu vào và đầu ra | Dữ liệu sở hữu | Ranh giới |
| --- | --- | --- | --- |
| `MOD-23` Input (Luật + Khoa) | Đọc bàn phím/chuột và ngữ cảnh UI/gameplay, tạo yêu cầu cho local/network adapter | Ngữ cảnh input và trạng thái thao tác cục bộ | Không thực thi gameplay, input đã được UI xử lý không đồng thời thành hành động gameplay |
| `MOD-24` UI & HUD (Luật) | Đọc bản tổng hợp, kết quả yêu cầu và event đã xác nhận, hiển thị menu/HUD rồi tạo yêu cầu tương tác | Panel, lựa chọn hiển thị và phản hồi đang chờ/lỗi | Không sửa gameplay state hoặc chỉ dựa vào event đã bỏ lỡ khi UI đóng |
| `MOD-25` Camera (Luật) | Đọc vị trí cần theo dõi, giới hạn và thao tác nhìn, cung cấp follow/pan/zoom | Vị trí và trạng thái nhìn của camera cục bộ | Không di chuyển goblin hoặc quyết định va chạm |
| `MOD-26` Character Presentation (Nhóm; Luật tích hợp) | Đọc state nhân vật đã xác nhận, cập nhật sprite/animation | Trạng thái hình ảnh/animation cục bộ | Không quyết định Health, bị loại, damage hoặc Energy |
| `MOD-27` Audio & VFX (Nhóm; Luật tích hợp) | Nhận thông báo hiệu ứng đã xác nhận, phát audio/VFX và nhận diện thông báo lặp | Hiệu ứng/âm thanh đang chạy và thông tin chống lặp | Không gây damage hoặc phát thưởng khi hiệu ứng chạy |
| `MOD-28` Scene Management (Luật + Khôi) | Nhận tiến trình ứng dụng/lobby/quyền vào trận và yêu cầu scene, báo tiến độ mở/đóng scene | Vòng đời scene và tiến trình chuyển scene cục bộ | Không quyết định kết quả, thay bước xác thực vào trận hoặc nhận việc ghép hệ thống của Bootstrap |

Art, animation và audio là việc chung của nhóm, Luật phụ trách tích hợp.

## Ranh giới phối hợp

| Luồng phối hợp | Trách nhiệm cần giữ |
| --- | --- |
| Bắn và áp dụng damage | Weapon & Projectile kiểm tra quyền, Inventory và Energy rồi phối hợp áp dụng chi phí và tạo đạn một lần. Khi impact, Combat tính tác động và nhờ nơi sở hữu áp dụng. Chỉ báo damage đã xác nhận sau khi Character cập nhật, mỗi projectile xử lý một lần nổ |
| Chuyển lượt và phục hồi Energy | Turn & Round dùng tiến độ Resolution để ngừng nhận điều khiển mới và chuyển lượt theo luật, yêu cầu Energy phục hồi qua Energy System. Đạn và knockback đang tồn tại tiếp tục trong Resolve, thời điểm/mức phục hồi và actor được áp dụng chờ DES-003 |
| Crafting và tài nguyên | Crafting kiểm tra công thức rồi phối hợp Inventory/Energy như một hành động thống nhất. Thất bại không được trừ một phần tài nguyên hoặc cấp một phần sản phẩm, cơ chế phối hợp thuộc DES-002 |
| Loot và Inventory | Loot xác minh quyền nhận và ghi nhận việc nhận/phát loot một lần, cấp qua Inventory. Thất bại không được cấp một phần hoặc làm mất pickup sai, giữ [quy tắc đạn/crate/chest đã chốt](../game-design/projectile-interactions.md) |
| Đồng bộ gameplay | Nơi sở hữu áp dụng thay đổi trước khi phát event xác nhận. Game State gom bản đọc, State Synchronization chuyển dữ liệu được phép và duy trì bản sao. HUD online đọc state đã đồng bộ, khi mở lại đọc state hiện tại trước rồi theo dõi event |
| Quyền xử lý Online/Offline | Yêu cầu online đi qua ngữ cảnh server đã xác thực vào cùng luật Core/Gameplay được dùng cục bộ offline. Truyền dữ liệu qua mạng không quyết định gameplay, mô phỏng offline không bắt buộc đăng nhập backend hoặc có phiên mạng |

Trong 2v2, đồng đội của đội đang có lượt được cùng hành động, đội kia chờ. Timer dùng chung theo đội, còn mỗi goblin giữ Energy, Inventory, lựa chọn vũ khí và trạng thái ngắm riêng. Mỗi projectile giữ danh tính, nguồn bắn và cấu hình của lần tạo đó, đổi vũ khí đang chọn không ghi đè viên đạn đã tồn tại.

## Phần còn chờ review

| Quyết định | Người phối hợp và nơi chốt |
| --- | --- |
| Xác nhận 28 ranh giới trách nhiệm và phân công đề xuất | Luật, Khoa và Khôi khi review kiến trúc |
| Giới hạn dùng vũ khí, nhiều bản sao, cấu hình đạn và chọn nhiều loại đạn cho một vũ khí | Khoa cùng Luật, Khôi review nhu cầu đồng bộ; TBD, chưa thêm kho đạn hoặc nạp đạn |
| Phase, chi phí/phục hồi, thứ tự hành động đồng thời, kết thúc sớm, điều kiện/timeout Resolve và kết quả trận | Luật cùng Khoa theo DES-003; TBD |
| Craft/loot hoàn tất thống nhất, retry, chống lặp, thứ tự và quyền xem bản sao | Khoa cùng Khôi theo DES-002, cơ chế triển khai còn TBD |
| Sáu assembly, vị trí contract, ghép Bootstrap và phân biệt với Scene Management | Cả nhóm review bước 3.3, tham chiếu/build sẽ được kiểm chứng khi triển khai |

Chưa thấy xung đột với bản kiến trúc hiện tại. MOD-01 giữ tên **Match System** theo Architecture thay vì tên rút gọn “Match” trong prompt. Bản này vẫn chờ nhóm review, chưa phê duyệt luật chơi hay xác nhận compile/runtime. Chưa định nghĩa chữ ký C#, RPC schema, tham chiếu assembly, giao thức mạng hoặc thông số balance cụ thể.
