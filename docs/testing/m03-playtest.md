# Nghiệm thu M-03 và chơi thử

**TEST-002**, cả nhóm thực hiện tại [task #64](https://github.com/Tienluat123/scrappy-goblins/issues/64)

Trạng thái: **chưa thực hiện**. Các bảng kết quả để trống cho tới khi có trận chơi thật.

## Điều kiện bắt đầu

- Các task phụ thuộc trong #64 đã merge vào `develop`. Crafting (#48), loot (#47), tướng (#49) và giao diện chế tạo (#57) không nằm trong danh sách đó nhưng cũng bắt buộc, vì nội dung chơi thử cần chúng.
- Server và client được build từ cùng một commit. Không đổi bản build giữa các buổi; nếu phải sửa lỗi chặn thì ghi commit mới và chơi lại mục bị ảnh hưởng.
- Nhóm đã chơi trọn một trận trên bản build đó trước khi mời người ngoài.

| Thông tin | Giá trị |
| --- | --- |
| Commit | |
| Server và thể thức | |
| Client và hệ điều hành | |
| Ngày kiểm tra | |

## Phần A: nhóm kiểm tra từng màn

Mỗi màn chơi một trận 2v2 online tới khi có kết quả. Ba thành viên cần mượn thêm một người hoặc một máy để đủ bốn ghế. Lịch sự kiện đối chiếu theo [4.6.10.1](../specifications/game-data-balance.md#46101-lịch-theo-màn-trong-10-round), công thức theo [4.6.6.2](../specifications/game-data-balance.md#4662-mười-công-thức-bổ-sung).

Ghi **Đạt**, **Lỗi #số issue** hoặc **Chưa gặp**. Không ghi Đạt cho nội dung trận đó chưa diễn ra.

| Nội dung cần thấy | Sa mạc | Biển | Núi lửa |
| --- | --- | --- | --- |
| Trận kết thúc, bốn client hiện cùng kết quả | | | |
| Nhặt nguyên liệu, mở Supply Crate và Gold Chest | | | |
| Chế tạo một vũ khí rồi bắn ngay trong lượt đó | | | |
| Bị loại trên đất thì rơi đồ, người khác nhặt được | | | |
| Mỗi tướng dùng kỹ năng ít nhất một lần | | | |
| Power Ring xuất hiện đúng round | | | |
| Sự kiện riêng của màn diễn ra đúng lịch, có cảnh báo trước | | | |
| Boss của màn (Biển không có) | | Không áp dụng | |
| Địa hình bị phá giống nhau trên bốn client | | | |

Trận nào kết thúc trước round 8 thì chưa thấy áp lực cuối trận. Khi đó chơi thêm một trận và tránh bắn nhau sớm để đi tới round 10.

Các nội dung sau chỉ cần kiểm tra một lần, ở màn bất kỳ.

| Nội dung | Kết quả |
| --- | --- |
| Một người mất kết nối: bot chơi thay, kết nối lại thì nhận quyền ở lượt kế tiếp của đội | |
| Coins được cộng một lần sau trận; mua và trang bị một món, món đó hiện trong trận sau | |
| Offline Practice với AI đi tới kết quả | |
| Thoát giữa trận offline rồi chơi tiếp từ checkpoint | |
| Tutorial đi hết và giữ tiến độ sau khi mở lại game | |
| Đổi phím trong trận có hiệu lực ngay và còn sau khi mở lại game | |

## Phần B: chơi thử với người ngoài nhóm

Mời ít nhất năm người chưa từng chơi game này. Mỗi buổi khoảng 25 phút, chừa thêm 15 phút phòng khi phải chơi trận thứ hai. Có một thành viên dẫn và ghi chép. Chỉ ghi mã N1–N5, không ghi tên hoặc thông tin cá nhân.

### Cách dẫn

Đọc nguyên văn phần mở đầu, để mọi người nhận cùng thông tin:

> Đây là game bắn theo lượt, hai đội goblin dùng phế liệu để đánh nhau. Tụi mình đang kiểm tra game chứ không kiểm tra bạn, nên bí chỗ nào cứ nói ra chỗ đó. Trong lúc chơi mình sẽ không chỉ cách làm. Bạn có thể dừng bất cứ lúc nào.

1. Cho người chơi đi qua Tutorial (khoảng 8 phút).
2. Cho chơi một trận (khoảng 12 phút). Lần lượt giao ba việc bên dưới và không nói phím nào.
3. Phát phiếu hỏi (khoảng 5 phút).

| Việc giao | Tính là làm được khi |
| --- | --- |
| "Bạn thử đi sang chỗ khác." | Tự đi và nhảy tới nơi mình muốn trong lượt |
| "Bạn thử bắn đối thủ." | Tự ngắm, nạp lực và bắn được một phát; không cần trúng |
| "Bạn thử chế một vũ khí mới." | Tự mở Crafting Book và chế xong một món khi đủ nguyên liệu |

**Không cần giúp** nghĩa là người dẫn không gợi ý bằng lời hoặc tay. Gợi ý của chính game, gồm Tutorial và chữ trên màn hình, không tính là giúp. Sau hai phút chưa làm được thì ghi **Cần giúp**, chỉ cách làm rồi chơi tiếp.

Nếu hết trận mà chưa đủ nguyên liệu thì chơi thêm một trận. Vẫn không đủ thì ghi **Không có cơ hội**, không tính người đó vào tỉ lệ 4/5 và mời thêm một người thay. Đồng thời ghi lại thành góp ý cân bằng, vì nguyên liệu có thể đang quá hiếm.

### Phiếu hỏi

Câu 1–4 chấm từ 1 (rất tệ) tới 5 (rất tốt).

1. Di chuyển và nhảy có dễ điều khiển không?
2. Ngắm và bắn có dễ hiểu không?
3. Tìm nguyên liệu và chế vũ khí có dễ hiểu không?
4. Trận đấu có vui không?
5. Lúc nào bạn thấy bí hoặc khó chịu nhất?
6. Bạn thích điều gì nhất?
7. Bạn có muốn chơi thêm một trận không? Vì sao?

### Kết quả

Ghi **Tự làm**, **Cần giúp** hoặc **Không có cơ hội**.

| Người chơi | Màn | Di chuyển | Bắn | Chế tạo | Tự làm cả ba |
| --- | --- | --- | --- | --- | --- |
| N1 | | | | | |
| N2 | | | | | |
| N3 | | | | | |
| N4 | | | | | |
| N5 | | | | | |

| Người chơi | Điểm di chuyển | Điểm bắn | Điểm chế tạo | Điểm vui | Muốn chơi tiếp | Chỗ bí nhất |
| --- | --- | --- | --- | --- | --- | --- |
| N1 | | | | | | |
| N2 | | | | | | |
| N3 | | | | | | |
| N4 | | | | | | |
| N5 | | | | | | |

## Lỗi và góp ý cân bằng

Mỗi lỗi là một GitHub Issue có liên kết tới #64, ghi commit, màn, round và cách lặp lại. Góp ý cân bằng ghi số người gặp và thông số liên quan; chưa đổi số liệu chỉ vì một người nói.

| Mức | Khi nào | Xử lý |
| --- | --- | --- |
| P0 | Không vào được trận, trận treo, crash, kết quả các máy khác nhau, mất Coins hoặc dữ liệu | Phải sửa trước khi đóng #64 |
| P1 | Một tính năng sai luật nhưng trận vẫn đi tới kết quả | Nhóm quyết định sửa ngay hay chuyển M-04 |
| P2 | Hình, chữ, âm thanh, cảm giác chơi | Chuyển M-04 |

## Điều kiện đóng #64

| Điều kiện | Kết quả |
| --- | --- |
| Cả ba màn có một trận 2v2 đầy đủ | |
| Ít nhất năm người chơi thử có đủ cơ hội làm cả ba việc, có điểm số | |
| Ít nhất 4/5 người tự làm được cả ba việc; nếu đông hơn thì ít nhất 80%. Không tính người **Không có cơ hội** | |
| Không còn P0 đang mở trong phạm vi M-03 | |
| Lỗi và góp ý đã thành issue và liên kết với #64 | |
