# Quy tắc tương tác của đạn

Nguồn ban đầu: quyết định nhóm ngày 10/12/2026; cập nhật hiện hành theo Core Rules 4.3.

Quy tắc va chạm của projectile. Damage, lifetime và dọn đạn theo [Core Rules 4.3](../specifications/core-gameplay-rules.md#43-chiến-đấu-vũ-khí-và-địa-hình).

## Phản ứng khi chạm mục tiêu

| Mục tiêu | Phản ứng đã thống nhất |
| --- | --- |
| Player | Tiếp xúc collider rắn có thể kích hoạt va chạm hoặc nổ; luật gây sát thương đồng đội được quy định riêng |
| Terrain | Va chạm hoặc nổ, việc phá địa hình tuân theo luật vũ khí và gameplay |
| Đạn khác | Đi xuyên qua, tắt va chạm Projectile–Projectile |
| Thân Boss | Va chạm hoặc nổ khi chạm collider rắn của Boss |
| Meteor dạng vật thể | Va chạm hoặc nổ khi chạm collider rắn; quy tắc ban đầu chưa yêu cầu phá hủy Meteor |
| Vùng hiệu ứng như Power Ring | Đi xuyên trigger, không nổ chỉ vì đi vào vùng |
| Supply Crate | Có thể bị phá và rơi vật phẩm, mỗi thùng chỉ được thả loot một lần |
| Gold Chest | Đạn đi xuyên; không impact, nổ, phá hoặc mở do chạm rương. Người chơi đến gần và tương tác để lấy vật phẩm |
| Scrap hoặc loot nhặt được | Đi xuyên qua, không va chạm trực tiếp với Pickup |
| Biên arena | Cho phép tiếp xúc để xử lý thời gian tồn tại hoặc dọn đạn sau này |

## Phân biệt collider và vùng hiệu ứng

Gold Chest được bảo vệ vẫn cho phép vụ nổ tác động tới địa hình hoặc người chơi gần đó. Bộ lọc impact bỏ qua collider Gold Chest để đạn đi xuyên; không được bỏ toàn bộ hiệu ứng nổ gần rương chỉ để bảo vệ rương. Matrix bật Projectile–Interactable cho cả Supply Crate và Gold Chest, component và bộ lọc collider sẽ xử lý khác biệt này.

Tương tự, Projectile–Hazard được bật để đạn chạm thân Boss hoặc Meteor. Handler va chạm phải lọc hoặc bỏ qua trigger của vùng hiệu ứng, tránh xử lý nổ với mọi collider hay trigger gặp phải.

## Quyền xử lý và chống lặp

Mỗi viên đạn chỉ xử lý một lần nổ, kể cả khi nhận nhiều callback va chạm trong cùng bước vật lý. Match server có quyền quyết định kết quả va chạm, sát thương, thay đổi địa hình và loot rơi từ thùng; hiệu ứng trên Client phản ánh kết quả đó. Cách triển khai và tiêu chí kiểm thử thuộc các task combat, environment, interactable và networking.
