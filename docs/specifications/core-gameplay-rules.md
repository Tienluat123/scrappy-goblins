# Luật gameplay cốt lõi

**DES-003**, bước 4.1–4.5 và 4.7, phiên bản `0.7.0`, cập nhật 15/12/2026

**Trạng thái: Draft.** Luật soạn, Khoa và Khôi review. Luật đã chốt, baseline prototype và phần Provisional/TBD được phân biệt tại từng mục. Thông số theo [Game Data & Balance](game-data-balance.md); định nghĩa giao tiếp theo [Interface Contracts](../technical-design/contracts/interface-contracts.md).

## 4.1 Trận đấu, lượt và round

### 4.1.1 Trận đấu và round

Một **lượt** là thời gian một đội được hành động, kèm phần chờ xử lý đạn và vật lý. Một **round** gồm một lượt hoàn tất của mỗi đội. RoundNumber bắt đầu từ 1 và chỉ tăng sau hai lượt nếu trận tiếp tục. Mỗi lượt có TurnId riêng, giữ nguyên qua bốn pha.

| Nội dung | Luật đã chốt |
| --- | --- |
| 1v1 | Mỗi đội một người, mỗi người điều khiển một goblin |
| 2v2 | Mỗi đội hai người, mỗi người điều khiển một goblin; hai đồng đội cùng hành động khi đến lượt đội mình |
| Đội đi trước | Game chọn ngẫu nhiên một lần lúc bắt đầu trận, sau đó hai đội luân phiên |
| Số round | Tối đa Maximum Rounds trong Match Configuration; mỗi round có hai lượt đội |
| Thời gian hành động | Theo Team Turn Duration, dùng chung cho cả đội |
| Thời lượng mong muốn | Target Average Match Duration là mục tiêu trung bình, không phải hạn kết thúc trận |

