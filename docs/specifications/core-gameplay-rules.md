# Luật trận đấu, lượt và round

**DES-003**, bước 4.1, phiên bản `0.1.4`, cập nhật 11/12/2026

Luật soạn, Khoa và Khôi review. Các luật đã chốt được ghi bên dưới; những điểm chưa quyết định vẫn để **TBD**. Bản tài liệu chưa được nghiệm thu.

## Trận đấu và round

Một **lượt** là thời gian một đội được hành động, kèm phần chờ xử lý đạn và vật lý. Một **round** gồm hai lượt: đội A đi, sau đó đội B đi là xong một round.

| Nội dung | Luật đã chốt |
| --- | --- |
| 1v1 | Mỗi đội một người, mỗi người điều khiển một goblin |
| 2v2 | Mỗi đội hai người, mỗi người điều khiển một goblin; hai đồng đội cùng hành động khi đến lượt đội mình |
| Đội đi trước | Game chọn ngẫu nhiên một lần lúc bắt đầu trận, sau đó hai đội luân phiên |
| Số round | Tối đa 10 round, tương đương 20 lượt đội; không có round 11 |
| Thời gian hành động | Mỗi lượt đội tối đa 50 giây, dùng chung cho cả đội |
| Thời lượng mong muốn | Trung bình 10 phút, không tự kết thúc trận khi đủ 10 phút |

Trước khi bắt đầu, kiểm tra đội, người chơi, bản đồ và trạng thái sẵn sàng. Ghi lại đội và máu tối đa ban đầu của từng goblin để tính điểm cuối trận. Thời hạn chờ người chơi sẵn sàng chưa chốt.

Trận đi từ chờ sẵn sàng, sang thi đấu rồi kết thúc. Khi đã có kết quả chính thức, không nhận hành động gameplay mới. Online do Dedicated Server quyết định; Offline Practice dùng cùng luật nhưng xử lý ngay trên máy.

Nếu dùng hết 20 lượt, tổng thời gian hành động là **16 phút 40 giây**. Con số này chưa tính khởi tạo, chuẩn bị và chờ vật lý nên không phải giới hạn thời lượng cả trận. Trận có thể kết thúc sớm khi một đội bị loại, không cần chơi hết round đang dở.

## Một lượt diễn ra thế nào

Giữ chu trình **Plan → Act Together → Resolve → Hand Over**.

| Bước | Cách chơi |
| --- | --- |
| Plan: chuẩn bị | Xem tình hình chiến trường, không có đồng hồ đếm ngược riêng hoặc thêm thời gian hành động |
| Act Together: hành động | Đội đang có lượt được di chuyển và thực hiện hành động hợp lệ, tối đa 50 giây |
| Resolve: chờ xử lý | Ngừng nhận hành động mới, chờ đạn, sát thương, đẩy lùi và địa hình xử lý xong |
| Hand Over: chuyển lượt | Kiểm tra thắng thua; nếu trận tiếp tục thì chuyển sang đội kia |

### Khi nào ngừng hành động

| Trường hợp | Cách xử lý |
| --- | --- |
| 1v1 bấm kết thúc | Nếu yêu cầu được chấp nhận, ngừng hành động rồi vào Resolve |
| Một người trong 2v2 bấm kết thúc | Chỉ người đó dừng, đồng đội vẫn được chơi |
| Tất cả người còn sống trong đội đã kết thúc | Cả đội vào Resolve, không chờ người đã bị loại |
| Goblin bị loại | Không được hành động và không cần bấm kết thúc; nếu đội không còn ai hành động thì vào Resolve để xét kết quả |
| Hết 50 giây | Cả đội ngừng hành động và vào Resolve, dù còn người chưa bấm kết thúc |
| Không đủ Energy | Không thực hiện được hành động cần số Energy đó, nhưng không tự kết thúc lượt |

Người đã kết thúc không được hành động lại trong lượt đó. Game phải kiểm tra đúng người, đúng đội và đúng lượt; gửi lại cùng yêu cầu kết thúc không được xử lý thêm lần nữa. Trong 2v2 còn một goblin sống, lượt hành động của đội kết thúc khi người đó bấm kết thúc hoặc hết giờ. Phục hồi Energy thuộc bước 4.2.

### Chờ xử lý xong trước khi đổi đội

Đạn đã bắn và lực đẩy lùi vẫn tiếp tục dù người chơi đã ngừng hành động. Phải xử lý xong sát thương, chuyển động cần ổn định, thay đổi địa hình và vùng va chạm của địa hình, gọi là **collider**. Còn việc đang chờ hoặc có lỗi thì chưa được chuyển lượt.

Resolve được chờ tối đa **15 giây**, tính từ lúc cả đội ngừng hành động. Nếu xử lý xong sớm thì tiếp tục trận ngay. Nếu quá hạn hoặc Resolve gặp lỗi, dừng trận, báo lỗi kỹ thuật và cho về menu, **không tính thắng thua**. Không coi lỗi này là kết quả hòa hoặc Resolve thành công.

Mốc 15 giây là giá trị thử đã chốt cho prototype, cần kiểm tra với thời gian bay của đạn và tốc độ dựng collider trước khi giữ làm cấu hình chính thức.

## Xác định thắng thua

Chờ Resolve liên quan hoàn tất rồi mới xác định kết quả. Không tuyên bố thắng ngay khi goblin cuối của một đội vừa chết, vì đạn hoặc tác động còn lại có thể loại luôn đội kia.

