# Kịch bản demo

Kịch bản này đi theo thang 11 điểm của thầy, dùng cho [task #73](https://github.com/Tienluat123/scrappy-goblins/issues/73). Các bước chính chạy offline. Bước 6 chơi một trận online, và phần mua đồ trong Shop cần đăng nhập online.

## Tính năng cần demo

| Điểm | Yêu cầu | Game có gì để cho xem | Bước |
| --- | --- | --- | --- |
| 1 | Main menu, option/setting, tutorial | Menu chính, Options bốn tab, Tutorial sáu bài | 1, 2 |
| 2,5 | Một level hoàn chỉnh, có action | Trận ở Desert: bắn, phá địa hình, nhặt đồ, chế tạo, có thắng thua | 3 |
| 2 | Thêm hai level trở lên | Sea và Volcano, mỗi map có địa hình, thời tiết và sự kiện riêng | 5 |
| 1 | Âm thanh, nhạc nền | Nhạc riêng cho menu và từng map, tiếng bắn, nổ, nhảy, nhặt đồ | 1, 3, 5 |
| 1 | Shop/store/HUD | Shop bán hero, skin, hat, gravestone; HUD trong trận | 3, 7 |
| 1 | Animation | Goblin đứng, đi, nhảy, ngắm, bắn, đào, trúng đòn, thắng, thua | 3 |
| 0,5 | Effect/particle | Nổ, bụi đất, mở rương, số damage, thời tiết | 3, 5 |
| 0,5 | Keyboard + mouse, new Input System | Chơi bằng phím và chuột, đổi phím trong Options | 1, 3 |
| 0,5 | Save/load/checkpoint | Trận offline tự lưu đầu mỗi lượt, bấm CONTINUE để chơi tiếp | 3, 4 |
| 0,5 | Đa dạng nhân vật, vật phẩm | 4 hero có kỹ năng riêng, 12 vũ khí, 6 loại nguyên liệu trong trận | 3, 7 |
| 0,5 | Design patterns | State, Command, Strategy, Observer, Object Pool, Memento | 8 |

## Chuẩn bị trước

- Chơi trước một trận Desert 1v1 với AI đến khoảng round 7 hoặc 8, nhặt đủ nguyên liệu để chế tạo một vũ khí, rồi thoát ra menu. Bước 3 sẽ chơi tiếp trận này để kịp đến màn hình kết quả.
- Game chỉ giữ một trận offline đã lưu. Không mở trận offline nào khác trước bước 3, vì trận mới sẽ ghi đè.
- Chuẩn bị hai máy có mạng, cài game build từ cùng một commit với server trên Azure. Khác bản thì không vào chung trận được.
- Mỗi máy đăng nhập sẵn một tài khoản riêng. Tài khoản trên máy chính cần đủ Coins để mua một món trong Shop.
- Chơi thử một trận online giữa hai máy ngay trước buổi demo.
- Bật loa và mở sẵn [design-patterns.md](../technical-design/architecture/design-patterns.md).

## Các bước demo

| Bước | Làm gì | Nói gì |
| --- | --- | --- |
| 1. Menu | Chỉ qua các nút trên Main Menu. Mở Options, kéo thử âm lượng, đổi một phím rồi đặt lại | Điều khiển dùng Input System mới nên người chơi đổi được phím |
| 2. Tutorial | Chơi bài đầu (đi và nhảy) và bài hai (ngắm và bắn), rồi thoát ra | Có sáu bài: đi, bắn, đào, nhặt đồ, chế tạo, hạ mục tiêu. Tutorial cũng nhớ bài đang học |
| 3. Desert | Vào Play Offline, bấm CONTINUE. Nhảy, đào, nhặt đồ, mở Crafting Book chế tạo, bắn, dùng kỹ năng hero. Đến lượt AI thì để camera đi theo. Chơi đến màn hình kết quả | Trận được nạp lại từ checkpoint, gồm cả địa hình đã bị phá. Mỗi hành động tốn Energy, hai đội thay phiên nhau |
| 4. Save/load | Mở một trận Sea, đi vài bước rồi End Turn. Thoát ra menu và bấm CONTINUE | Game tự lưu đầu mỗi lượt, nên tắt giữa chừng vẫn chơi tiếp được |
| 5. Sea, Volcano | Bấm V để xem toàn map Sea. Sau đó thoát ra, mở Volcano và làm tương tự. Nếu level còn khóa thì bật DEV MODE | Sea có nước dâng dần, Volcano có mưa lửa và rồng. Thắng một level thì mở level kế tiếp |
| 6. Online | Máy chính vào Play Online, tạo phòng Private 1v1 ở Desert (map online duy nhất) rồi đọc mã phòng. Máy hai nhập mã ở Join with a code. Hai bên bấm Ready, chủ phòng bấm Start Match. Mỗi bên bắn vài lượt rồi rời trận | Server tính mọi kết quả, máy người chơi chỉ gửi lệnh và vẽ lại. Hai máy thấy cùng địa hình bị phá và cùng cảnh báo của map |
| 7. Shop | Xem bốn tab, mua một món và trang bị | Coins kiếm được từ trận online và phần thưởng Tutorial. Cosmetic chỉ đổi ngoại hình, không tăng sức mạnh |
| 8. Design patterns | Mở tài liệu, giải thích hai hoặc ba pattern bằng thứ vừa demo | Command: mọi hành động của người chơi và AI. Observer: HUD và âm thanh nghe sự kiện trong trận. Memento: checkpoint ở bước 3 và 4 |

Khi đào ngang trong đất, thỉnh thoảng đào chéo lên hoặc xuống để goblin không bị kẹt trong hầm.

## Phím hay dùng

| Phím | Tác dụng |
| --- | --- |
| A, D, W | Đi trái, đi phải, nhảy |
| 1–9 | Chọn vũ khí |
| Chuột trái | Bấm để nạp lực, bấm lần nữa để bắn; giữ để đào khi cầm xẻng |
| Q | Kỹ năng hero |
| E, B, C | Mở rương hoặc nhặt vũ khí, mở Backpack, mở Crafting Book |
| V, R | Xem toàn map, đưa camera về goblin |
| Enter, Esc | Kết thúc lượt, mở Match Menu |

## Nếu gặp sự cố

| Sự cố | Cách xử lý |
| --- | --- |
| Không đăng nhập được | Vẫn mở Shop để xem đủ các tab, chỉ bỏ phần mua và trang bị |
| Không vào được trận online | Bỏ bước 6, nói phần online bằng sơ đồ trong [online-architecture.md](../technical-design/architecture/online-architecture.md) |
| Mất trận đã chuẩn bị ở bước 3 | Mở trận Desert mới, cho xem các hành động rồi tả cách kết thúc trận |
| Trận kéo dài quá | Dừng ở giữa và chuyển bước tiếp theo, trận vẫn được lưu |