Trước khi bắt đầu, kiểm tra đội, người chơi, bản đồ và trạng thái sẵn sàng. Ghi lại đội và máu tối đa ban đầu của từng goblin để tính điểm cuối trận. Thời hạn chờ sẵn sàng là Provisional trong [Match Configuration](game-data-balance.md#461-match-configuration).

Trận đi từ chờ sẵn sàng, sang thi đấu rồi kết thúc. Khi đã có kết quả chính thức, không nhận hành động gameplay mới. Online do Dedicated Server quyết định; Offline Practice dùng cùng luật nhưng xử lý ngay trên máy.

Trận có thể kết thúc sớm khi một đội bị loại, không cần chơi hết round đang dở. Tổng Act tối đa theo Match Configuration, khác với thời lượng cả trận.

### 4.1.2 Một lượt diễn ra thế nào

Giữ chu trình **Plan → Act Together → Resolve → Hand Over**.

| Bước | Cách chơi |
| --- | --- |
| Plan: chuẩn bị | Xem tình hình chiến trường, không có đồng hồ đếm ngược riêng hoặc thêm thời gian hành động |
| Act Together: hành động | Đội đang có lượt được di chuyển và thực hiện hành động hợp lệ, theo thời gian hành động cấu hình |
| Resolve: chờ xử lý | Ngừng nhận hành động mới, chờ đạn, sát thương, đẩy lùi và địa hình xử lý xong |
| Hand Over: chuyển lượt | Kiểm tra thắng thua; nếu trận tiếp tục thì chuyển sang đội kia |

### 4.1.3 Khi nào ngừng hành động

| Trường hợp | Cách xử lý |
| --- | --- |
| 1v1 bấm kết thúc | Nếu yêu cầu được chấp nhận, ngừng hành động rồi vào Resolve |
| Một người trong 2v2 bấm kết thúc | Chỉ người đó dừng, đồng đội vẫn được chơi |
| Tất cả người còn sống trong đội đã kết thúc | Cả đội vào Resolve, không chờ người đã bị loại |
| Goblin bị loại | Không được hành động và không cần bấm kết thúc; nếu đội không còn ai hành động thì vào Resolve để xét kết quả |
| Hết thời gian hành động | Cả đội ngừng hành động và vào Resolve, dù còn người chưa bấm kết thúc |
| Không đủ Energy | Không thực hiện được hành động cần số Energy đó, nhưng không tự kết thúc lượt |

Người đã kết thúc không được hành động lại trong lượt đó; quyền và retry theo Interface Contracts. Trong 2v2 còn một goblin sống, lượt hành động của đội kết thúc khi người đó bấm kết thúc hoặc hết giờ. Phục hồi Energy thuộc bước 4.2.

### 4.1.4 Chờ xử lý xong trước khi đổi đội

Đạn đã bắn và lực đẩy lùi vẫn tiếp tục dù người chơi đã ngừng hành động. Phải xử lý xong sát thương, chuyển động cần ổn định, thay đổi địa hình và vùng va chạm (**collider**) đúng phiên bản địa hình. Còn việc đang chờ hoặc có lỗi thì chưa được chuyển lượt.

Resolve dùng giới hạn cấu hình, tính từ lúc cả đội ngừng hành động. Nếu xử lý xong sớm thì tiếp tục trận ngay. Nếu quá hạn hoặc Resolve gặp lỗi, dừng trận, báo lỗi kỹ thuật và cho về menu, **không tính thắng thua**. Không coi lỗi này là kết quả hòa hoặc Resolve thành công.

Giới hạn Resolve là mốc thử ở [Match Configuration](game-data-balance.md#461-match-configuration), cần phù hợp thời gian bay của đạn và dựng collider.

### 4.1.5 Xác định thắng thua

Chờ Resolve liên quan hoàn tất rồi mới xác định kết quả. Không tuyên bố thắng ngay khi goblin cuối của một đội vừa chết, vì đạn hoặc tác động còn lại có thể loại luôn đội kia.

| Kết quả sau Resolve | Quyết định |
| --- | --- |
| Một đội bị loại hết goblin, đội kia còn sống | Đội còn sống thắng |
| Hai đội cùng bị loại hết trong một Resolve | Hòa |
| Cả hai đội còn sống sau lượt thứ hai của round cuối | So sánh điểm máu dưới đây |
| Hai đội có cùng tỉ lệ máu cuối trận | Hòa |
| Resolve quá hạn hoặc gặp lỗi | Kết thúc vì lỗi kỹ thuật, không tính thắng thua |

```text
Điểm đội = Tổng máu còn lại / Tổng máu tối đa lúc bắt đầu trận
```

Đội có tỉ lệ cao hơn thắng. Goblin bị loại còn 0 máu, nhưng máu tối đa ban đầu của nó vẫn được tính ở mẫu số. Không thay mẫu số bằng máu tối đa về sau hoặc so sánh phần trăm đã làm tròn trên HUD. So sánh bằng tích chéo số nguyên rộng: máu còn A × máu tối đa đầu trận B với máu còn B × máu tối đa đầu trận A; không dùng float equality. Game chỉ công bố kết quả chính thức một lần.

### 4.1.6 Khi mất kết nối

Sau thời hạn mất liên lạc ở [Match Configuration](game-data-balance.md#461-match-configuration), server xác nhận mất kết nối rồi cho bot điều khiển goblin còn sống của người đó. Đây là mất tín hiệu kết nối, không phải người chơi đứng yên hoặc không bấm nút. Bot chạy trên server, tuân theo cùng luật lượt và Energy.

Giữ nguyên goblin, đội, máu, tài nguyên và trạng thái đã kết thúc hành động. Bot không được đi thêm nếu người chơi đã kết thúc trong lượt đó, không điều khiển goblin đã bị loại và không chạy cùng lúc với điều khiển của người chơi.

| Tình huống | Cách xử lý đã chốt |
| --- | --- |
| Kết nối lại sau khi mất mạng | Xác minh đúng người và trận, đồng bộ dữ liệu rồi trả quyền điều khiển ở đầu lượt kế tiếp của đội mình; trước đó bot tiếp tục chơi |
| Chủ động bỏ trận | Bot chơi thay đến hết trận; người đã chọn bỏ trận không được vào lại trận đó |

Khi trả quyền, ngừng bot trước để chỉ một bên điều khiển goblin. **TBD:** mốc triển khai bot online. Hỗ trợ đồng đội sau khi bị loại chưa được chốt, không cấp hành động tác động trận từ ý tưởng này.

## 4.2 Nhân vật, di chuyển và Energy

Kỹ năng chi tiết ở 4.5; chỉ số và chi phí ở 4.6. Các luật TBD chưa được duyệt.

### 4.2.1 Nhân vật

Mỗi người điều khiển một goblin. Mỗi nhân vật có đúng một kỹ năng chủ động và một kỹ năng bị động. Cả bốn dùng chung hệ thống vũ khí.

### 4.2.2 Chỉ số nhân vật

Danh sách, vai trò, Health, Energy, tốc độ, lực nhảy, Mass và tham chiếu kỹ năng theo [Character Data](game-data-balance.md#462-character-data). Khác biệt chỉ số giữa bốn nhân vật vẫn là Provisional; CharacterId nhận diện loại nhân vật, EntityId nhận diện goblin trong trận.

### 4.2.3 Máu và bị loại

| Tình huống | Quy định |
| --- | --- |
| Máu ban đầu | Bắt đầu đầy Max Health theo cấu hình; giữ Max Health ban đầu để tính điểm ở 4.1 |
| Nhận sát thương | Combat tính sát thương, Character cập nhật máu hợp lệ rồi thông báo thay đổi |
| Máu về 0 | Bị loại ngay sau khi áp dụng damage: ngừng hành động, xử lý đồ rơi một lần theo 4.4.7; xét thắng/thua vẫn chờ Resolve |
| Rơi ngoài arena | Bị loại ngay khi rơi xuống vực bên ngoài arena; chỉ chạm hoặc vượt mép hai bên không tự tính là rơi xuống vực |
| Fall Damage | Có sát thương khi tiếp đất sau cú rơi; cách đo/ngưỡng/công thức là Provisional tại [4.6.9.4](game-data-balance.md#4694-fall-damage) |
| Tự hồi máu | Không tự hồi trong lượt hoặc giữa các lượt. Hồi Energy không hồi máu |
| Hồi sinh | Không hồi sinh trong trận. Goblin bị loại không hành động và không làm đội phải chờ kết thúc, theo 4.1 |

### 4.2.4 Di chuyển

| Tình huống | Quy định |
| --- | --- |
| A/D | Đi ngang tự do trong vùng arena có thể tới được khi có quyền và đủ Energy, không có bán kính di chuyển riêng |
| W | Nhảy một lần khi chạm đất và đủ Energy; không nhảy thêm trên không hoặc do giữ phím/gửi lại yêu cầu |
| Chỉnh hướng trên không | Cho phép điều khiển ngang khi còn quyền và đủ Energy. Mức lực và gia tốc để chốt ở 4.6/prototype |
| Thả phím | Ngừng điều khiển chủ động và phí tương ứng; không xóa trọng lực, vận tốc hoặc lực đẩy lùi. Cách giảm tốc còn TBD |
| Chạm đất | Được nhảy khi có bề mặt rắn đỡ phía dưới: Terrain, goblin, Shield Wall hoặc turret. Không tính trigger, tiếp xúc bên hông hoặc đầu |
| Va chạm | Giữ Player–Terrain và Player–Player, không xuyên địa hình rắn. Đẩy người, đi dốc và leo bậc cần thử bằng prototype |
| Mất quyền/hết Energy | Ngừng điều khiển chủ động khi hết lượt, người chơi đã kết thúc, goblin bị loại hoặc hết Energy |

Trọng lực, rơi, phản ứng va chạm và lực đẩy lùi vẫn hoạt động ngoài lượt và trong Resolve, không tốn Energy. Cho chỉnh hướng trên không không có nghĩa là tính phí cả phần chuyển động do vật lý.

### 4.2.5 Energy

| Nội dung | Quy định |
| --- | --- |
| Giới hạn | Energy riêng theo Max Energy ở 4.6, không dùng chung |
| Phục hồi | Goblin còn sống hồi đầy Max Energy ở đầu lượt đội mình, trước khi hành động, đúng một lần theo TurnId. Thông báo lặp hoặc đổi giữa người/bot không hồi thêm |
| Giữ lại/chia sẻ | Đặt lại thành Max Energy ở lượt mới, không cộng phần còn dư hoặc chuyển cho đồng đội. Hồi Energy không hồi sinh goblin |
| Phí di chuyển | Mức phí × thời gian di chuyển chủ động hợp lệ, tính theo thời gian mô phỏng, gồm cả chỉnh hướng trên không được phép. Mức phí thuộc DES-004 |
| Bị chặn hoàn toàn | Không tính phí đi; chuyển động do vật lý không chứng minh goblin đang tự đi |
| Hành động từng lần | Kiểm tra đủ phí rồi thực hiện và trừ phí nhất quán. Từ chối thì không trừ |
| Miễn phí | Ngắm, UI/camera và chuyển động do vật lý. Bắn, đào, chế tạo và kỹ năng có chi phí riêng ở 4.6 |
| Thiếu/hết Energy | Từ chối hành động không đủ phí, ngừng phần di chuyển không trả được. Vẫn cho thao tác miễn phí nếu được phép; không tự kết thúc hành động của người chơi hoặc lượt đội |
| Khởi tạo/kết thúc | Bắt đầu với Max Energy; EndTurn miễn phí và vẫn dùng được khi Energy bằng 0 |

Giữ phí lẻ trong lượt qua các bước mô phỏng, nhả phím, bị chặn hoặc đổi người điều khiển; đặt lại phần lẻ cùng ngân sách lượt mới. Không để Energy âm hoặc cho đi vượt phần đã trả phí. Đơn vị lưu/làm tròn theo đề xuất [EnergyAmount](../technical-design/contracts/shared-data-models.md#energyamount); xử lý bước đi cuối khi không đủ phí còn TBD.

### 4.2.6 Kiểm tra và trường hợp đặc biệt

Quyền hành động và gửi lại theo [validation/retry](../technical-design/contracts/interface-contracts.md#validation-và-error-handling). Di chuyển đang diễn ra cũng phải được kiểm tra quyền và phí; nhảy không hợp lệ không mất Energy.

Thả phím, mất focus hoặc UI nhận input thì dừng ý định di chuyển chủ động, không dừng vật lý. Input expiry và ngưỡng bị chặn còn TBD. Auto-fire tại hạn theo 4.3.3, tách khỏi thao tác hủy input.

### 4.2.7 Goblin Toss

Goblin Toss cho phép nhấc và ném đồng đội để hỗ trợ di chuyển, đưa đồng đội vào vị trí chiến thuật. Chỉ có trong **2v2**, ưu tiên **Low (thấp)**.

| Nội dung | Quy định bản đầu |
| --- | --- |
| Input | Người ném nhấn **G** để gửi đề nghị; đồng đội nhấn **G** để đồng ý. Sau khi hợp lệ thì nhấc và ném ngay, không có giai đoạn bế đi |
| Điều kiện | Cùng đội đang có lượt, cả hai còn sống, chưa kết thúc hành động, đang chạm đất và trong tầm cấu hình; không tham gia lần ném khác |
| Đồng ý | Bắt buộc người bị ném chấp nhận. Đề nghị hết hạn theo cấu hình nếu không được chấp nhận; chỉ một đề nghị đang chờ cho cặp đồng đội |
| Energy | Người ném trả phí cấu hình khi thực sự ném thành công; người bị ném không trả phí Goblin Toss |
| Tầm ném | Theo [thông số Goblin Toss](game-data-balance.md#4682-thông-số-goblin-toss); tầm thực tế phụ thuộc vật lý, địa hình và điều khiển trên không |
| Lực ném | Không nạp lực; dùng vận tốc/góc cấu hình theo hướng người ném quay mặt |

Khi đồng đội chấp nhận, kiểm tra lại điều kiện và Energy rồi mới trừ phí và ném một lần. Không đồng ý, hết hạn, hết lượt hoặc điều kiện không còn hợp lệ thì hủy đề nghị, không mất Energy. Không nhấc giữ đồng đội trong lúc đang chờ họ đồng ý; bot không tự chấp nhận đề nghị.

Giữ luật vật lý và điều khiển trên không ở 4.2.4. Chuyển động do cú ném không tiêu hao Energy của người bị ném; nếu họ tự chỉnh hướng thì tính phí theo 4.2.5. Khi tiếp đất vẫn áp dụng Fall Damage; rơi xuống vực ngoài arena bị loại ngay theo 4.2.3.

## 4.3 Chiến đấu, vũ khí và địa hình

Online do server quyết định kết quả; offline dùng cùng luật. Thuộc tính từng vũ khí và các profile Provisional nằm ở [Weapon Data](game-data-balance.md#465-weapon-data).

### 4.3.1 Thao tác chiến đấu

Bắt đầu nạp lực, bắn hoặc dùng vật phẩm chỉ khi goblin còn quyền hành động. Ngắm là thao tác miễn phí theo 4.2. Góc ngắm hướng về con trỏ chuột, kẹp trong giới hạn của vật phẩm; goblin luôn quay mặt về phía con trỏ, kể cả khi đang đi theo hướng ngược lại. Quay mặt không tốn Energy và chỉ áp dụng khi goblin còn quyền hành động.

Mỗi vật phẩm có một kiểu dùng. **Charged** cần góc và lực (Slingshot, Scrap Bomb). **Click** dùng ngay một lần, chỉ cần góc hoặc không cần gì (cận chiến, thả sentry). **Hold** đọc góc liên tục và có tác dụng suốt thời gian giữ (Shovel ở 4.3.8). Grapple Hook và Scrap Mine là vật phẩm Click.

| Thao tác | Input | Kết quả |
| --- | --- | --- |
| Chọn vật phẩm | Ô vũ khí trong Inventory hoặc phím 1–9 | Chọn vật phẩm mình đang sở hữu; phím số chọn vật phẩm ở vị trí tương ứng trong danh sách Inventory |
| Ngắm | Di chuyển chuột | Góc theo con trỏ trong giới hạn của vật phẩm |
| Khóa góc | F | Bật/tắt khóa góc: bỏ qua vị trí con trỏ cho tới khi tắt; nhấn chuột vẫn hoạt động như bình thường |
| Bắt đầu ngắm (Charged) | Nhấn chuột trái | Bắt đầu nạp; thanh lực tăng từ 0% lên 100%, giảm về 0% rồi lặp lại |
| Bắn (Charged) | Nhấn chuột trái lần nữa | Gửi yêu cầu bắn cùng ChargeId với góc đang chọn; authority tính lực, không lấy lực Client làm kết quả |
| Dùng (Click) | Nhấn chuột trái | Dùng vật phẩm một lần theo góc hiện tại |
| Dùng (Hold) | Giữ chuột trái | Dùng liên tục theo góc mới nhất cho tới khi thả |
| Hủy | Chuột phải | Hủy lần nạp đang có, không bắn và không trừ Energy |

Chạm 100% thì thanh lực đi xuống, chạm 0% thì đi lên. Đầy lực không tự bắn và không đứng yên ở mức tối đa. Giới hạn góc, tốc độ thanh lực và miền lực bắn theo 4.6; cách đo từ thời điểm bắt đầu/hủy nạp cần review contract.

Đổi vũ khí thành công, EndTurn được chấp nhận, chuột phải, mở menu chặn điều khiển hoặc mất focus thì hủy nạp, không bắn và không trừ Energy. Nạp lại bắt đầu từ đầu. Input canceled không phải lần nhấn bắn. Hết giờ đội vẫn xử lý riêng theo 4.3.3, trước khi tắt input vì chuyển pha.

### 4.3.2 Một phát bắn diễn ra thế nào

1. Người chơi chọn vũ khí trong Inventory, nhấn chuột trái để bắt đầu ngắm theo con trỏ và nạp lực.
2. Khi nhấn chuột trái lần nữa, Client gửi yêu cầu bắn cùng ChargeId và góc đang chọn; góc/lực preview chỉ để đối chiếu, không phải kết quả chính thức.
3. Authority tính lực từ clock nạp của mình, dùng góc hợp lệ mới nhất và kiểm tra quyền, vũ khí, giới hạn cùng Energy; không lấy power do Client khai làm lực chính thức.
4. Hợp lệ thì server trừ phí và tạo đạn một lần. Nếu bị từ chối, không tạo đạn và không trừ Energy.
5. Đạn bay, va chạm rồi mới áp dụng sát thương, đẩy lùi hoặc phá đất theo tác dụng của vũ khí.

Đang nạp chưa mất Energy; phí chỉ áp dụng khi phát bắn được chấp nhận. Retry theo Interface Contracts.

### 4.3.3 Hết giờ khi đang nạp lực

| Khi hết thời gian hành động | Kết quả |
| --- | --- |
| Đang nạp, còn sống, chưa kết thúc và đủ điều kiện bắn | Tự bắn với lực hiện tại |
| Đang nạp nhưng thiếu Energy hoặc không hợp lệ | Không bắn, không trừ phí |
| Không nạp lực, đã bị loại hoặc đã kết thúc hành động | Không tạo phát bắn tự động |

Server ngừng nhận hành động mới, kiểm tra phát bắn đang nạp tại đúng mốc hết giờ rồi vào Resolve. Việc kiểm tra này phải giữ các điều kiện ở 4.3.2, không bỏ qua kiểm tra vũ khí, người điều khiển hoặc Energy.

Một lần nạp lực chỉ được bắn một lần: nếu lần nhấn bắn trùng lúc hết giờ, chỉ xử lý một phát. Vật phẩm Hold không bao giờ tự bắn: hết giờ thì dừng giữ, phần đã dùng trước deadline vẫn giữ nguyên. Phản hồi sau đó dùng kết quả đã chốt hoặc báo từ chối, không bắn lại. Đây không phải thời gian cộng thêm để người chơi tiếp tục hành động; không đặt lại timer Resolve ở 4.1.

Tại deadline, authority chụp các lần nạp còn hợp lệ trước khi mô phỏng phát bắn nào. Xét từng goblin theo PlayerId tăng dần; mỗi người dùng Energy riêng, cả hai phát hợp lệ được tạo trước bước vật lý tiếp theo. Lực lấy từ thời gian nạp trên authority, góc lấy từ mẫu hợp lệ mới nhất authority đã nhận trước deadline; không chờ packet đến trễ hoặc lấy preview Client làm kết quả. Yêu cầu kết thúc/hủy đã được chấp nhận trước deadline loại lần nạp đó khỏi danh sách.

### 4.3.4 Vũ khí

| Nhóm | Ý nghĩa |
| --- | --- |
| Basic Weapons | Slingshot, Grapple Hook và Shovel, có sẵn đầu trận theo 4.4 |
| Light Weapons | Nhóm vũ khí thông thường, dễ tiếp cận |
| Heavy Weapons | Nhóm thiên về hiệu ứng mạnh hơn; yêu cầu nhận/chế tạo và chi phí cụ thể ở 4.4/4.6 |

| Tình huống | Quy định |
| --- | --- |
| Nhặt hoặc chế tạo được vũ khí | Giữ đến hết trận |
| Bắn | Không mất vũ khí hoặc giảm số vũ khí sở hữu |
| Sang lượt hoặc round mới | Vẫn giữ vũ khí |
| Dùng lại | Không giới hạn số lần riêng, nhưng mỗi lần vẫn phải đủ Energy và điều kiện sử dụng |
| Đổi vũ khí | Chọn giữa các vũ khí đang sở hữu; chỉ vũ khí đang chọn được dùng cho yêu cầu bắn mới |
| Đạn của vũ khí cũ còn bay | Giữ nguồn bắn và thông số lúc tạo, không đổi theo lựa chọn mới |

Không giới hạn mỗi goblin chỉ bắn một lần mỗi lượt. Số vũ khí sở hữu không phải số lần bắn; bản luật hiện tại không có độ bền, kho đạn hoặc thao tác nạp đạn.

Phân nhóm và 12 profile vũ khí nằm tại [Weapon Data](game-data-balance.md#465-weapon-data). Các tác dụng bổ sung được ghi Provisional tại profile tương ứng.

### 4.3.5 Vòng đời và va chạm của đạn

| Bước | Cách xử lý |
| --- | --- |
| Tạo đạn | Server tạo từ vũ khí, nguồn bắn, góc và lực đã được chấp nhận |
| Bay | Mô phỏng Physics 2D, áp dụng gió nếu loại đạn chịu ảnh hưởng |
| Va chạm | Kiểm tra mục tiêu chạm phải rồi xử lý tác động của loại đạn đó |
| Nổ nếu có | Xét các mục tiêu trong vùng nổ để gây sát thương, đẩy lùi và phá đất |
| Vào zone dọn đạn, ra vùng mô phỏng ở hai bên hoặc đáy (phía trên không giới hạn), hoặc hết thời gian sống | Xóa đạn, không tự nổ hoặc gây tác động chỉ vì bị dọn |
| Kết thúc | Xóa đạn sau khi hoàn tất, không áp dụng lại hiệu ứng đã xử lý |

Đạn đang bay tiếp tục trong Resolve theo 4.1.4. Mỗi projectile chỉ xử lý tác động cuối một lần; hai viên khác nhau có tác động riêng.

Phản ứng với Player, Terrain, Boss, Meteor, trigger, loot và rương theo [Projectile Interactions](../game-design/projectile-interactions.md).

Đặt **Projectile Cleanup Zone dưới map**, ngoài khu vực chơi, để xóa đạn rơi vào đó. Zone chỉ xử lý projectile, không chặn hoặc làm đạn nổ; hủy luôn fuse/tác động chưa xảy ra của đạn đã xóa. Đây là vùng dọn đạn, khác biên loại goblin khi rơi xuống vực. Ra giới hạn vùng mô phỏng hoặc hết lifetime vẫn là cách dọn dự phòng theo cấu hình arena. Mốc lifetime cụ thể nằm ở 4.6.9. Đạn có fuse hoặc mốc tách riêng vẫn thực hiện tác dụng đã hẹn nếu còn trong vùng mô phỏng; dọn dự phòng không tạo thêm vụ nổ hoặc bom con. Một đạn đã ra vùng mô phỏng chỉ được dọn.

### 4.3.6 Sát thương và đẩy lùi

Khi một vụ nổ xảy ra, game xét mục tiêu trong vùng ảnh hưởng. Mục tiêu càng xa tâm nổ thì nhận ít sát thương hơn. Người bắn hoặc đồng đội đứng trong vùng cũng có thể trúng đòn.

| Loại tác động | Quy định |
| --- | --- |
| Trúng trực tiếp | Gây sát thương trực tiếp nếu vũ khí có tác dụng này |
| Trong vùng nổ | Nhận sát thương của vụ nổ nếu đủ điều kiện bị tác động |
| Xa tâm nổ | Sát thương giảm theo khoảng cách; công thức ở 4.6, chưa chốt dạng tuyến tính |
| Trúng người bắn | Có Self Damage, tức người bắn cũng có thể mất máu |
| Trúng đồng đội | Có Friendly Fire, tức đồng đội cũng có thể mất máu |

| Quy tắc | Cách xử lý |
| --- | --- |
| Đạn nổ trúng người | Chỉ tính sát thương nổ, không cộng thêm damage va chạm mặc định |
| Đạn chỉ trúng trực tiếp | Tính damage trực tiếp theo vũ khí, không áp dụng công thức vùng nổ |
| Điểm đo khoảng cách | Điểm gần tâm nổ nhất trên collider nhận damage; nhiều collider của một goblin vẫn là một mục tiêu cho cùng tác động |
| Đất/tường chắn | Chặn damage nổ và lực hút/đẩy khi chắn đường từ tâm tác động tới điểm nhận; không tính chính collider của mục tiêu là vật che |
| Thứ tự phá đất | Kiểm tra chỗ chắn trên địa hình/tường trước tác động đó, sau đó mới áp dụng damage và phá hủy; vật chắn vỡ không làm cùng vụ nổ xuyên tiếp |

Không tự tính hai lần cho cùng mục tiêu do nhận trùng thông báo. Nhiều viên shotgun hoặc bom con là các tác động riêng theo cấu hình vũ khí. Công thức giảm damage, làm tròn và hệ số vẫn ở 4.6.

| Đẩy lùi | Quy định |
| --- | --- |
| Hướng | Provisional: hướng đẩy/hút theo [Physics Configuration](game-data-balance.md#469-physics-configuration) |
| Mức lực | Lấy từ thông số vũ khí; thay đổi do kỹ năng thuộc 4.5 |
| Energy | Không tiêu hao Energy của người bị đẩy |
| Ngoài lượt | Vẫn xảy ra khi người bị đẩy không có quyền hành động |
| Rơi xuống vực | Có thể khiến goblin bị loại theo 4.2; vượt mép trái/phải tự nó không gây loại |
| Tiếp đất | Áp dụng Fall Damage theo 4.2.3, kể cả cú rơi do đẩy lùi |

Combat tính tác động, Character cập nhật máu, Movement áp dụng lực và Terrain phá đất. Chỉ thông báo sát thương đã áp dụng sau khi Character xác nhận; Client và hiệu ứng hình ảnh không tự trừ máu. Health về 0 thì loại theo 4.2.3, còn kết quả trận chờ Resolve.

### 4.3.7 Phá địa hình

| Tình huống | Kết quả |
| --- | --- |
| Vùng đất được phép phá | Nổ hoặc đào có thể loại bỏ phần đất trong vùng tác động |
| Vùng không được phép phá | Giữ nguyên phần đất đó |
| Sang lượt hoặc round | Phần đất đã mất không tự mọc lại |
| Nhiều vụ nổ cùng vùng | Áp dụng lên phần đất còn lại, không tạo lại đất hoặc làm hỏng dữ liệu |

Quy trình cập nhật:

1. Server kiểm tra yêu cầu và vùng được phép phá; nếu là đào, kiểm tra thêm quyền và chi phí.
2. Xóa phần đất hợp lệ trong mask, tức dữ liệu hình dạng đất, và theo dõi phiên bản thay đổi.
3. Dựng lại collider, tức vùng va chạm, ở phần bị ảnh hưởng để khớp đất còn lại.
4. Đồng bộ dữ liệu về Client theo đúng phiên bản; thiếu bản nền thì lấy lại dữ liệu, không áp dụng thay đổi trên nền sai.
5. Vật lý tiếp tục theo địa hình mới, goblin mất đất đỡ tiếp tục rơi; Resolve chờ collider đúng phiên bản trước khi chuyển lượt.

Đất dưới chân mất thì goblin rơi. Khoảng trống đủ lớn cho goblin và đạn đi qua; vùng đã mất đất không được còn collider vô hình. Lỗi/quá hạn Resolve theo 4.1. Thời điểm phát TerrainChanged so với dựng collider vẫn cần chốt trong DES-002.

### 4.3.8 Đào

Đào là vật phẩm Shovel trong Inventory của mỗi goblin, dùng kiểu Hold ở 4.3.1.

| Nội dung | Quy định |
| --- | --- |
| Input | Chọn Shovel, giữ chuột trái; thả hoặc chuột phải để dừng |
| Quyền | Goblin còn sống, đang có quyền hành động và chưa kết thúc |
| Chi phí | Trừ Energy liên tục khi đang giữ, theo cấu hình Shovel ở 4.6; phải đủ phí cho ít nhất một nhịp đào mới bắt đầu |
| Mục tiêu | Phần đất được phép phá trong phạm vi đào hợp lệ, theo góc ngắm mới nhất authority nhận được |
| Hợp lệ | Mỗi nhịp đào loại bỏ vùng đất tương ứng, cập nhật mask/collider như 4.3.7; phí và thay đổi của nhịp đó phải nhất quán |
| Không hợp lệ | Nhịp đó không đào và không trừ phí; goblin vẫn tiếp tục giữ |
| Hết Energy, mất quyền hoặc hết giờ | Dừng giữ, không trừ thêm |
| Scrap | Có thể phát hiện tài nguyên; quy tắc nhận và cấp Scrap thuộc 4.4 |

Mỗi nhịp đào từ điểm ra đào của goblin tới khoảng cách cố định trong 4.6.9.5; kiểm tra đoạn tới mục tiêu để không đào xuyên đất bất hoại hoặc tường. Tầm, bán kính và độ dài nhịp vẫn là thông số prototype; đào không trực tiếp cộng nguyên liệu.

## 4.4 Kho đồ, chế tạo và loot

Luật dưới đây là **baseline prototype**. Online do server xác nhận, offline dùng cùng luật. Danh mục, công thức và lượng/tỷ lệ thưởng đặt tại [4.6.4–4.6.7](game-data-balance.md#464-material-data), không giữ thêm một bảng giá riêng ở đây.

### 4.4.1 Kho đồ

| Nội dung | Quy định |
| --- | --- |
| Chủ sở hữu | Mỗi goblin giữ số lượng từng MaterialId và các WeaponId đã sở hữu |
| Đầu trận | Có Slingshot, Grapple Hook, Shovel và 0 mỗi nguyên liệu |
| Sức chứa | Không đặt giới hạn số nguyên liệu hoặc số loại vũ khí khác nhau cho bản đầu |
| Cùng loại | Nguyên liệu cộng số lượng; vũ khí mỗi loại một bản, không phải số phát bắn |
| Chuyển lượt/round | Giữ nguyên liệu và vũ khí còn lại |
| Trận mới | Khởi tạo lại kho, không mang từ trận trước |
| Chia sẻ | Không có thao tác chủ động chuyển/thả nguyên liệu hoặc vũ khí cho đồng đội |
| Bị loại | Rơi toàn bộ nguyên liệu và vũ khí ngoài bộ Basic, không được nhận loot tiếp |

Scrap là **Metal Scrap (MAT-01)**. B mở Backpack, C mở Crafting Book theo input hiện có. Inventory giữ sở hữu, Weapon giữ lựa chọn đang dùng; UI không sửa kho. Danh mục và nguồn nguyên liệu theo 4.6.4.

### 4.4.2 Công thức chế tạo

| Thông tin | Quy định |
| --- | --- |
| Recipe ID | Nhận diện công thức, mã lưu chính thức cần review schema |
| Output Weapon | Một trong 11 món không phải Basic, thành phần cố định theo 4.6.6 |
| Materials | Danh sách MaterialId và số lượng nguyên dương của từng thành phần |
| Energy Cost | Mốc thử chung tại 4.6.6, trả riêng với phí bắn |
| Chế tạo trùng | Từ chối nếu đã sở hữu WeaponId đầu ra |
| Hiệu lực | Hoàn thành tức thì, được chọn và sử dụng ngay trong lượt hiện tại |

Không random lại công thức hoặc chỉ số trên mỗi khẩu. Magnetic Collector không giảm chi phí craft.

### 4.4.3 Chế tạo diễn ra thế nào

1. Người chơi chọn công thức từ Crafting Book; Client gửi mã công thức, không tự khai giá.
2. Nơi có quyền xử lý xác minh trận, goblin, đội/giai đoạn, người còn sống và chưa kết thúc hành động.
3. Kiểm tra kho hiện tại: chưa có vũ khí đầu ra, đủ tất cả thành phần và Energy.
4. Trừ toàn bộ nguyên liệu, trừ Energy và cấp vũ khí trong **một giao dịch**; một phần thất bại thì không thay đổi bất kỳ phần nào.
5. Trả kết quả đã xác nhận. Gửi lại cùng yêu cầu trả kết quả cũ, không craft hoặc tính phí lần nữa.

Thời gian phản hồi mạng không phải thời gian chế tạo. Chưa rõ kết quả thì Client giữ trạng thái chờ, không tự hoàn tiền hoặc tạo thêm yêu cầu cho cùng thao tác. Hai yêu cầu craft cùng loại phải kiểm tra lại khi commit, tránh cấp hoặc tính phí hai lần.

### 4.4.4 Nguyên liệu trên bản đồ

| Tình huống | Cách xử lý |
| --- | --- |
| Goblin sống vào tầm nhặt | Tự nhận nguyên liệu, không bấm phím hoặc trả Energy |
| Ngoài lượt/đã kết thúc hành động | Vẫn nhặt được do tiếp xúc thụ động; không mở quyền di chuyển hoặc hành động chủ động |
| Magnetic Collector | Chỉ tăng tầm Metal Scrap của Tinkerer; bán kính ở 4.6.7.5, không có lực hút vật lý |
| Đào/phá đất | Làm lộ Metal Scrap của điểm tài nguyên hữu hạn; không cộng trực tiếp mỗi nhịp đào hoặc thử lại thưởng vì đào lại cùng điểm |
| Goblin bị loại | Không nhận đồ vừa rơi hoặc nhận loot khác |
| Nhiều người nhận cùng nhịp | Xét goblin đủ điều kiện gần nhất; bằng khoảng cách thì EntityId nhỏ hơn được nhận. Một nguồn chỉ có một người nhận |

Mất đất đỡ thì loot tiếp tục vật lý, không tự đưa vào kho. Khoảng cách nhận đo từ tâm collider goblin tới nguồn. Các nguồn chọn gói nguyên liệu khi xuất hiện; nhặt muộn, kết nối lại hoặc nhận trùng thông báo không bốc lại hoặc cộng thêm. Số lượng theo từng MaterialId, Metal Scrap không đồng thời được cộng ở hai nguồn dữ liệu.

### 4.4.5 Supply Crate

| Nội dung | Quy định |
| --- | --- |
| Xuất hiện | Đầu mỗi round: 1 rương trong 1v1, 2 rương trong 2v2; điểm đất hợp lệ theo 4.6.7.5 |
| Phần thưởng | Metal Scrap, một Light và gói nguyên liệu bổ sung theo giai đoạn ở 4.6.7 |
| Mở nguyên vẹn | E trong tầm tương tác, cần có quyền hành động; trao thưởng nguyên vẹn cho người mở |
| Bị phá | Tạo loot đã chọn một lần, không tự cấp cho người bắn phá |
| Chưa mở | Chủ ý giữ tích lại qua round; tổng sinh tối đa 10 rương trong 1v1, 20 trong 2v2 qua 10 round. Không tự xóa hoặc sinh bù vì rương chưa mở; gói nguyên liệu không tăng tỷ lệ khi mở muộn |
| Mở/phá đồng thời | Chỉ một kết quả được ghi nhận, không phát hai bộ thưởng |

Vũ khí chọn khi xử lý mở/phá hợp lệ, theo tập ở 4.6.7.4. Sau khi đã có kết quả, gửi lại không chọn lại. Rương đã mở không tạo thêm bộ thưởng nếu hình rương sau đó bị phá. Nếu cấp thưởng lỗi giữa chừng, không báo đã nhận hoàn tất hoặc để nguồn có thể cấp trùng phần đã trao.

### 4.4.6 Gold Chest

| Nội dung | Quy định |
| --- | --- |
| Xuất hiện | Một rương có sẵn đầu trận tại vị trí trung tâm hợp lệ |
| Phần thưởng | Metal Scrap, một Heavy và gói bổ sung ở 4.6.7; dùng tỷ lệ round 1 cho gói nguyên liệu |
| Mở | E khi đến gần, còn quyền hành động và chưa kết thúc; người mở hợp lệ nhận thưởng |
| Đạn bắn trúng | Đi xuyên Gold Chest; bỏ qua collider rương trong xử lý impact. Không phá, mở hoặc kích nổ vì chạm rương |
| Chưa mở/đã trao | Giữ qua round; chỉ trao một lần, không tăng tỷ lệ nguyên liệu khi giữ đến cuối trận |

Nếu đã sở hữu đủ nhóm Heavy thì phần vũ khí đổi thành lượng Metal Scrap đã định ở 4.6.7.4. Không tự thêm tác động bất lợi quanh rương.

### 4.4.7 Đồ rơi khi bị loại

Bị loại trên arena thì rơi 100% số lượng từng nguyên liệu và mỗi vũ khí ngoài Slingshot/Grapple Hook/Shovel một bản. Rơi xuống vực thì không tạo loot; xóa kho nguồn cùng lần bị loại, không chuyển đồ về chỗ an toàn. Tạo một gói cho mỗi MaterialId với số lượng đang có; không cần sinh từng đơn vị thành một đối tượng. Ghi nhận lần bị loại và chuyển đồ khỏi kho gốc cùng việc tạo loot, không phát lại cùng nguồn.

Đồng đội và đối thủ đều được nhận: nguyên liệu tự nhặt, vũ khí cần E và quyền hành động. Vũ khí rơi đã sở hữu được đổi thành Metal Scrap theo nhóm ở 4.6.7.4, không thêm bản sao. Đồ rơi xuống vực bị dọn, không hoàn tài nguyên hoặc chuyển tới nơi an toàn.

## 4.5 Kỹ năng và môi trường

Tác dụng đã chốt và phần Provisional/TBD được phân biệt dưới đây. Thông số và profile đề xuất theo [Ability Data](game-data-balance.md#463-ability-data) và [Environmental Events](game-data-balance.md#4610-environmental-events).

### 4.5.1 Quy tắc kỹ năng

| Nội dung | Quy định |
| --- | --- |
| Chủ động | Dùng Q; cần còn sống, đang có quyền hành động, chưa kết thúc, đủ chi phí và còn lượt dùng |
| Giới hạn | Mỗi kỹ năng chủ động có số lần dùng tối đa trong một trận; không hồi lượt dùng chỉ vì sang round, đổi người/bot hoặc kết nối lại |
| Thời hạn thực thể | Tường, turret, mìn và keo dùng số lượt đội, tính cả lượt tạo; hết sau Resolve của lượt cuối, trước Hand Over. Không dùng số round để ưu tiên đội đi trước |
| Bị động | Hoạt động theo điều kiện của kỹ năng, không trực tiếp trừ Energy |
| Chấp nhận | Trừ chi phí và lượt dùng nhất quán khi kích hoạt thành công |
| Từ chối/gửi lại | Không mất tài nguyên hoặc lượt dùng khi bị từ chối; yêu cầu lặp không tạo thêm hiệu ứng |
| Quyền xử lý | Server áp dụng hiệu ứng online; offline dùng cùng luật. Không tự sửa state của module khác |

Mìn và keo ở đây là thực thể/vùng hiệu ứng do Scrap Mine và Glue Bomb tạo ra, không phải kỹ năng nhân vật mới. Vòng đời, kích hoạt và tác dụng theo [Special Behavior](game-data-balance.md#4652-special-behavior).

### 4.5.2 Bruiser

| Loại | Kỹ năng | Nội dung |
| --- | --- | --- |
| Chủ động | Shield Wall (tên tạm) | Tạo một bức tường cố định tại chỗ đặt, phía trước Bruiser, để chắn đạn; khi tường còn tồn tại, kích hoạt lại để thu tường |
| Bị động | Heavy Body | Giảm mức knockback Bruiser nhận; hệ số thuộc 4.6 |

| Quy tắc tường | Cách xử lý |
| --- | --- |
| Đặt | Một tường/goblin, cố định trên đất hợp lệ phía trước; không chồng người hoặc vật rắn |
| Chặn đạn | Chặn cả hai phía, kể cả đạn đồng đội; đạn nảy được nảy, Drill Rocket nổ tại tường, Saw Disc dừng |
| Bị phá | Có Health; nhận damage hợp lệ, hết Health thì gỡ tường một lần. Tường không phải đất để đào xuyên |
| Thu lại | Chỉ khi chủ còn quyền hành động; miễn Energy và không mất lượt dùng mới, kể cả đã hết lần tạo. Không hoàn phí/lượt tạo cũ |
| Kết thúc | Thu, bị phá, hết thời hạn cấu hình hoặc chủ bị loại thì gỡ tường; tạo lại vẫn trả phí/lượt mới |
| Ngoài lượt | Tường vẫn chắn đạn; không cần gỡ tường để kết thúc Resolve |

Heavy Body giảm lực đẩy/hút từ combat, không giảm Goblin Toss hoặc chuyển động Drill Rush; không tự thêm máu hay đổi Mass. Health, kích thước, thời hạn và hệ số ở 4.6 vẫn là thông số prototype.

### 4.5.3 Tinkerer

| Loại | Kỹ năng | Nội dung |
| --- | --- | --- |
| Chủ động | Scrap Turret | Ném một ụ súng như ném vũ khí, đáp xuống đâu dựng ở đó; ụ súng tự tấn công địch trong tầm, kể cả ngoài lượt của Tinkerer |
| Bị động | Magnetic Collector | Tăng phạm vi tự nhặt Scrap qua hệ thống Loot/Inventory; không cộng cùng vật phẩm hai lần |

Magnetic Collector tăng tầm nhặt Metal Scrap, không giảm chi phí chế tạo, không hút vật lý hoặc mở rộng sang nhặt vũ khí/mở rương.

| Quy tắc turret | Cách xử lý |
| --- | --- |
| Triển khai | Ném theo góc ngắm; dựng tại chỗ chạm đất đứng được, không chồng người/vật rắn, không thì nảy tiếp. Không tìm được chỗ đứng thì mất, không hoàn phí; một turret/goblin, từ chối ném thêm khi cái cũ đang bay hoặc còn tồn tại |
| Chọn mục tiêu | Địch còn sống hoặc Decoy địch gần nhất trong tầm và không bị vật rắn chắn; bằng khoảng cách thì dùng EntityId để phân xử ổn định |
| Tàng hình | Không tự phát hiện hoặc ngắm Sneak đang Vanish |
| Tấn công | Bắn trong Act của cả hai đội; không bắt đầu phát mới trong Resolve |
| Bị phá | Có Health, nhận damage hợp lệ và bị gỡ khi hết Health |
| Kết thúc | Hết thời hạn cấu hình hoặc chủ bị loại thì gỡ turret; đạn đã bắn vẫn xử lý, không hoàn phí/lượt dùng |

Tầm, damage, Health, thời hạn và giới hạn nhịp bắn ở 4.6 vẫn là thông số prototype.

### 4.5.4 Sneak

| Loại | Kỹ năng | Nội dung |
| --- | --- | --- |
| Chủ động | Vanish | Tàng hình tạm thời; tấn công không làm mất tàng hình |
| Bị động | Decoy | Mỗi lần Vanish thành công tạo một bản sao đứng yên tại vị trí cũ; không cần kích hoạt hoặc trả Energy riêng |

| Quy tắc | Cách xử lý |
| --- | --- |
| Ai thấy Sneak | Chủ/đồng đội thấy viền mờ; địch không thấy goblin, tên hoặc thanh máu. Server không gửi vị trí/trạng thái riêng đang ẩn cho phía địch |
| Nhận/gây damage | Không làm mất Vanish; đạn, vụ nổ và hiệu ứng bắn vẫn hiện, không miễn damage. Client không dùng hiệu ứng để nhận thêm state ẩn |
| Phản hồi trúng Sneak | Khi đạn/nổ của đối thủ làm Sneak đang Vanish mất máu, server xác nhận rồi báo cho đội tấn công: hiện dấu **!** ngắn tại điểm tác động được công bố. Không bám theo Sneak, không hiện nhân vật, tên, Health hoặc số damage; không kết thúc hay kéo dài Vanish. Không phát khi chỉ bắn hụt hoặc chưa gây damage |
| Va chạm khi tàng hình | Giữ nguyên Player–Player với cả đối thủ và đồng đội; vẫn có thể cản đường hoặc làm bề mặt đỡ để nhảy. Đây là dấu vết vật lý được chấp nhận, không cấp thêm state ẩn cho Client. Không có đi xuyên hoặc bước tách chồng riêng khi hiện lại vì collider không bị tắt |
| Kết thúc Vanish | Hết thời hạn cấu hình hoặc Sneak bị loại; không kích hoạt lại/cộng dồn khi còn hiệu lực |
| Decoy | Hiện cho cả hai đội, không di chuyển, không gây damage hoặc cản đường goblin; nhận đạn/nổ như mục tiêu và được turret địch chọn |
| Kết thúc Decoy | Bị phá, Vanish hết hoặc chủ bị loại thì xóa; không sinh lượt, loot hay điểm thưởng |

Health của Decoy, thời hạn Vanish và thời gian dấu ! theo 4.6. Dấu ! là phản hồi được phép lộ tại một điểm cố định, không phải cập nhật vị trí Sneak; gửi lại cùng tác động không tạo thêm dấu. Luật lọc state, hiện lại và kết nối lại theo [Networking Contracts](../technical-design/contracts/networking-backend-contracts.md); encoding và cơ chế đồng bộ cụ thể cần kiểm chứng trước khi triển khai.

### 4.5.5 Digger

| Loại | Kỹ năng | Nội dung |
| --- | --- | --- |
| Chủ động | Drill Rush | Lao theo hướng ngắm, khoan thành đường hầm; gặp vùng đất không thể phá thì dừng |
| Bị động | Hidden Treasure | Có cơ hội làm rơi thêm Metal Scrap khi Dig/Drill Rush của Digger lần đầu làm lộ một điểm Scrap hữu hạn |

Drill Rush chỉ bắt đầu khi chạm đất; dừng ở đất không thể phá, tường hoặc goblin khác, không gây damage tiếp xúc. Mất quyền hành động thì dừng phần lao chủ động, giữ vật lý/Fall Damage; không hoàn phí lần đã bắt đầu hợp lệ và không tính thêm phí Movement.

Mỗi điểm Scrap chỉ xét Hidden Treasure một lần trên authority; đào lại hoặc gửi lại yêu cầu không bốc lại. Thưởng rơi thành loot, không tự cộng Inventory; quyền nhặt theo 4.4. Tỉ lệ, lượng thưởng và thông số Drill Rush ở 4.6 vẫn là thông số prototype.

Nếu có hiệu ứng tạo Scrap, Loot vẫn phải cấp qua Inventory và chống cấp trùng. Không mặc định mỗi lần đào đều được thêm tài nguyên hoặc được phá vùng đất không thể phá.

### 4.5.6 Gió

Gió có hướng và cường độ, do server cập nhật **một lần khi bắt đầu mỗi round**. Giữ cùng giá trị qua cả hai lượt đội và Resolve của round đó; không đổi lại khi chỉ chuyển đội.

Gió tác động lên loại đạn chịu ảnh hưởng theo 4.3 và được hiển thị trên HUD. Miền giá trị và cách chọn gió thuộc 4.6; gửi lại thông báo round không được chọn gió lần nữa.

### 4.5.7 Boss nhỏ

| Nội dung | Quy định |
| --- | --- |
| Hoạt động | Đến theo nhiều đợt, mỗi đợt nhiều con rơi xuống chỗ ngẫu nhiên gần người chơi, giai đoạn cuối thì lượt nào cũng rơi thêm; mỗi con có Health riêng, có thể bị tiêu diệt; đi bộ đuổi theo goblin gần nhất |
| Tự hủy | Áp sát goblin hoặc đến hạn cấu hình thì phát nổ nếu chưa bị diệt; có thể gây damage goblin, lực đẩy và phá đất theo [Small Boss Data](game-data-balance.md#46102-boss-nhỏ) |
| Bị diệt trước hạn | Luôn nổ ngay tại chỗ, dù đã cháy ngòi hay chưa; hủy lần tự nổ đã hẹn, không kích hoạt lại từ timer cũ |
| Phần thưởng | Tiêu diệt boss nhỏ thưởng Scrap một lần; lượng thưởng thuộc 4.6 |

Tấn công, chọn mục tiêu và mốc đếm round là Provisional tại 4.6.10.2. Khi bị diệt, gói thưởng rơi tại vị trí boss theo 4.6.7; không tự cấp cho người gây đòn cuối hoặc cả đội. Boss tự nổ không phát thưởng.

### 4.5.8 Boss lớn

Boss lớn và sạt lở là **hai sự kiện riêng**. Đào và phá địa hình bằng vũ khí ở 4.3 vẫn giữ nguyên.

| Nội dung | Quy định |
| --- | --- |
| Health | Có máu riêng, người chơi có thể tấn công và tiêu diệt |
| Tấn công | Tung chiêu đánh người chơi, có cảnh báo trước khi đòn đánh xảy ra |
| Chưa chốt | Chiêu cụ thể, kiểu cảnh báo, mục tiêu và việc chiêu có phá đất hay không |

Lịch xuất hiện, máu, sát thương và thời gian báo trước là Provisional tại 4.6; phần thưởng khi bị diệt theo 4.6.7. Không tự áp dụng bộ đếm tự nổ của boss nhỏ cho boss lớn khi chưa có quyết định.

### 4.5.9 Meteor Rain

Cảnh báo vùng bị thiên thạch tấn công **trước một round**: báo ở round N thì tác động ở round N+1. Khi rơi, xử lý sát thương và phá đất theo loại sự kiện, qua Combat và Terrain.

Vị trí, số đợt và thông số thuộc 4.6. Trận đã kết thúc thì không kích hoạt đợt mới; không mở round vượt Maximum Rounds chỉ để hoàn thành một cảnh báo còn chờ.

### 4.5.10 Power Ring

Power Ring là vòng nằm **trên không**. Viên đạn bay qua vòng được cường hóa. Vòng không chặn hoặc làm đạn nổ chỉ vì đi qua.

Hiệu ứng cụ thể, cộng dồn và hệ số là Provisional tại [Power Ring](game-data-balance.md#46106-power-ring).

### 4.5.11 Sạt lở

Sạt lở làm sụp một phần địa hình, tồn tại riêng với boss lớn. Server cập nhật mask/collider qua Terrain; goblin mất đất đỡ tiếp tục rơi và phần đất đã sụp không tự phục hồi.

Vùng sụp, thời điểm và cảnh báo còn cần chốt. **Đề xuất:** báo trước vùng nguy hiểm để người chơi kịp đổi vị trí; chưa tự gán thời gian báo trước như Meteor Rain.

### 4.5.12 Concept màn và lịch sự kiện

| | Màn 1: Sa mạc | Màn 2: Biển | Màn 3: Núi lửa |
| --- | --- | --- | --- |
| Concept | Bãi phế liệu bị cát vùi | Nghĩa địa tàu đắm | Hang ổ của rồng robot |
| Địa hình | Ba khối núi nhiều đỉnh, trong lòng có hầm rẽ nhánh, chân ngập cát lún. Bàn tay, đầu và lồng ngực của một robot khổng lồ bị chôn nối các khối và không phá được; có bốn đảo bay nhỏ | Ba rạn san hô nhiều đỉnh, trong lòng có hầm rẽ nhánh; giữa là nước. Con tàu gãy đôi và xúc tu bạch tuộc nối các rạn; xúc tu và sống tàu không phá được | Khối núi lớn nhiều đỉnh với ba tầng ống dung nham, đối diện là dãy núi thấp hơn; nối bằng cầu xương rồng không phá được, phía trên có đảo đá treo xích |
| Đất | Cát tơi, vụ nổ khoét hố rộng hơn | Bình thường | Đá cứng, vụ nổ khoét hố hẹp hơn |
| Boss | Thùng nổ biết đi (boss nhỏ) | Bạch tuộc | Rồng robot (boss lớn) |
| Thời tiết suốt trận | Gió cát, cuối trận thành bão cát | Mưa bão, nước dâng | Dung nham phun và rơi (Meteor Rain) |
| Sự kiện riêng | Sụt cát (sạt lở) | Không có | Không có |

Địa hình không cần đối xứng. Hai bên có cùng số điểm đồ và quãng đường tới đồ gần bằng nhau, xem [4.6.4](game-data-balance.md#464-material-data). Độ cứng của đất chỉ đổi hố do vụ nổ, không đổi cách đào hay damage.

Mỗi màn có **một thời tiết riêng, có từ round 1 và mạnh dần** qua ba mức: nhẹ, vừa, mạnh. Boss và sự kiện riêng xuất hiện theo lịch cố định trên nền thời tiết đó; Power Ring có ở cả ba màn. Số round và thông số là **Provisional** tại [Environmental Events](game-data-balance.md#4610-environmental-events). Gió và Supply Crate giữ tần suất riêng.

**Gió cát** càng mạnh thì goblin đi bộ càng chậm và mất máu càng nhiều; gió nhẹ chỉ làm chậm một chút, không mất máu. Máu chỉ trừ khi lượt của đội mình kết thúc, cho goblin không núp gió. HUD báo gió từ đầu round; mức cuối là bão cát, báo trước một round. Núp gió là đứng sau vật chắn ở phía gió thổi tới hoặc ở trong hầm; gió đổi hướng thì phải tìm chỗ núp khác, và vật chắn bị bắn vỡ thì hết che. Goblin khác và đạn không che được gió. HUD cho biết goblin đang được che hay không. Chỉ tính lượt của đội mình để đội nào cũng có một lượt tìm chỗ núp sau khi gió đổi. Hết máu thì bị loại theo 4.2.3. Mưa, sấm chớp, tro và rung màn hình chỉ để nhìn.

**Nước dâng** lên theo từng bậc và báo trước một round bằng vạch mực nước sắp tới; nước dâng ở đầu round và chỉ gây mất máu từ lần dâng đầu tiên. Goblin đứng trong nước vẫn đi, nhảy và bắn bình thường nhưng mất máu khi lượt của đội mình kết thúc, giống gió cát; lên chỗ khô trước lúc đó thì không mất. Hết máu thì bị loại theo 4.2.3. Khoảng nước sâu giữa các rạn không có đất để đứng: goblin chìm tới vực và bị loại như ở các màn khác. Nước không bao giờ ngập hết chỗ đứng của một đội.

**Dung nham rơi** dùng luật Meteor Rain, số viên mỗi round tăng dần và ngừng khi rồng xuất hiện, để hai mối nguy không chồng lên nhau.

### 4.5.13 Resolve và kết quả trận

Kỹ năng/sự kiện không khởi động mới sau khi trận kết thúc. Xử lý tác động và kết quả theo 4.1; terrain persistence theo 4.3.7.

Boss, ụ súng, tường chắn hoặc vùng hiệu ứng còn tồn tại không bắt buộc phải chết/hết hạn mới chuyển lượt. Boss/turret không bắt đầu đòn mới trong Resolve. Đạn, fuse, vụ nổ và chuỗi tác động đã khởi phát trong Act vẫn xử lý xong; tự nổ đã đến hạn khi đóng Act được đưa vào Resolve đúng một lần. Giữ nguyên deadline Resolve ở 4.1, không đặt lại vì đòn mới; quá hạn xử lý như lỗi kỹ thuật. Chuyển lượt sau đó mới mở lại lịch tấn công, không dồn các phát đã bị tạm ngừng.

## 4.7 Tiến trình ngoài trận

Tiến trình ngoài trận gồm Coins, tướng đã sở hữu và cosmetic. Nó không đổi luật trong trận: tướng mua được có cùng chỉ số và kỹ năng như ở 4.5, cosmetic chỉ đổi hình. Số liệu theo [Economy Data](game-data-balance.md#4612-economy-data). Mục này đánh số 4.7 vì 4.6 là bộ dữ liệu DES-004.

### 4.7.1 Coins

Ví Coins thuộc tài khoản và do Nakama quản lý. Chỉ server cộng hoặc trừ Coins; Client hiển thị số dư Nakama trả về và không gửi số dư lên. Shop chỉ dùng được khi đã đăng nhập online. Coins không bao giờ âm và không quy đổi thành vật phẩm trong trận.

Khi trận online kết thúc với kết quả thắng, thua hoặc hòa, Dedicated Server báo kết quả chính thức và Nakama cộng thưởng đúng một lần cho mỗi người chơi:

```text
Thưởng = Thưởng theo kết quả × Lượt tự điều khiển / Lượt còn sống   (làm tròn xuống)
```

Lượt còn sống là số lượt của đội mình mà goblin của người đó còn sống khi lượt bắt đầu. Lượt tự điều khiển là các lượt trong số đó mà bot không điều khiển goblin lúc nào. Lượt bot chơi thay sau khi mất kết nối bị trừ, lượt sau khi goblin bị loại không bị tính. Nếu goblin bị loại trước lượt đầu tiên của đội thì nhận đủ thưởng theo kết quả. Người vẫn kết nối nhưng đứng yên vẫn được tính đủ lượt, giống cách 4.1.6 tách mất kết nối khỏi đứng yên.

Người chủ động bỏ trận nhận 0 Coins; đồng đội vẫn nhận thưởng theo kết quả trận và tỉ lệ của mình. Trận kết thúc vì lỗi kỹ thuật hoặc bị hủy không cho Coins.

Offline Practice (hot-seat) không cho Coins. Trận online mà chỉ một đội có người chơi, đội kia toàn AI do host thêm, cũng không cho Coins. Tutorial cho thưởng Tutorial một lần mỗi tài khoản, Nakama giữ cờ đã nhận. Hoàn thành Tutorial khi offline thì Client ghi lại và nhận thưởng ở lần đăng nhập kế tiếp; tài khoản đã nhận rồi thì yêu cầu bị từ chối. Đây là khai báo từ Client nên chỉ giới hạn ở một lần thưởng.

### 4.7.2 Tướng

Mọi tài khoản mới sở hữu sẵn Tinkerer và Bruiser. Sneak và Digger mở khóa bằng Coins trong shop; đã mua thì sở hữu vĩnh viễn. Danh sách tướng sở hữu lấy từ Nakama. Khi chọn tướng, tướng chưa sở hữu hiện ở trạng thái khóa kèm giá và không chọn được. Trong Offline Practice, mọi ghế hot-seat chỉ chọn được tướng tài khoản đang đăng nhập sở hữu; Client giữ bản sao lần đồng bộ gần nhất để chơi offline, chưa từng đồng bộ thì chỉ có hai tướng mặc định. AI dùng được cả bốn tướng, không cần mua.

Ở bản prototype, Dedicated Server tin lựa chọn tướng mà Client gửi lên. Kiểm tra quyền sở hữu tại server thuộc admission có credential (BE-003).

### 4.7.3 Cosmetic

Shop bán skin, mũ và bia mộ. Mỗi người trang bị tối đa một món mỗi loại; món đang trang bị hiện trong trận cho mọi người chơi. Mua một món đã sở hữu bị từ chối và không trừ Coins.
