# Cách các module trao đổi trong Scrappy Goblins

**DES-002**, phiên bản `0.2.4`, trạng thái **Draft**

Luật, Khoa và Khôi cùng review

Cập nhật ngày 11/12/2026 tại [task #9](https://github.com/Tienluat123/scrappy-goblins/issues/9)

## Phạm vi

Khoa viết gameplay, Khôi làm mạng và Luật làm UI, nên cả ba cần thống nhất mỗi hành động gửi thông tin gì, ai nhận và trả kết quả thế nào, những quy ước này gọi là **Interface Contracts**

Trách nhiệm module theo [DES-001](architecture.md), định nghĩa field và kiểu dữ liệu theo [Shared Data Models bước 3.4](shared-data-models.md). DES-001 đã hoàn thành; nhóm đã xác nhận hướng xử lý tại [Review bước 3.8](architecture-review.md). Các schema/chữ ký chưa đầy đủ vẫn cần hoàn thiện trước phần code phụ thuộc, luật gameplay chờ [DES-003](https://github.com/Tienluat123/scrappy-goblins/issues/10); phần chưa quyết định tiếp tục ghi **TBD**.

## Ví dụ khi nhấn bắn

Khi bạn nhấn bắn, game trên máy bạn (**Client**) gửi thông tin trận, goblin, vũ khí và cách ngắm để server kiểm tra

![Firing Request Sequence: Client gửi yêu cầu, server kiểm tra rồi tạo đạn và trừ Energy nếu hợp lệ, trả kết quả và state cho UI, từ chối thì không đổi gameplay state.](../assets/diagrams/firing-sequence.svg)

Sơ đồ minh họa một yêu cầu bắn mới, chưa quy định thứ tự đến của gói phản hồi và đồng bộ qua mạng

| Thông tin | Ý nghĩa |
| --- | --- |
| `matchId` | Mã trận đấu |
| `actorId` | Mã goblin muốn hành động, thuộc nhóm mã đối tượng `EntityId` |
| `turnId` | Mã lượt để nhận ra yêu cầu mới đến sau khi lượt đã đổi |
| `requestId` | Mã yêu cầu, giữ nguyên khi phải gửi lại |
| `type` | Hành động muốn làm, ở đây là `Fire` |
| `payload` | Thông tin riêng của hành động, với bắn là vũ khí, góc và lực |

Ví dụ JSON ghi tên và giá trị để nhóm review, chưa chốt cách gửi qua Netcode for GameObjects (NGO)

```json
{
  "matchId": "match-demo",
  "requestId": "req-17",
  "turnId": "turn-3",
  "actorId": "goblin-a",
  "type": "Fire",
  "payload": { "weaponId": "weapon-demo", "aimDegrees": 45, "power01": 0.65 }
}
```

Có thể đọc là goblin A muốn bắn vũ khí minh họa ở góc 45 độ trong lượt 3, với lực `0.65` trên thang `0` đến `1`, các số chỉ để minh họa và cách kiểm tra nạp lực vẫn TBD

Kiểu ID và đơn vị đề xuất nằm trong [bảng dữ liệu chung](shared-data-models.md), phần nối với Nakama/NGO do Khôi quản lý. Các ID trong JSON là giá trị minh họa để review, chưa chốt kiểu C# hoặc định dạng mạng

## Server kiểm tra và trả kết quả

Server tạo `CommandContext` từ người gửi và quyền điều khiển đã xác thực, kiểm tra lượt, trạng thái goblin, tham số và tài nguyên khi áp dụng. Chi phí, damage, phần thưởng và thời gian mô phỏng do server tính, không dùng kết quả Client tự khai

`CommandResult` trả mã yêu cầu, `Accepted` hoặc `Rejected` và lỗi nếu có, hai nhánh xử lý thể hiện trong hình trên

Thiếu Energy thì không tạo đạn hay trừ tài nguyên, `matchRevision` là phiên bản trạng thái trận để đối chiếu cũ và mới

```json
{
  "matchId": "match-demo",
  "requestId": "req-17",
  "status": "Rejected",
  "error": "InsufficientEnergy",
  "matchRevision": 41
}
```

Yêu cầu hợp lệ `req-18` nhận `Accepted`, trạng thái gameplay vẫn lấy từ server

```json
{
  "matchId": "match-demo",
  "requestId": "req-18",
  "status": "Accepted",
  "matchRevision": 42
}
```

| Trường hợp từ chối | Lỗi đề xuất |
| --- | --- |
| Chưa xác thực, sai trận hoặc không có quyền điều khiển | `Unauthorized` |
| Đối tượng không tồn tại, tham số không hữu hạn hoặc ngoài miền cho phép | `InvalidTarget`, `InvalidArgument` |
| Yêu cầu mới sai lượt, sai đội hoặc giai đoạn không cho hành động | `StaleTurn`, `ActionNotAllowed` |
| Thiếu Energy, Scrap hoặc vật phẩm | `InsufficientEnergy`, `InsufficientMaterials`, `ItemUnavailable` |
| Công thức hoặc kỹ năng chưa mở hay không được phép dùng | `RecipeUnavailable`, `AbilityUnavailable` |
| Loot đã có người nhận hoặc cùng mã yêu cầu nhưng khác nội dung | `LootUnavailable`, `RequestConflict` |

Nếu server đã bắn nhưng phản hồi chưa tới, Client gửi lại cùng `requestId` để server trả kết quả cũ, tránh tạo thêm đạn và trừ Energy lần nữa. Đề xuất nhận diện bằng `(MatchId, EntityId, RequestId)`, tra kết quả sau khi xác thực người gửi nhưng trước khi kiểm tra lượt/tài nguyên hiện tại

Cùng mã và cùng nội dung trả kết quả đã lưu, đổi nội dung thì trả `RequestConflict`. Kết quả được giữ suốt match kể cả kết nối lại, chưa nhận phản hồi thì Client giữ trạng thái chờ, không tự hoàn tiền hoặc tạo yêu cầu mới cho cùng hành động

## Các luồng trao đổi cần thống nhất

Khi đạn trúng goblin, Projectile phát hiện va chạm rồi phối hợp Combat, Character, Movement và Terrain theo ranh giới DES-001, bảng này chỉ ghi đầu vào và kết quả cần trao đổi

| Luồng | Bên nhận và dữ liệu gửi vào | Kết quả |
| --- | --- | --- |
| `MoveInput` | Movement nhận `matchId`, `actorId`, `turnId`, `inputSequence`, `axis` | Cập nhật chuyển động, phối hợp Energy áp dụng chi phí theo luật |
| `Jump` | Movement nhận các mã trận, goblin, lượt và yêu cầu | Nhảy nếu hợp lệ, phối hợp Energy |
| `Fire` | Weapon & Projectile nhận các mã chung và `weaponId`, `aimDegrees`, `power01` | Tạo đạn, áp dụng chi phí qua Energy |
| `ResolveImpact` | Combat và các module liên quan nhận `projectileId`, mục tiêu, điểm va chạm do server tạo | Character cập nhật Health, Movement áp dụng knockback, Terrain đổi địa hình, mỗi projectile chỉ nổ một lần |
| `Craft` | Crafting nhận các mã chung và mã công thức `recipeId` | Inventory đổi Scrap/vật phẩm, Energy áp dụng chi phí từ cấu hình server |
| `CollectLoot` | Loot nhận các mã chung và `lootId` từ tương tác đã xác minh | Nhận một lần rồi cấp qua Inventory |
| `UseAbility` | Ability nhận các mã chung và `abilityId`, dữ liệu mục tiêu/ngắm còn TBD | Gọi các module sở hữu dữ liệu liên quan để áp dụng hiệu ứng |
| AI và Environment | Gửi yêu cầu offline hoặc sự kiện hệ thống qua cùng ranh giới xử lý | AI vẫn kiểm tra luật và Energy, Environment dùng quyền hệ thống |

Craft và nhận loot phải hoàn tất như một hành động thống nhất, thất bại thì không trừ hoặc cấp một phần tài nguyên. Hai đồng đội được hành động cùng lượt nhưng mỗi goblin dùng Energy riêng

Di chuyển liên tục đánh số mẫu bằng `inputSequence` để mẫu cũ không ghi đè mẫu mới, còn nhảy dùng `RequestId` như bắn. Khi mất input hoặc rời giai đoạn điều khiển phải dừng áp dụng ý định di chuyển cũ, server vẫn mô phỏng đạn và knockback trong giai đoạn chờ chuyển lượt gọi là **Resolve**

Luật projectile, crate và chest giữ theo [quyết định đã chốt](../game-design/projectile-interactions.md), còn quyền quyết định gameplay online ở Dedicated Server, Offline Practice dùng cùng luật qua mô phỏng cục bộ mà không bắt buộc đăng nhập hoặc kết nối NGO/Nakama

## Dữ liệu trả về Client và UI

Sau khi bắn, gói thông tin server xác nhận như vị trí đạn và Energy còn lại gọi là `StateUpdate`. Khi vào trận hoặc kết nối lại, Client nhận bản trạng thái đầy đủ gọi là **baseline** trước rồi mới áp dụng thay đổi nối tiếp

`serverTick` là nhịp mô phỏng, `matchRevision` là số phiên bản trạng thái. Dữ liệu cũ không ghi đè bản mới, nếu terrain đang ở bản 7 nhưng nhận thay đổi yêu cầu bắt đầu từ bản 8 thì phải lấy lại baseline vì còn thiếu dữ liệu

Luật cần hiển thị lượt, thời gian và tài nguyên trên HUD, nên Game State gom phần thông tin cần đọc thành `MatchReadModel`. Event là thông báo việc đã xảy ra, còn trạng thái cho biết hiện tại dữ liệu là gì, vì vậy HUD mở lại phải đọc trạng thái hiện tại trước rồi mới theo dõi event

| Dữ liệu | Bên nhận và nội dung | Cách sử dụng |
| --- | --- | --- |
| `StateUpdate` | Client nhận `matchId`, `serverTick`, `matchRevision`, trạng thái/thay đổi và loại baseline/update | Áp dụng đúng thứ tự, các phần tài nguyên của cùng hành động phải được nhận diện để hiển thị kết quả hoàn chỉnh |
| `TerrainUpdate` | Terrain phía Client nhận `matchId`, `baseRevision`, `terrainRevision` và dữ liệu thay đổi | Base phải khớp bản đang có, sai hoặc thiếu thì yêu cầu baseline terrain |
| `MatchReadModel` | UI nhận lượt, đội, round, thời gian và dữ liệu HUD từ Game State | Đọc để hiển thị, không sửa dữ liệu gốc |
| Event hiển thị | Audio/VFX và Character Presentation nhận thông báo đã xác nhận, có cách nhận ra lặp | Hiệu ứng không chạy hai lần vì cùng thông báo được gửi lại |

Phản hồi của yêu cầu gửi lại có thể mang revision cũ, chỉ dùng đối chiếu yêu cầu chứ không kéo trạng thái lùi về bản đó

Input phân biệt UI/gameplay để phím đã được cửa sổ UI xử lý không đồng thời thành hành động gameplay. Camera và animation quản lý hiển thị cục bộ theo dữ liệu đã xác nhận, Scene Management mở/đóng scene theo tiến trình trận, load scene xong không tự có quyền điều khiển

## Trao đổi với Nakama

Khôi nối phần đăng nhập, phòng chờ và quyền tham gia trận với Nakama/Match Server, các luồng này cung cấp thông tin để người chơi vào đúng trận và lưu kết quả từ server

| Luồng | Thông tin trao đổi | Điều cần giữ |
| --- | --- | --- |
| Đăng nhập và profile | Phiên đăng nhập, thông tin người chơi | Backend xác định quyền tài khoản, mã Client tự khai không chứng minh quyền điều khiển match |
| Vào trận | Địa chỉ server và thông tin xác nhận quyền tham gia | Cần xác thực trước khi điều khiển, load scene không thay bước này |
| `MatchResult` | `matchId`, người tham gia, kết quả và lý do từ server đã xác thực | Lưu theo `MatchId` để gửi lại không thành hai kết quả, không tin kết quả Client tự khai |

## Những phần còn chờ chốt

| Phần việc | Người phối hợp | Chờ quyết định |
| --- | --- | --- |
| Ranh giới module | Cả nhóm theo DES-001 | Đã chốt ở DES-001; giữ trách nhiệm và dependency ở bước 3.2, 3.3 |
| Luật chơi | Luật cùng Khoa theo DES-003 | Chi phí, góc/lực hợp lệ, lượt và reset Energy, Resolve, phân xử cùng nhịp mô phỏng, kết quả và disconnect |
| Định dạng và gửi dữ liệu | Khoa cùng Khôi | Kiểu ID, field/lỗi, đánh số tick/revision, mã hóa terrain và dựng collider, tần suất/kênh gọi qua mạng, dự đoán hiển thị và giới hạn gói |
| Mất kết nối và yêu cầu đang chờ | Khôi cùng Khoa | Retry, thời gian giữ kết quả sau trận, khôi phục khi server restart, input hết hạn/dừng và sequence khi reconnect |
| Backend và hiển thị | Khôi cùng Luật và Khoa | Cấp phát server/hosting, xác thực nguồn báo kết quả, báo cáo mâu thuẫn, quyền quay lại trận, read model/event và hiệu ứng dự đoán |

Nhóm cần review các trường hợp gửi lại yêu cầu, đổi lượt, tranh loot, craft thất bại, terrain thiếu cập nhật và HUD mở lại. Cách giữ nhất quán tài nguyên cần Khoa cùng Khôi chốt, kết nối lại phải lấy baseline và đối chiếu yêu cầu đang chờ trước khi điều khiển tiếp

Đây là bản thiết kế để cả ba review, chưa có kết quả kiểm thử gameplay và chưa tạo interface C# hay RPC, tức cách gọi chức năng qua mạng. Khi đổi contract không tương thích, bên cung cấp và bên dùng dữ liệu cần cùng review rồi cập nhật phiên bản và ví dụ trước khi merge