| Kết quả sau Resolve | Quyết định |
| --- | --- |
| Một đội bị loại hết goblin, đội kia còn sống | Đội còn sống thắng |
| Hai đội cùng bị loại hết trong một Resolve | Hòa |
| Cả hai đội còn sống sau lượt thứ hai của round 10 | So sánh điểm máu dưới đây |
| Hai đội có cùng tỉ lệ máu cuối trận | Hòa |
| Resolve quá hạn hoặc gặp lỗi | Kết thúc vì lỗi kỹ thuật, không tính thắng thua |

```text
Điểm đội = Tổng máu còn lại / Tổng máu tối đa lúc bắt đầu trận
```

Đội có tỉ lệ cao hơn thắng. Goblin bị loại còn 0 máu, nhưng máu tối đa ban đầu của nó vẫn được tính ở mẫu số. Không thay mẫu số bằng máu tối đa về sau hoặc so sánh phần trăm đã làm tròn trên HUD. Game chỉ công bố kết quả chính thức một lần.

## Khi mất kết nối

Sau **10 giây mất liên lạc**, server xác nhận mất kết nối rồi cho bot điều khiển goblin còn sống của người đó. Đây là mất tín hiệu kết nối, không phải người chơi đứng yên hoặc không bấm nút. Bot chạy trên server, tuân theo cùng luật lượt và Energy.

Giữ nguyên goblin, đội, máu, tài nguyên và trạng thái đã kết thúc hành động. Bot không được đi thêm nếu người chơi đã kết thúc trong lượt đó, không điều khiển goblin đã bị loại và không chạy cùng lúc với điều khiển của người chơi.

| Tình huống | Cách xử lý đã chốt |
| --- | --- |
| Kết nối lại sau khi mất mạng | Xác minh đúng người và trận, đồng bộ dữ liệu rồi trả quyền điều khiển ở đầu lượt kế tiếp của đội mình; trước đó bot tiếp tục chơi |
| Chủ động bỏ trận | Bot chơi thay đến hết trận; người đã chọn bỏ trận không được vào lại trận đó |

Mốc 10 giây là giá trị thử, cần kiểm tra trên mạng thực tế. Khi trả quyền cho người chơi, ngừng điều khiển của bot trước để hai bên không cùng điều khiển một goblin.

## Phần còn cần kiểm tra

| Cần kiểm tra hoặc quyết định tiếp | Phụ trách |
| --- | --- |
| Kiểm chứng mốc Resolve 15 giây và luồng kết thúc vì lỗi | Khoa + Khôi, Luật review |
| Kiểm chứng mốc mất liên lạc 10 giây, bot tiếp quản và trả quyền đúng lượt | Khoa + Khôi |
| Chốt thời hạn chờ người chơi sẵn sàng trước trận | Luật + Khoa + Khôi |

Hỗ trợ đồng đội sau khi bị loại vẫn là ý tưởng chưa chốt, chưa thêm kỹ năng hoặc hành động tác động vào trận. Các giá trị thử đã có thể dùng để làm prototype, chưa phải kết quả kiểm chứng thực tế.

## Ghi chú cho phần code

Phần này chỉ chỉ ra dữ liệu và contract cần bổ sung cho DES-002, chưa sửa contract hay viết code.

| Phần liên quan | Cần cập nhật |
| --- | --- |
| MatchSetup, MatchConfig | Một goblin/người, giới hạn round/thời gian, chọn đội đi trước và lưu máu ban đầu |
| TurnState, TurnPhase | Đủ bốn bước của lượt; RoundNumber bắt đầu từ 1, chỉ tăng sau hai lượt hoàn tất nếu trận tiếp tục; mỗi lượt có TurnId riêng, giữ nguyên qua bốn bước |
| PlayerState và xử lý EndTurn | Một goblin/người, trạng thái kết thúc riêng theo lượt; người bị loại không nằm trong danh sách chờ kết thúc |
| Energy và kiểm tra hành động | Thiếu Energy chỉ từ chối hành động, không tự kết thúc lượt |
| ResolutionState | Thêm mốc chờ 15 giây, phân biệt hoàn tất với lỗi/quá hạn; kiểm tra collider theo đúng phiên bản địa hình, không chỉ dựa vào TerrainChanged |
| MatchResult, MatchOutcome | Thể hiện thắng, hòa và điểm máu; tách kết thúc vì lỗi kỹ thuật khỏi thắng/thua/hòa, không tự thêm tên enum |
| AI và ánh xạ người điều khiển | Bot tiếp quản sau 10 giây mất liên lạc, trả quyền ở đầu lượt kế tiếp sau kết nối lại; giữ nguyên state và chỉ một bên điều khiển goblin |
| Phiên tham gia trận | Phân biệt mất mạng với chủ động bỏ trận; người chủ động bỏ không được vào lại trận đó |

Giữ quyền sở hữu hiện tại: MOD-01 quyết định kết quả, MOD-02 giữ lượt và đồng hồ, MOD-03 theo dõi Resolve, Character giữ Health. Đồng hồ trên HUD chỉ hiển thị, không tự chuyển lượt.

Thiết kế MOD-16 và IAIController trước đây chỉ đề cập Offline Practice. Quyết định bot chơi thay khi mất kết nối mở rộng AI sang trận online; Khoa và Khôi cần cập nhật trách nhiệm, contract và luồng chuyển quyền điều khiển. Bước này chưa sửa các tài liệu đó hoặc triển khai bot.

Nguồn: *Scrappy Goblins Game Proposal.pdf*, mục 1.1–1.3 và 3.1, cùng quyết định mới đã chốt ở bước 4.1. Nếu khác đề xuất cũ thì dùng quyết định mới. Đối chiếu với [trách nhiệm module](../technical-design/module-responsibilities.md), [dữ liệu chung](../technical-design/shared-data-models.md) và [contract gameplay](../technical-design/gameplay-contracts.md).
