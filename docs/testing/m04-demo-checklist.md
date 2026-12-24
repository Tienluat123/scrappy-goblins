# Checklist demo M-04

Buổi vấn đáp yêu cầu trình diễn tính năng và trả lời câu hỏi về kế hoạch, nên M-04 chỉ cần một lượt chạy tay theo bảng dưới trên máy sẽ dùng để demo. Mỗi mục đạt khi tính năng chạy được, chữ không bị cắt và không có thành phần UI đè lên nhau.

## Lượt chạy demo

| Bước | Màn hình / tính năng | Cần thấy | Kết quả |
| --- | --- | --- | --- |
| 1 | Main Menu | Logo, số Coins và mọi nút hiển thị đủ | Chưa chạy |
| 2 | Shop | Bốn tab, thẻ hero và cosmetic, giá, trạng thái sở hữu | Chưa chạy |
| 3 | Options, Credits | Bốn tab Options, danh sách phím không tràn khung, Credits đủ tên nhóm | Chưa chạy |
| 4 | Tutorial | Thẻ hướng dẫn hiện đúng bước và chuyển bước sau khi làm xong | Chưa chạy |
| 5 | Play Offline | Chọn level, hero, 1v1/2v2 và chỗ ngồi; bắt đầu trận | Chưa chạy |
| 6 | Trong trận | Lượt, thời gian, gió, Health, Energy và vũ khí cập nhật đúng; bắn phá được địa hình | Chưa chạy |
| 7 | Backpack, Crafting Book | Nhặt nguyên liệu, chế tạo và trang bị một vũ khí | Chưa chạy |
| 8 | Match Menu | Lớp nền tối phủ toàn bộ HUD; Resume, Options và Quit Match hoạt động | Chưa chạy |
| 9 | Kết thúc trận | Màn hình kết quả hiện đúng đội thắng và quay về menu | Chưa chạy |
| 10 | Ba level | Desert, Sea và Volcano đều tải được (dùng DEV MODE trong Editor) | Chưa chạy |
| 11 | Play Online | Đăng nhập hoặc chơi Guest, tạo phòng và vào trận cùng máy thứ hai | Chưa chạy |

Nếu server không sẵn sàng trong buổi vấn đáp, thay bước 11 bằng trận offline 2v2 và trình bày luồng online qua [kiến trúc online](../technical-design/architecture/online-architecture.md).

## Chuẩn bị câu hỏi về kế hoạch

| Chủ đề | Tài liệu mở sẵn |
| --- | --- |
| Kiến trúc và phân chia module | [architecture.md](../technical-design/architecture/architecture.md) |
| Design pattern đã dùng | [design-patterns.md](../technical-design/architecture/design-patterns.md) |
| Server, Nakama và đồng bộ trận | [online-architecture.md](../technical-design/architecture/online-architecture.md) |
| Nguồn và giấy phép asset | [third-party-licenses.md](../asset-list/third-party-licenses.md) |
| Tiến độ, milestone và phân công | GitHub Project "Scrappy Goblins — Development" |
