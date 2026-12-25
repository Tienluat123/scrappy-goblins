# Dữ liệu và cân bằng game

**DES-004**, bước 4.6, phiên bản `0.8.0`, cập nhật 15/12/2026

**Trạng thái: Draft.** Luật soạn, Khoa và Khôi review. Danh mục, công thức và loot là baseline prototype; các nhóm Provisional còn cần duyệt. Luật hành vi theo [Core Gameplay Rules](core-gameplay-rules.md), schema theo [Shared Data Models](../technical-design/contracts/shared-data-models.md), tiêu chuẩn sản xuất theo [Asset List](../asset-list/asset-list.md).

DATA-001 lưu phần First Playable tại `Assets/_Game/Content/GameData/`: cấu hình trận, Energy, vật lý, 4 nhân vật và 2 vũ khí Basic cùng projectile. Các số Provisional vẫn là mốc thử; Ready Timeout 60 giây được lưu nhưng chưa bật. Không có cấu hình Light/Heavy, crafting, loot hoặc hiệu ứng kỹ năng trong tập này.

Bootstrap tải `Resources/ScrappyGoblins/GameData_FirstPlayable.asset` qua `FirstPlayableConfig.LoadDefault().CreateSnapshot(format)`. Gameplay, Online và Presentation nhận `FirstPlayableGameData` hoặc cổng `IGameDataProvider` thuộc Shared, không tham chiếu ngược Bootstrap. Snapshot chỉ đọc, tách khỏi asset và state Health/Energy của từng trận; chỉnh asset không sửa trực tiếp trận đang chạy. ID cấu hình dùng `bruiser`, `tinkerer`, `sneak`, `digger`, `slingshot`, `scrap-bomb`; đây là khóa dữ liệu, không thay ID module hoặc ID sản xuất asset.

## 4.6.1 Match Configuration

| Thông số | Giá trị | Trạng thái |
| --- | --- | --- |
| Maximum Rounds | 10 round | Đã chốt |
| Team Turns per Round | 2 lượt đội | Đã chốt |
| Maximum Team Turns | 20 lượt đội | Đã chốt |
| Maximum Cumulative Action Time | 1.000 giây, tức 16 phút 40 giây | Suy ra từ 20 × 50; không gồm chuẩn bị/Resolve và không phải hạn cả trận |
| Team Turn Duration | 50 giây | Đã chốt, thời gian hành động chung của đội |
| Target Average Match Duration | 600 giây | Mục tiêu trung bình, không phải hạn kết thúc trận |
| Maximum Energy | 100/goblin | Đã chốt |
| Initial Metal Scrap | 0/goblin | Đã chốt, Metal Scrap (MAT-01) |
| Initial Other Materials | 0 mỗi loại/goblin | Chốt cho prototype cùng luật loot; không cấp Ancient Core |
| Teams | 2 đội | Đã chốt |
| Supported Match Formats | 1v1, 2v2 | Đã chốt |
| Goblins per Player | 1 | Đã chốt |
| Character Count | 4 loại | Đã chốt |
| Starting Team | Chọn ngẫu nhiên một lần bởi nơi có quyền xử lý | Đã chốt |
| Late-game Pressure | Từ round 8 | Đã chốt; lịch sự kiện theo màn ở 4.6.10.1 |
| Resolution Timeout | 15 giây | Mốc thử đã chốt ở 4.1 |
| Disconnect Detection | 10 giây mất liên lạc | Mốc thử đã chốt ở 4.1 |
| Ready Timeout | 60 giây | Đề xuất: quá hạn thì hủy khởi tạo, về menu, không tính thắng thua |

## 4.6.2 Character Data

Chỉ số dưới đây là **Provisional**, trừ Max Energy đã chốt. Máu khởi tạo và điều kiện bị loại theo [4.2.3](core-gameplay-rules.md#423-máu-và-bị-loại).

| Thuộc tính | Đơn vị | Bruiser | Tinkerer | Sneak | Digger |
| --- | --- | --- | --- | --- | --- |
| Vai trò | — | Chịu đòn/phòng thủ | Chế tạo/kỹ thuật | Cơ động/lén lút | Đào/thay đổi địa hình |
| Max Health | HP | 120 | 100 | 90 | 110 |
| Max Energy | Energy | 100 | 100 | 100 | 100 |
| Movement Speed | u/s | 3,2 | 3,8 | 4,7 | 3,5 |
| Jump Impulse | N·s | 6,5 | 6,0 | 6,5 | 6,5 |
| Mass | kg | 1,3 | 1,0 | 0,9 | 1,1 |

`u` là một Unity world unit. Mass ảnh hưởng đến vận tốc nhận được từ cùng một xung lực nhảy; cần thử cả Mass và Jump Impulse, không mặc định các nhân vật nhảy cao như nhau. Khác biệt Mass giữa nhân vật vẫn là đề xuất, không suy ra từ Heavy Body.

## 4.6.3 Ability Data

Chi phí tạo/kích hoạt, số lần dùng, tầm và hệ số dưới đây vẫn là **đề xuất**, trừ các mốc được ghi đã chọn làm baseline prototype tại từng mục. Luật kích hoạt, mục tiêu và kết thúc kỹ năng theo [4.5](core-gameplay-rules.md#45-kỹ-năng-và-môi-trường).

| Nhân vật | Chủ động | Energy | Lần dùng/trận | Bị động |
| --- | --- | --- | --- | --- |
| Bruiser | Shield Wall | 25 khi tạo; 0 khi thu | 3 lần tạo | Heavy Body |
| Tinkerer | Scrap Turret | 40 | 2 | Magnetic Collector |
| Sneak | Vanish | 30 | 3 | Decoy |
| Digger | Drill Rush | 25 | 3 | Hidden Treasure |

### 4.6.3.1 Bruiser

| Tham số prototype | Giá trị đề xuất |
| --- | --- |
| Shield Wall | Health 60, rộng 0,4 u, cao 2,5 u, đặt trước mặt 1,2 u trên đất hợp lệ; không đặt chồng goblin/vật rắn |
| Thời hạn tường | 4 lượt đội tính cả lượt đặt; luật tạo/thu/phá theo 4.5.2 |
| Heavy Body | Giảm 25% knockback/lực hút combat; không giảm lực Goblin Toss hay vận tốc Drill Rush |

Đã chọn baseline: tường 60 HP, tồn tại 4 lượt đội tính cả lượt đặt; thu tường 0 Energy và 0 lượt tạo mới theo 4.5.2. Ngoại lệ này cần được giữ trong kiểm tra Q; không đòi còn lượt tạo mới để thu.

### 4.6.3.2 Tinkerer

| Tham số prototype | Giá trị đề xuất |
| --- | --- |
| Triển khai turret | Ném theo góc ngắm với lực cố định 13 u/s, Gravity Scale 1,5625, xa nhất khoảng 11 u; chạm đất đứng được thì dựng tại đó, không thì nảy tiếp. Sau 4 giây chưa có chỗ đứng hoặc rơi khỏi map thì mất. Một turret/goblin, tính cả cái đang bay |
| Chỉ số | Health 30, tầm bắn 8 u, 6 HP/phát, cách nhau ít nhất 1,3 giây, tối đa 3 phát mỗi lượt đội |
| Thời hạn turret | 4 lượt đội tính cả lượt tạo; luật chọn mục tiêu/kết thúc theo 4.5.3 |
| Magnetic Collector | Bán kính theo [Loot Interaction Range](#4675-khoảng-cách-và-mốc-sinh-loot); không hút vật lý hoặc nhặt vũ khí/mở rương từ xa |

Đã chọn baseline: turret 30 HP, tồn tại 4 lượt đội tính cả lượt tạo; tầm, damage và nhịp bắn vẫn là đề xuất.

### 4.6.3.3 Sneak

| Tham số prototype | Giá trị đề xuất |
| --- | --- |
| Vanish | Kéo dài hết phần Act của lượt đội đối phương kế tiếp; không cộng dồn hoặc kích hoạt lại khi còn hiệu lực |
| Khi tấn công | Giữ tàng hình như đã chốt; đạn và hiệu ứng bắn vẫn hiển thị, không có miễn damage |
| Hiển thị | Chủ/đồng đội thấy viền mờ; địch không thấy goblin, tên và thanh máu. Đã chốt lọc dữ liệu phía server ngay khi triển khai Vanish; Khôi kiểm chứng cơ chế đồng bộ, không dùng chỉ ẩn sprite làm baseline |
| Kết thúc sớm | Khi bị loại; không tự hủy do nhận damage hoặc tấn công |
| Vanish Hit Feedback | Dấu ! cố định tại điểm tác động công bố, 0,5 giây; baseline prototype cho 4.5.4, không theo dõi vị trí Sneak |
| Decoy Health | 1 HP; vòng đời và quyền nhận damage theo 4.5.4 |

Đã chọn baseline: Decoy 1 HP; Vanish hết khi kết thúc Act của đội đối phương kế tiếp.

### 4.6.3.4 Digger

| Tham số prototype | Giá trị đề xuất |
| --- | --- |
| Drill Rush | Tầm tối đa 5 u, tốc độ 8 u/s, đường khoan bán kính 0,65 u; chỉ khởi động khi chạm đất |
| Va chạm | Theo luật đã chốt ở 4.5.5, không gây damage tiếp xúc |
| Energy | Phí theo Ability Data, trả một lần khi chấp nhận; không tính thêm Movement cho chuyển động do kỹ năng |
| Mất quyền hành động | Dừng phần lao chủ động, giữ vật lý và Fall Damage; không hoàn phí cho lần đã bắt đầu hợp lệ |
| Hidden Treasure | 20% làm rơi thêm 1 Metal Scrap; điều kiện và chống bốc lại theo 4.5.5 |
| Chống farm | Mỗi điểm tài nguyên chỉ kiểm tra thưởng thêm một lần; đào lại cùng chỗ không thử lại xác suất |

Đã chọn baseline Hidden Treasure: 20% rơi thêm 1 Metal Scrap; các thông số lao/khoan vẫn là đề xuất.

## 4.6.4 Material Data

Danh mục và các bảng nguồn/công thức/loot là **baseline prototype**. Luật thu thập và chế tạo theo [4.4](core-gameplay-rules.md#44-kho-đồ-chế-tạo-và-loot).

| ID | Material | Rarity | Công dụng đã chốt |
| --- | --- | --- | --- |
| MAT-01 | Metal Scrap | Common | Nguyên liệu kim loại cơ bản |
| MAT-02 | Wood | Common | Tay cầm, khung vũ khí |
| MAT-03 | Rubber | Common | Đàn hồi, lớp nảy và thành phần keo |
| MAT-04 | Gunpowder | Uncommon | Hiệu ứng nổ |
| MAT-05 | Mechanical Gear | Uncommon | Cơ cấu cơ khí |
| MAT-06 | Energy Crystal | Rare | Cơ chế năng lượng như Magnet Bomb |
| MAT-07 | Ancient Core | Epic | Dành cho ý tưởng vũ khí đặc biệt, chưa có trong công thức bộ 12 món |

**Scrap là Metal Scrap (MAT-01)**. Rarity của nguyên liệu và nhóm Basic/Light/Heavy của vũ khí là hai cách phân loại riêng; chỉ số vũ khí cố định theo WeaponId.

### 4.6.4.1 Nguồn thu thập bản đầu

| Nguyên liệu | Nguồn đã chọn cho prototype |
| --- | --- |
| Metal Scrap | Điểm tài nguyên hữu hạn, phần thưởng nền của rương/boss, gói bổ sung và đồ rơi |
| Wood | Điểm tài nguyên hữu hạn, gói nguyên liệu bổ sung của rương/boss và đồ rơi |
| Rubber | Điểm tài nguyên hữu hạn, gói nguyên liệu bổ sung của rương/boss và đồ rơi |
| Gunpowder | Điểm tài nguyên hữu hạn, gói nguyên liệu bổ sung của rương/boss và đồ rơi |
| Mechanical Gear | Điểm tài nguyên hữu hạn, gói nguyên liệu bổ sung của rương/boss và đồ rơi |
| Energy Crystal | Gói nguyên liệu bổ sung của rương/boss và đồ rơi, giữ tỷ lệ từng giai đoạn |
| Ancient Core | Không sinh trong trận của bộ 12 vũ khí, chưa có công thức sử dụng |

Mỗi trận có 24 điểm tài nguyên ở cả 1v1 và 2v2, chia đều hai nửa arena. Khoảng cách trung bình từ điểm xuất phát tới đồ của hai đội chênh tối đa 2,5 u, Gold Chest cũng vậy. Mỗi điểm giữ một loại nguyên liệu: Metal Scrap 35%, Wood 20%, Rubber 20%, Gunpowder 15%, Mechanical Gear 10% (provisional sau playtest 2026-12-24), có 2 hoặc 3 đơn vị, xác suất 50%/50%, chọn một lần lúc tạo trận và không tái sinh. Đào/phá đất chỉ làm lộ loot, không trực tiếp cộng nguyên liệu; Energy Crystal và Ancient Core không nằm trong điểm tài nguyên. Arena phải có đủ điểm hợp lệ trước khi bắt đầu, không tự đặt vào đất bất hoại hoặc chồng người/vật rắn.

Khởi tạo theo Match Configuration; sức chứa và chia sẻ theo 4.4.1. Magnetic Collector chỉ mở rộng tầm Metal Scrap; xác suất/lượng thưởng Hidden Treasure theo baseline đã chọn tại 4.6.3.4.

### 4.6.4.2 Ý tưởng mở rộng

**Core Prism:** dùng Ancient Core cho lăng kính đổi hướng viên đạn đi qua một lần, có thể làm lệch đạn đồng đội. Đây là ý tưởng mở rộng được ghi nhận; chưa bổ sung vào 12 vũ khí, chưa chốt công thức, nhóm, chỉ số hoặc ưu tiên triển khai.

## 4.6.5 Weapon Data

Danh mục gồm **13 vũ khí: 2 Basic, 7 Light, 4 Heavy**, chưa kể công cụ Shovel. Basic có sẵn đầu trận; Light nhận từ Supply Crate hoặc craft, Heavy từ Gold Chest hoặc craft. Chỉ số và profile bổ sung dưới đây là **Provisional**; quyền sở hữu/sử dụng theo [4.3.4](core-gameplay-rules.md#434-vũ-khí).

### 4.6.5.1 Weapon Overview

Damage là Base Damage trước modifier/falloff, không phải lượng bảo đảm mỗi phát. Shotgun/Cluster ghi tổng lý thuyết khi mọi thành phần trúng cùng mục tiêu. Priority là đề xuất triển khai, không thay Priority sản xuất art trong CSV.

| Vũ khí | Nhóm | Vai trò | Damage (HP) | Energy/lần | Priority đề xuất |
| --- | --- | --- | --- | --- | --- |
| Slingshot | Basic | Quỹ đạo đơn, ít phí | 10 | 20 | P0 |
| Grapple Hook | Basic | Kéo mình tới chỗ ngắm để leo và băng vực | 0 | 30 | P0 |
| Scrap Bomb | Light | Nổ và phá đất nhỏ | 22 | 40 | P0 |
| Bouncy Grenade | Light | Nảy ra ba quả, chạm địch là nổ | 40 mỗi quả | 45 | P1 |
| Scrap Shotgun | Light | Sát thương gần theo hình quạt | 45 tổng | 45 | P1 |
| Saw Disc | Light | Mở đường xuyên đất | 30 | 40 | P2 |
| Scrap Mine | Light | Kiểm soát lối đi | 45 | 45 | P2 |
| Air Blaster | Light | Đẩy mục tiêu, tận dụng vực/Fall Damage | 10 | 35 | P1 |
| Glue Bomb | Light | Làm chậm, kiểm soát đường | 0 | 35 | P1 đề xuất mới |
| Rusty Rocket | Heavy | Nổ và phá đất lớn | 70 | 65 | P1 |
| Cluster Bomb | Heavy | Rải nhiều vùng nổ | 75 tổng | 65 | P2 |
| Drill Rocket | Heavy | Đánh mục tiêu núp trong hầm | 55 | 60 | P2 |
| Magnet Bomb | Heavy | Kéo mục tiêu, phối hợp gom | 35 | 60 | P2 đề xuất mới |

Chi phí craft tra 4.6.6, tách khỏi phí mỗi lần dùng. Mìn chỉ trả phí khi đặt được chấp nhận, không tính thêm khi kích nổ; mìn đặt là thực thể trong trận, không phải bản sao vũ khí trong kho.

### 4.6.5.2 Special Behavior

Profile dưới đây là **đề xuất để review**. Tác dụng tổng quát đã duyệt theo 4.3; vận tốc, gravity, wind, lifetime, radius và impulse tra [Projectile Configuration](#4692-đạn-vùng-nổ-và-lực).

| Vũ khí | Cơ chế/điều kiện Provisional | Cách đối phó |
| --- | --- | --- |
| Slingshot | Trúng một goblin hoặc đất rồi kết thúc, không xuyên người; làm mẻ một ít đất, bán kính 0,4 u | Dùng địa hình hoặc tường chắn hướng bắn |
| Grapple Hook | Bắn dây tới đất hoặc vật rắn đầu tiên trên hướng ngắm, tầm 16 u, rồi kéo người dùng tới đó với 20 u/s; lấy đà trong 0,15 s; hết dây thì nảy lên 8 u/s để qua mép, kéo xuống dưới thì nảy ít dần rồi thôi. Ngắm trượt thì tự tìm chỗ bám gần nhất trong 30° hai bên; đang chọn móc thì có vạch chỉ tới chỗ sẽ bám, vạch đỏ là không có gì trong tầm. Dùng được khi đang ở trên không. Không có đất trong tầm, đất gần hơn 1,2 u hoặc đang bị kéo thì từ chối và không tốn Energy. Chạm goblin khác thì dừng, không gây damage | Phá chỗ bám, đứng ngoài tầm |
| Scrap Bomb | Nổ khi chạm vật rắn, một lần gây damage mỗi mục tiêu | Tách đội hình, tránh đứng gần điểm nổ |
| Bouncy Grenade | Lần nảy đầu nhân thành 3 quả ×40 HP tỏa sang hai bên. Chạm goblin khác người ném, boss, rương hoặc công trình thì nổ ngay; chạm đất thì nảy, giữ 60% vận tốc theo phương pháp tuyến, rồi nổ theo fuse | Tránh đứng trong hố kín, phân tán trước khi chuyển lượt |
| Scrap Shotgun | 5 viên ×9 HP, góc tỏa tổng 20°; mỗi viên trúng một lần, không nổ/phá đất | Giữ khoảng cách, dùng vật cản che hướng bắn |
| Saw Disc | Bay vòng cung như đạn thường, cưa tối đa 8 u trong đất; trúng tối đa một lần/mục tiêu, dừng ở đất bất hoại hoặc tường Bruiser. Bề rộng đường cưa theo Projectile Configuration | Đổi vị trí khỏi đường cưa, dùng vùng đất không thể phá làm chỗ chắn |
| Scrap Mine | Đặt bằng Fire trên đất trong tầm 1,5 u; sẵn sàng sau 1 giây, kích hoạt khi bất kỳ goblin sống nào vào bán kính 1 u. Tối đa 2 mìn/goblin, từ chối đặt thêm; tồn tại 4 lượt đội tính cả lượt đặt. Hiện cho cả hai đội, 1 HP; bị bắn phá thì nổ một lần, kích hoạt cả ngoài lượt. Mìn sẵn sàng không giữ Resolve, mìn đang nổ phải xử lý xong; trùng request không sinh thêm | Đổi đường khi phát hiện mìn, tránh vùng kích hoạt |
| Air Blaster | Luồng lực hình nón tổng 30°; tầm theo Projectile Configuration, cần đường không bị vật rắn chắn, mỗi goblin nhận một lần | Tránh mép vực, giữ vị trí thấp; Heavy Body giảm hiệu quả đẩy lùi |
| Glue Bomb | Chạm vật rắn tạo vùng keo bán kính 1,5 u, tồn tại 4 lượt đội tính cả lượt tạo; điều khiển ngang còn 60% trong vùng, tác động cả hai đội. Chồng vùng không nhân tiếp; giữ trọng lực/knockback, quyền nhảy và các hành động còn lại | Đi vòng hoặc nhảy qua vùng keo |
| Rusty Rocket | Nổ khi chạm vật rắn, damage và vùng phá đất theo bảng vật lý | Tách đội hình, tránh cụm mục tiêu gần điểm nổ |
| Cluster Bomb | Bom mẹ tách tại mốc lifetime cấu hình thành 3 bom con ×25 HP, viên giữa bay tiếp quỹ đạo của bom mẹ, hai viên kia tỏa −30°/+30° sang hai bên; chạm vật rắn sớm thì tách tại đó, bom mẹ không gây damage | Rời vùng rải bom, tránh đứng tụ lại |
| Drill Rocket | Khoan tối đa 2 u đất có thể phá, nổ khi ra khỏi đất hoặc hết độ sâu; chạm goblin, tường Bruiser hoặc đất không thể phá thì nổ tại điểm chạm | Đổi vị trí; độ sâu khoan có giới hạn |
| Magnet Bomb | Chạm vật rắn thì neo lại, cảnh báo 1,4 giây, kéo goblin của cả hai đội một lần trong bán kính 3 u rồi nổ sau 0,4 giây; vật rắn có thể chặn lực hút | Có cảnh báo; chủ động dùng đất/tường che hướng hút trong lượt của mình |

Mìn và vùng keo giữ đến hết hạn khi chủ bị loại; khác turret ở profile 4.6.3.2. Đội ngoài lượt không được chủ động di chuyển chỉ vì thấy cảnh báo: cách đối phó dựa vào vị trí/chỗ chắn chuẩn bị trước. Người đang có lượt vẫn có thể né nguy cơ do mình/đồng đội tạo ra.

## 4.6.6 Crafting Recipes

**Baseline prototype.** Thành phần/số lượng theo bảng dưới; mã RecipeId thuộc schema. Quy trình và tính nguyên vẹn của giao dịch theo [4.4.2–4.4.3](core-gameplay-rules.md#442-công-thức-chế-tạo).

### 4.6.6.1 Món Basic

| Vũ khí | Chất liệu đã chọn |
| --- | --- |
| Slingshot | Wood + Rubber |
| Grapple Hook | Metal Scrap + Wood |

Các món này có sẵn đầu trận. Bảng này phục vụ thiết kế chất liệu/asset, không bắt trả nguyên liệu để nhận bộ Basic và chưa thêm thao tác chế tạo lại chúng.

### 4.6.6.2 Mười một công thức

| Vũ khí đầu ra | Nguyên liệu và số lượng | Tổng đơn vị | Energy chế tạo |
| --- | --- | --- | --- |
| Scrap Bomb | 1 Metal Scrap + 1 Gunpowder | 2 | 10 |
| Bouncy Grenade | 1 Rubber + 1 Gunpowder | 2 | 10 |
| Scrap Shotgun | 2 Metal Scrap + 1 Wood + 1 Gunpowder | 4 | 10 |
| Saw Disc | 2 Metal Scrap + 1 Mechanical Gear | 3 | 10 |
| Scrap Mine | 1 Metal Scrap + 1 Gunpowder | 2 | 10 |
| Air Blaster | 1 Rubber + 1 Mechanical Gear | 2 | 10 |
| Glue Bomb | 1 Rubber + 1 Wood | 2 | 10 |
| Rusty Rocket | 2 Metal Scrap + 2 Gunpowder + 1 Mechanical Gear | 5 | 10 |
| Cluster Bomb | 1 Rubber + 2 Gunpowder + 1 Mechanical Gear | 4 | 10 |
| Drill Rocket | 2 Metal Scrap + 2 Mechanical Gear | 4 | 10 |
| Magnet Bomb | 2 Mechanical Gear + 1 Energy Crystal | 3 | 10 |

Energy craft lấy từ bảng công thức, tách khỏi Energy mỗi lần dùng vũ khí.

## 4.6.7 Loot Tables

Các bảng sau là **baseline prototype**. Luật quyền nhận, chống lặp và vòng đời theo [4.4](core-gameplay-rules.md#44-kho-đồ-chế-tạo-và-loot).

### 4.6.7.1 Metal Scrap và vũ khí

| Nguồn | Metal Scrap | Vũ khí | Tần suất/điều kiện |
| --- | --- | --- | --- |
| Điểm tài nguyên | 1 hoặc 2, 50% mỗi mức | Không | Hữu hạn theo 4.6.4 |
| Supply Crate | 1 hoặc 2, 50% mỗi mức | 1 Light | Đầu mỗi round: 1 rương trong 1v1, 2 rương trong 2v2 |
| Gold Chest | 2/3/4, xác suất bằng nhau | 1 Heavy | Một rương đầu trận |
| Boss nhỏ bị diệt | Mỗi con 2 hoặc 3, 50% mỗi mức | Không | Một lần, không thưởng nếu tự nổ |
| Boss lớn bị diệt | 6 | Không | Một lần nếu được tiêu diệt |
| Bạch tuộc bị diệt | 5 | Không | Một lần nếu được tiêu diệt |
| Goblin bị loại | Theo kho nguồn | Theo [4.4.7](core-gameplay-rules.md#447-đồ-rơi-khi-bị-loại) | Không bốc thêm vật phẩm |

### 4.6.7.2 Tỷ lệ nguyên liệu theo giai đoạn

**Đã chốt:** tỷ lệ thay đổi theo RoundNumber, áp dụng cho **mỗi lần bốc trong gói nguyên liệu bổ sung** ở 4.6.7.3. Mỗi lần chọn một loại, nhận 1 đơn vị; các lần bốc độc lập, cho phép lặp cùng loại rồi cộng số lượng. Đây không phải xác suất của toàn bộ phần thưởng rương hoặc xác suất chế tạo được vũ khí.

| Material | Round 1–3 | Round 4–7 | Round 8–10 |
| --- | --- | --- | --- |
| Metal Scrap | 30% | 25% | 10% |
| Wood | 30% | 25% | 10% |
| Rubber | 30% | 25% | 10% |
| Gunpowder | 5% | 10% | 30% |
| Mechanical Gear | 5% | 10% | 30% |
| Energy Crystal | 0% | 5% | 10% |
| Ancient Core | 0% | 0% | 0% |
| Tổng | 100% | 100% | 100% |

Nhóm Common giảm từ 90% xuống 75% rồi 30%; Uncommon tăng 10% → 20% → 60%; Rare 0% → 5% → 10%. Cả ba cột là số provisional sau playtest 2026-12-20. Common vẫn xuất hiện cuối trận để người chơi còn ghép các công thức cần Wood/Rubber/Metal Scrap.

Ancient Core tạm không rơi vì bộ 12 vũ khí chưa có công thức sử dụng. Khi đưa Core Prism vào phạm vi, cần duyệt lại công thức và bảng tỷ lệ; không tự bật Epic chỉ vì đã tới round 8.

### 4.6.7.3 Quy mô gói nguyên liệu bổ sung

Số lần bốc sau **cộng thêm** vào phần Metal Scrap/vũ khí ở 4.6.7.1.

| Nguồn | Số lần bốc thêm | Bảng tỷ lệ dùng |
| --- | --- | --- |
| Supply Crate round 1–3 | 2 | Round 1–3 |
| Supply Crate round 4–7 | 3 | Round 4–7 |
| Supply Crate round 8–10 | 4 | Round 8–10 |
| Gold Chest | 3 | Round 1, vì có sẵn đầu trận |
| Boss nhỏ bị tiêu diệt | 1 mỗi con | Giai đoạn lúc boss xuất hiện |
| Boss lớn bị tiêu diệt | 4 | Giai đoạn lúc boss xuất hiện |
| Bạch tuộc bị tiêu diệt | 3 | Giai đoạn lúc boss xuất hiện |

Mỗi lần bốc chọn 1 đơn vị từ bảng giai đoạn; cho phép lặp rồi cộng số lượng. Gói dùng giai đoạn khi nguồn xuất hiện, theo luật không bốc lại ở [4.4.4](core-gameplay-rules.md#444-nguyên-liệu-trên-bản-đồ). Điểm tài nguyên và đồ rơi từ goblin có 0 lần bốc bổ sung. Trong 2v2, gói Gold Chest/boss nhân đôi cả số lần bốc và lượng Metal Scrap nền; Supply Crate giữ nguyên phần thưởng mỗi rương vì đã tăng số rương lên hai. Số vũ khí trong mỗi rương không tăng.

Mục tiêu prototype là tạo được vài vũ khí phù hợp mỗi người, không craft đủ cả 10 công thức trong một trận; vũ khí còn nhận từ rương và đồ rơi. Giữ tỷ lệ 2/3/4 lần bốc của Supply Crate theo giai đoạn và kiểm tra lượng nguyên liệu thực nhận khi playtest, chưa coi đây là economy đã cân bằng.

### 4.6.7.4 Chọn vũ khí và phần thưởng trùng

| Trường hợp | Luật bản đầu |
| --- | --- |
| Mở Supply Crate | Chọn đều trong Light người mở chưa sở hữu; nếu chưa có món nào thì mỗi món 1/6 |
| Mở Gold Chest | Chọn đều trong Heavy người mở chưa sở hữu; nếu chưa có món nào thì mỗi món 1/4 |
| Đã sở hữu đủ nhóm | Supply Crate thêm 2 Metal Scrap thay phần vũ khí; Gold Chest thêm 4, ngoài phần thưởng nền |
| Rương bị phá | Chọn đều trong toàn bộ Light và tạo đồ rơi; không coi người bắn là người nhận. Giữ nguyên gói nguyên liệu đã chọn |
| Nhặt vũ khí rơi đã sở hữu | Đổi món rơi thành 1 Metal Scrap nếu Light, 2 nếu Heavy; tiêu thụ món rơi một lần |

### 4.6.7.5 Khoảng cách và mốc sinh loot

| Thông số | Giá trị |
| --- | --- |
| Pickup Radius | 0,75 u, khoảng cách ngắn nhất từ vị trí loot tới bề mặt collider chính của goblin; loot nằm trong collider tính là 0 |
| Tinkerer Metal Scrap Radius | 1,5 u, cùng cách đo từ bề mặt collider; loại khác dùng Pickup Radius |
| Interaction Range | 1,5 u; giữ đo từ tâm collider goblin tới nguồn cho thao tác E, độc lập với bán kính tự nhặt |
| Supply Crate Spawn | Đầu mỗi round: 1 trong 1v1, 2 trong 2v2; mỗi round sinh đúng một đợt, retry không sinh thêm. Tổng tối đa 10/20 trong 10 round; rương cũ được tích lại |
| Supply Crate Side | 1v1 ưu tiên nửa có ít rương đã sinh hơn; 2v2 sinh một rương mỗi nửa arena |
| Gold Chest Position | Điểm trung tâm chuẩn bị sẵn, không chồng người/vật rắn |

Phím và quyền tương tác theo 4.4.4–4.4.7. Vị trí vật lý cụ thể phụ thuộc arena; điểm không hợp lệ là lỗi cấu hình, không trao vật phẩm trực tiếp vào kho để bỏ qua lỗi.

## 4.6.8 Action Costs

| Hành động | Chi phí | Trạng thái |
| --- | --- | --- |
| Movement | 11 Energy/giây di chuyển chủ động hợp lệ, đủ Energy đi khoảng 35 u, một phần ba màn Sa mạc rộng 96 u | Đề xuất |
| Air Control | 11 Energy/giây chủ động chỉnh hướng | Đề xuất, không tính thêm một khoản Movement cho cùng phần điều khiển |
| Jump | 8 Energy/lần | Đề xuất |
| Shovel (Dig) | 10 Energy/giây giữ, trừ theo nhịp đào 0,2 giây | Đề xuất |
| Craft | Theo từng [Recipe](#466-crafting-recipes) | Baseline prototype; không có phí craft cộng thêm |
| Fire | Theo Energy/phát của vũ khí | Chưa cộng thêm phí bắn chung |
| Active Ability | Theo cấu hình từng kỹ năng | Số đề xuất ở 4.6.3, chưa duyệt |
| Goblin Toss | 20 Energy/lần, người ném trả | Mốc thử ở 4.2 |
| Aim | 0 | Đã chốt |
| Collect Materials | 0 | Chốt, gồm nhặt thụ động ngoài lượt |
| Interact with Chest / Weapon Loot | 0 | Chốt; E và tầm theo Loot Tables khi có quyền hành động |
| Passive Physics | 0 | Đã chốt, gồm rơi và knockback |

Phí liên tục theo [Energy Rules](core-gameplay-rules.md#425-energy). Đơn vị lưu, phần dư và làm tròn theo [EnergyAmount](../technical-design/contracts/shared-data-models.md#energyamount), vẫn Provisional/TBD.

### 4.6.8.1 Ví dụ kiểm tra ngân sách

Ví dụ dùng các **số đề xuất**, không phải kết quả playtest hoặc giới hạn mỗi lượt chỉ được bắn hai lần.

| Hành động | Số lượng | Energy |
| --- | --- | --- |
| Di chuyển chủ động | 4 giây | 20 |
| Nhảy | 1 lần | 8 |
| Đào | 0 lần | 0 |
| Chế tạo một vũ khí chưa có | 1 lần | 10 |
| Bắn Scrap Bomb | 2 phát | 60 |
| Tổng | Ngân sách 100 | 98, còn 2 |

Hai Scrap Bomb có tổng Base Damage lý thuyết 60 nếu đều trúng, chưa xét khoảng cách, modifier hoặc ảnh hưởng địa hình. Chế tạo còn cần đủ từng loại nguyên liệu theo công thức, không chỉ đủ Energy.

### 4.6.8.2 Thông số Goblin Toss

**Baseline prototype** cho [Goblin Toss](core-gameplay-rules.md#427-goblin-toss), chưa phải tầm đo được.

| Thông số | Mốc thử | Đơn vị/điều kiện |
| --- | --- | --- |
| Khoảng cách gửi đề nghị | 1,5 | u, tối đa giữa hai goblin |
| Thời hạn đồng ý | 3 | Giây |
| Vận tốc phóng | 8 | u/s |
| Góc phóng | 45 | Độ, theo hướng người ném quay mặt |
| Tầm mong muốn | 6–7 | u, hai điểm cùng độ cao; phụ thuộc vật lý |

## 4.6.9 Physics Configuration

### 4.6.9.1 Thông số chung

| Thông số | Giá trị ban đầu | Trạng thái |
| --- | --- | --- |
| Gravity | (0; −9,81) u/s² | Baseline Physics2DSettings |
| Fixed Timestep | Xấp xỉ 0,02 giây | Baseline TimeManager |
| Shot Power | 0–100% trên UI, 0–1 trong yêu cầu bắn | Miền đã chốt |
| Charge Up / Down | 1 giây mỗi chiều; chu kỳ 2 giây | Đề xuất, giữ dao động lên/xuống |
| Aim Angle | −85° đến +85° so với hướng ngang đang quay mặt | Đề xuất |
| Wind Acceleration | Chọn đều một số trong −2 đến +2 u/s² khi bắt đầu round; Sa mạc tăng dần theo 4.6.10.1 | Miền/cách chọn đề xuất; tần suất một lần/round đã chốt |
| Self Damage / Friendly Fire | Hệ số 1,0 cho cả hai | Hệ số đề xuất; có hai loại damage này đã chốt |
| Projectile Cleanup | Zone dưới map xóa đạn không gây nổ; lifetime và giới hạn mô phỏng là dọn dự phòng theo 4.3.5 | Đã chốt vị trí dưới map; tọa độ/kích thước zone và biên mô phỏng do arena cấu hình khi prototype |

TimeManager lưu Fixed Timestep dưới dạng tỉ lệ.

Snapshot DATA-001 đọc gravity từ `Physics2D.gravity` và timestep từ `Time.fixedDeltaTime`, không lưu thêm hai giá trị này trong `Physics_FirstPlayable.asset`. Asset chỉ giữ phần profile prototype còn lại, không tự áp dụng lại Project Settings.

### 4.6.9.2 Đạn, vùng nổ và lực

**Projectile Configuration — Provisional.** Vận tốc nội suy theo lực nạp, góc theo 4.6.9.1. Mine đặt tại chỗ và Air Blaster tạo luồng lực; cơ chế đặc biệt/hiệu ứng tồn tại lâu theo [Special Behavior](#4652-special-behavior). Lifetime ghi giây trừ trường hợp tham chiếu profile.

| Vũ khí | Vận tốc (u/s) | Gravity Scale | Gió | Lifetime | Damage radius (u) | Phá đất (u) | Impulse tối đa (N·s) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Slingshot | 5–29 | 1,5625 | Có | 6 | Trúng trực tiếp | 0,4 | 1 |
| Scrap Bomb | 4–29 | 1,5625 | Có | 6 | 1,3 | 0,8 | 4 |
| Bouncy Grenade | 4–29 | 1,5625 | Có | 2 kể từ lần nảy đầu, nổ theo hẹn | 1,8 | 0,8 | 4 |
| Scrap Shotgun | 12–24 | 1,5625 | Không | 6 | Trúng trực tiếp | 0 | 0,5 mỗi viên |
| Saw Disc | 8–20 | 0,9 | Không | 8 hoặc đạt tầm Special Behavior | Trúng trực tiếp | Đường cưa rộng 1,3 (bán kính 0,65) | 1 |
| Scrap Mine | Đặt tại chỗ | Không áp dụng | Không | Theo Special Behavior | 1,5 | 0,6 | 5 |
| Air Blaster | Không áp dụng | Không áp dụng | Không | Tác động một lần | Nón tầm 4–8 | 0 | 9, đẩy ra theo hướng bắn |
| Glue Bomb | 4–29 | 1,5625 | Có | Đạn 6; vùng theo Special Behavior | 0, vùng keo không gây damage | 0 | 0 |
| Rusty Rocket | 7,5–24 | 0,625 | Có | 12 | 2,2 | 1,4 | 6 |
| Cluster Bomb | Bom mẹ 4–29; bom con tỏa 6,25 | 1,5625 | Có | Bom mẹ 1,8; bom con 6, nổ nếu chưa chạm | 1,2 mỗi bom con | 0,5 mỗi bom con | 2 mỗi bom con |
| Drill Rocket | Bay 7,5–24; khoan 8 | 0,625 khi bay; 0 khi khoan | Chỉ lúc bay | 12, tính cả khoan | 1,5 | 0,8, ngoài đường khoan rộng 0,6 (bán kính 0,3) | 4 |
| Magnet Bomb | 4–29 | 1,5625 | Có | Bay 6; sau neo theo Special Behavior | 1,5 sau hút | 0 | Hút 6; vụ nổ đẩy 0 |

Đạn ném được ngắm cao để bay vòng từ đầu này sang đầu kia map (tầm hơn 50 u). Đạn bay quá mép trên không bị xóa mà rơi trở lại; chỉ hai bên và đáy là biên dọn đạn.

Lực nổ hướng ra xa tâm, giảm theo khoảng cách như damage; lực hút hướng vào tâm và giảm theo khoảng cách theo cùng cách. Vận tốc nhận được phụ thuộc xung lực và Mass. Heavy Body áp dụng hệ số tại [Ability Data](#4631-bruiser).

### 4.6.9.3 Damage và chỗ chắn

```text
Damage đề xuất = ceil(Dmax × max(0, 1 − d/R) × các modifier hợp lệ)
```

| Thông số/quy tắc | Giá trị hoặc nguồn |
| --- | --- |
| Điểm đo d | Đã chốt tại 4.3.6: điểm gần tâm nổ nhất trên collider nhận damage |
| R | Bán kính damage, phải >0; không dùng công thức nổ cho đòn chỉ trúng trực tiếp |
| Đất/tường che | Theo 4.3.6, xét trước thay đổi địa hình/tường của cùng tác động |
| Damage trực tiếp và nổ | Đã chốt tại 4.3.6: đạn nổ không cộng thêm damage va chạm mặc định |
| Nhiều đạn thành phần | Shotgun: từng viên tối đa một lần/mục tiêu; Cluster: mỗi bom con tối đa một lần/mục tiêu |
| Làm tròn | Nhân các modifier trước, làm tròn lên HP một lần cho mỗi tác động; không làm tròn phần Energy mỗi frame |
| Knockback hướng không xác định | Khi mục tiêu đúng tâm nổ, dùng hướng bay cuối của đạn; không sinh vector không hợp lệ |

Điểm đo, chỗ chắn và việc không cộng damage va chạm đã chốt ở 4.3.6. Công thức tuyến tính, làm tròn và quy tắc hướng lực khi trùng tâm vẫn Provisional; không coi toàn bộ bảng vật lý đã được duyệt.

### 4.6.9.4 Fall Damage

Có Fall Damage là luật đã chốt. Đề xuất dùng vận tốc tiếp đất để xử lý được cả rơi tự do, Goblin Toss và knockback.

| Thông số | Đề xuất |
| --- | --- |
| Cách đo | Thành phần vận tốc của goblin hướng vào bề mặt đỡ ngay trước va chạm tiếp đất, đơn vị u/s |
| Ngưỡng an toàn | 8 u/s |
| Công thức | ceil(max(0, vận tốc đo − 8) × 5) HP |
| Giới hạn mỗi lần tiếp đất | 60 HP; không vượt số máu còn lại khi áp dụng |
| Chống tính trùng | Một lần tiếp đất chỉ áp dụng một lần dù có nhiều callback/collider |

Rơi xuống vực ngoài arena vẫn bị loại ngay theo luật đã chốt. Ngưỡng là Provisional, cần phù hợp xung lực nhảy và Mass khi nhảy trên nền bằng.

### 4.6.9.5 Đào và di chuyển

| Điểm còn thiếu | Đề xuất |
| --- | --- |
| Dig Range / Radius | Tâm vùng đào cách tâm goblin 0,9 u theo góc ngắm, bán kính 0,65 u, nên hố chạm thân goblin: đào thẳng xuống không còn lớp đất dưới chân; không vượt vật chắn bất hoại/tường |
| Goblin Collider | Capsule đứng, rộng 0,8 u; cao từ chân tới đỉnh đầu của art từng hero: Bruiser 1,31 u, Tinkerer 1,4 u, Sneak 1,46 u, Digger 1,27 u. Chân giữ ở 0,6 u dưới tâm goblin như capsule 1,2 u chung trước đây |
| Trúng đất không thể phá | Không xóa đất; đào hoàn toàn không hợp lệ không trừ Energy |
| Chỉnh hướng trên không | Gia tốc ngang tối đa 18 u/s², giới hạn theo Movement Speed; không xóa vận tốc do lực ngoài |
| Thả phím | Giảm phần vận tốc điều khiển về 0 trong 0,1 giây, giữ trọng lực và lực ngoài |
| Đẩy goblin khác | Giữ va chạm vật lý hiện có, không thêm động tác đẩy riêng |
| Va chạm Sneak | Tàng hình không đổi collider, layer hoặc bộ lọc Player–Player; server giữ va chạm với mọi đội theo 4.5.4 |
| Chạm đất để nhảy | Theo 4.2.4: bề mặt rắn đỡ phía dưới, gồm Terrain/Player/Shield Wall/turret; bỏ qua trigger và tiếp xúc bên hông |
| Dốc/bậc | Chưa thêm cơ chế leo bậc riêng; kiểm tra di chuyển và nhảy theo collider thực tế |

Terrain giữ mask, phiên bản và collider, không tự phục hồi đất. Cách đo bị chặn và cảm giác đi dốc vẫn cần prototype, không phải đã có controller tương ứng.

## 4.6.10 Environmental Events

### 4.6.10.1 Lịch theo màn trong 10 round

Mỗi màn có lịch sự kiện cố định theo [concept của màn](core-gameplay-rules.md#4512-concept-màn-và-lịch-sự-kiện). Số round là Provisional, chỉnh sau khi chơi thử.

Thời tiết chạy nền suốt trận:

| Mức | Sa mạc: gió cát | Biển: mưa bão, nước dâng | Núi lửa: dung nham rơi |
| --- | --- | --- | --- |
| Nhẹ, round 1–3 | Gió −2 đến +2 u/s², cát bay thưa; gió từ 1 trở lên làm goblin đi chậm một chút | Mưa nhỏ, nước đứng yên | Tro bay, đất rung nhẹ; round 3 báo chỗ rơi đầu tiên |
| Vừa, round 4–7 | Gió −3 đến +3 u/s², cát bay dày; gió trên 2 làm goblin đi chậm hơn và mất máu nhẹ nếu không núp gió | Mưa to, nước dâng ở round 5 và 7 | Round 4–5 rơi 2 viên, round 6–7 rơi 3 viên mỗi round, báo trước một round |
| Mạnh, round 8–10 | Bão cát: gió luôn mạnh 4 u/s², trái hoặc phải; goblin đi chậm nhất và mất máu nhiều nhất nếu không núp gió; trời cam, cảnh xa mờ | Sấm chớp, nước dâng lần cuối ở round 9 | Ngừng rơi khi rồng xuất hiện; tro dày |

Boss và sự kiện theo round:

| Round | Sa mạc | Biển | Núi lửa |
| --- | --- | --- | --- |
| 2 | Đợt 1 boss nhỏ rơi xuống | — | — |
| 3 | Boss nhỏ đuổi tiếp, tự nổ nếu còn sống; Power Ring | Power Ring | Power Ring |
| 4 | Đợt 2 boss nhỏ rơi xuống | Báo nước dâng | — |
| 5 | Boss nhỏ đuổi tiếp, tự nổ nếu còn sống | Nước dâng | — |
| 6 | Báo vùng sụt cát | Bạch tuộc xuất hiện, ở lại tới hết trận; báo nước dâng | — |
| 7 | Sụt cát; Power Ring đổi chỗ; báo bão cát | Nước dâng; Power Ring đổi chỗ | Power Ring đổi chỗ |
| 8 | Mỗi lượt rơi thêm 2 boss nhỏ | Báo nước dâng | Rồng xuất hiện, báo chiêu đầu |
| 9 | Mỗi lượt rơi thêm 2 boss nhỏ | Nước dâng lần cuối | Chiêu đã báo tác động, báo chiêu tiếp |
| 10 | Mỗi lượt rơi thêm 2 boss nhỏ; cuối round tự nổ hết | Giữ mực nước cao nhất | Chiêu đã báo ở round 9 tác động |

Bán kính phá đất của mọi vụ nổ nhân với độ mềm của đất: Sa mạc 1,4; Biển 1; Núi lửa 0,7. Giá trị là Provisional.

Gold Chest sinh ở round 1. Gió và Supply Crate vẫn cập nhật mỗi round. Power Ring không phải đợt gây damage môi trường, được tồn tại cùng một đợt nguy hiểm. Không bốc lịch lại khi chuyển lượt/kết nối lại. Boss không chọn Sneak đang Vanish; cảnh báo đã xuất hiện trước Vanish vẫn ở vị trí cũ công khai, không bám vị trí mới hoặc chọn lại mục tiêu ẩn.

### 4.6.10.2 Boss nhỏ

| Tham số/hành vi | Đề xuất |
| --- | --- |
| Số lượng / Health | 2 đợt ở round 2–3 và 4–5, mỗi đợt 2 thùng nổ biết đi trong 1v1, 3 trong 2v2; round 8–10 mỗi lượt rơi thêm 2 con, tối đa 6 con cùng lúc; mỗi con 40 HP |
| Chỗ xuất hiện | Rơi từ trên trời xuống chỗ ngẫu nhiên gần người chơi, chia đều cho các goblin đang hiện: lệch sang bên 4–8 u, không có chỗ thì tìm rộng dần; luôn cách mọi goblin ít nhất 3,6 u nên vụ nổ tại chỗ rơi không chạm ai |
| Tấn công | Không bắn. Đứng yên trong lượt xuất hiện và lượt cuối trước hạn nổ; đầu mỗi lượt còn lại đi bộ tối đa 5 u về phía goblin gần nhất của cả hai đội, bỏ qua Sneak đang ẩn; mỗi con đuổi một goblin khác nhau khi còn đủ; leo bậc cao tới 1,6 u, nhảy qua vách và khe xa tới 6 u, cao tới 5 u |
| Thời điểm | Đi xong mà cách goblin đang hiện của đội tới lượt dưới 1,6 u thì cháy ngòi, hiện vòng nổ và nổ khi đóng Act của lượt đó |
| Tự nổ | Chưa áp sát ai thì nổ khi đóng Act của lượt thứ hai thuộc round cuối của đợt (3, 5 hoặc 10); vòng nổ hiện từ đầu lượt đó |
| Bị bắn hạ | Nổ ngay tại chỗ, dù đã cháy ngòi hay chưa, và vẫn rơi thưởng; vụ nổ không làm mất Health của boss nhỏ khác |
| Vụ nổ | 40 HP, bán kính 2,8 u, phá đất bán kính 1,2 u |
| Phần thưởng | Theo 4.6.7, không thưởng nếu tự nổ |

### 4.6.10.3 Boss lớn

| Tham số/hành vi | Đề xuất |
| --- | --- |
| Số lượng / Health | 1 boss, 180 HP trong 1v1; 260 HP trong 2v2 |
| Chiêu bản đầu | Mỗi đội chọn goblin sống đang hiện gần boss nhất, bằng khoảng cách dùng EntityId; đặt vòng bán kính 1,5 u tại vị trí đã báo. Đội không có mục tiêu hợp lệ thì không đặt vòng cho đội đó |
| Cảnh báo | Vị trí cố định khi báo, hiển thị suốt round trước; không đuổi theo mục tiêu sau khi đã đánh dấu |
| Tác động | 30 HP/vùng, phá đất bán kính 0,8 u, xung lực 4 N·s; các vùng cùng đợt không cộng damage lên cùng goblin |
| Nhịp đánh | Báo round 8, tác động đầu Act đầu tiên round 9; báo round 9 và tác động tương tự round 10 |
| Bị tiêu diệt | Hủy các chiêu boss chưa phát sinh tác động, phát thưởng một lần; không tự nổ |

**Bạch tuộc, màn Biển (Provisional):**

| Tham số/hành vi | Đề xuất |
| --- | --- |
| Số lượng / Health | 1 boss, 120 HP trong 1v1; 180 HP trong 2v2; khổng lồ, ở nền phía sau rạn giữa, rộng 48 u (nửa màn); không cản goblin và không chặn rương vàng |
| Chỗ trúng đòn | Khuôn mặt, 8 × 3,8 u, phía trên rạn giữa; đạn bay qua phần còn lại |
| Xúc tu | Đầu mỗi lượt trồi lên từ biển, cao khoảng 22 u, cách nhau 12 u tính từ hai mép màn vào giữa, uốn về phía goblin đang hiện gần nó nhất. Đạn và goblin đi xuyên qua, không bắn rụng được |
| Số xúc tu mỗi bên | Round 6: 1; round 7–8: 2; round 9–10: 3; gốc cách tâm màn 42 u, 30 u và 18 u |
| Vùng trúng | Mỗi xúc tu một hình chữ nhật cao suốt màn, rộng 10,2 u bằng bề ngang xúc tu lúc quật xuống: từ gốc 7,4 u về phía uốn và 2,8 u về phía sau; không tô vùng cảnh báo |
| Hết lượt còn trong vùng trúng | Goblin của đội vừa đi mất 10 HP, tối đa một lần mỗi lượt, kể cả Sneak đang Vanish, và bị ném về phía giữa màn: xung lực 11 N·s ngang, 7 N·s lên; không bị làm chậm |
| Bị tiêu diệt | Mọi xúc tu rút xuống ngay; thưởng 5 Metal Scrap và 3 lần bốc |

### 4.6.10.4 Meteor Rain

| Tham số | Đề xuất |
| --- | --- |
| Số thiên thạch | Round 4–5 mỗi round 2 viên, round 6–7 mỗi round 3 viên; mỗi viên 25 HP, bán kính damage 1,2 u |
| Vị trí | Các vùng cùng đợt không chồng lên nhau; mỗi nửa màn có ít nhất một vùng. Server đếm theo đợt: mỗi goblin chịu damage tối đa một lần mỗi đợt |
| Phá đất / lực | Bán kính 0,6 u, xung lực 3 N·s |
| Cảnh báo | Vùng rơi cố định trước một round theo luật đã chốt |
| Thời điểm rơi | Đầu Act của lượt đầu trong round sau round báo; không nhắm lại sau cảnh báo |

### 4.6.10.5 Sạt lở

| Tham số | Đề xuất |
| --- | --- |
| Vùng tác động | Hai mỏm đất sát vực giữa màn, mép vỡ lởm chởm; tổng chiều ngang các vùng trong một lần sụp tối đa 20% phần arena đi lại được; không phá đất bất hoại |
| Cảnh báo | Vết nứt phát sáng trên đúng phần đất sẽ sụp từ đầu round thứ nhất trong ô, sụp đầu Act round thứ hai |
| Damage | Không cộng damage sạt lở riêng; goblin chịu rơi, Fall Damage hoặc bị loại do vực |
| Tồn tại | Đất đã sụp không phục hồi, collider phải dựng đúng trước khi xác nhận xử lý xong |

### 4.6.10.6 Power Ring

| Tham số | Đề xuất |
| --- | --- |
| Số lượng / kích thước | Một vòng trên không, bán kính lỗ 0,75 u |
| Hiệu ứng | Đạn xuyên vòng tăng damage ×1,25 đến khi kết thúc; không tăng lực hút/đẩy hoặc diện tích phá đất |
| Cộng dồn | Mỗi viên nhận tối đa một lần; nhiều callback/đi qua lại không tăng thêm |
| Bom chùm | Bom con giữ modifier của bom mẹ, không được nhận thêm lần nữa nếu đã kế thừa |
| Vòng đời | Vòng đầu tồn tại round 3–4; vòng mới round 7–8, không giữ cả hai vòng đồng thời |
| Vị trí | Chọn một điểm trên không có đường bắn tiếp cận được, không đặt trong đất/tường |

### 4.6.10.7 Kết thúc đợt và Resolve

Boss/turret không bắt đầu đòn mới trong Resolve, theo luật đã chốt ở 4.5.13. Đạn và tác động đã phát sinh tiếp tục xử lý trong giới hạn Resolve của Match Configuration. Các đòn môi trường đã hẹn chỉ khởi phát một lần ở mốc Act tương ứng; lỗi hoặc quá hạn vẫn dừng trận vì lỗi kỹ thuật theo 4.1, không âm thầm bỏ qua sự kiện hoặc mở thêm thời gian.

Một ô sự kiện là hai round liền nhau: 2–3, 4–5, 6–7 hoặc 8–9; mưa boss nhỏ ở Sa mạc kéo dài tới round 10. Boss nhỏ phải bị diệt hoặc tự nổ xong cuối đợt; sạt lở phải xử lý xong trước ô tiếp theo. Meteor và nước dâng phải xử lý xong trong round của mình. Thời tiết chạy song song với boss và sự kiện riêng.

### 4.6.10.8 Bão cát và thủy triều

| Tham số | Đề xuất |
| --- | --- |
| Gió trong bão cát | 4 u/s², hướng vẫn chọn một lần mỗi round |
| Tốc độ đi bộ theo độ mạnh của gió (chỉ ở Sa mạc) | Dưới 1 u/s²: 100%; từ 1 đến 2 u/s²: 95%; trên 2 đến 3 u/s²: 90%; 4 u/s²: 75%. Áp dụng cho cả hai hướng đi, chỉ khi goblin đứng trên đất; nhảy và điều khiển trên không giữ nguyên. Energy vẫn tính theo thời gian đi |
| Damage theo độ mạnh của gió (chỉ ở Sa mạc) | Đến 2 u/s²: 0; trên 2 đến 3 u/s²: 5 HP; 4 u/s²: 10 HP. Tính khi lượt của đội mình kết thúc, cho goblin sống không núp gió |
| Núp gió | Kẻ một tia dài 6 u từ giữa thân goblin về phía gió thổi tới, chếch lên 30°. Tia chạm đất, vật rắn của màn hoặc tường chắn thì goblin được che và không mất máu. Goblin trong hang cũng được che khi có mái ngay trên đầu, không cao hơn tầm tia vươn tới (3 u), dù tia chéo lọt ra cửa hang. Goblin (cả hai đội) và đạn không tính là vật chắn |
| Damage của nước | 15 HP khi lượt của đội mình kết thúc, cho goblin sống có chân dưới mặt nước. Chỉ tính từ lần dâng đầu tiên (round 5); trước đó nước không gây damage |
| Thời điểm trừ máu do gió và nước | Đầu Resolve của lượt đội mình, một lần mỗi lượt, trước khi xét kết quả trận; tính cả lượt cuối của round 10 |
| Mặt nước | Bắt đầu ở y = −11,9; ba lần dâng lên −10, −8,2 và −6,4 (round 5, 7, 9). Mực ban đầu chỉ để nhìn, ba mực dâng nằm trong `Tide Heights` của `ArenaLayout` |
| Thời điểm dâng | Đầu Act của lượt đầu trong round dâng, để đội nào cũng có một lượt lên chỗ khô trước khi mất máu |
| Đất luôn cao hơn nước | Ở mức nước cuối cùng, mỗi nửa màn còn ít nhất 10 u bề ngang đất khô và không điểm xuất phát nào bị ngập |

## 4.6.11 Balance & Priority

Ưu tiên và mốc sản xuất là **Provisional**, không loại vũ khí khỏi roster. Phân công/trạng thái triển khai theo các task tương ứng.

Ưu tiên gameplay theo Weapon Overview; owner và lịch triển khai theo GitHub Issues. Priority sản xuất hình/âm thanh được theo dõi riêng trong ART-001; tài liệu này không đổi deadline.

Hai món P0 kiểm chứng bắn, damage, nổ, gió, Energy và phá đất. Cơ chế nảy, khoan, mìn, bom chùm, hút và vùng làm chậm cần kiểm thử riêng. Goblin Toss ưu tiên Low theo 4.2.

### 4.6.11.1 Nguyên tắc cân bằng

| Nguyên tắc | Cách áp dụng Provisional |
| --- | --- |
| Một món có một vai trò | Glue kiểm soát đường, Magnet phối hợp gom, Air Blaster đẩy; không chỉ so Base Damage |
| Heavy không thay thế mọi Light | Giữ Energy cao, độ khó và nguy cơ trúng mình/đồng đội; không tự tăng mọi chỉ số |
| Kiểm tra ngân sách | Dùng ví dụ 98/100 Energy ở 4.6.8; craft và bắn là hai khoản riêng |
| Hai chế độ | Dùng cùng luật/cấu hình gameplay cho online và offline; không tạo bản balance Client tự quyết |
| Đo trước khi chỉnh | Theo dõi thời lượng trận, Energy dùng, vũ khí được chọn, lượng Scrap và lượt bị loại do rơi |

### 4.6.11.2 Đơn vị và ràng buộc dữ liệu

| Loại dữ liệu | Ràng buộc đề xuất |
| --- | --- |
| ID và tham chiếu | ID không rỗng, không trùng trong danh mục; tham chiếu phải tồn tại |
| Thời gian | Ghi rõ giây hoặc mili giây; contract dùng mili giây phải chuyển đơn vị nhất quán |
| Khoảng cách và chuyển động | u, u/s, u/s²; số hữu hạn, thông số độ lớn không âm |
| Mass và Max Health | Lớn hơn 0; chỉ số nhân vật phải nằm trong cấu hình được chọn |
| Energy và Material Cost | Không âm, đơn vị thống nhất; thành phần bắt buộc có số lượng nguyên dương và MaterialId hợp lệ |
| Energy runtime | Trong 0–Max Energy; giữ phần lẻ theo Energy Rules, biểu diễn theo EnergyAmount |
| Shot Power | Trong 0–100% trên UI, tương ứng 0–1 ở FireCommand |
| Tỉ lệ giảm và xác suất | Trong 0–1; hệ số như bán kính ×2 phải lớn hơn 0, không nhầm với xác suất |
| Bán kính nổ | Lớn hơn 0 nếu dùng công thức falloff; không chia cho bán kính 0 |
| Công thức và loot | Output thuộc danh sách 12 món; MaterialId thuộc 7 loại; mỗi WeaponId chỉ sở hữu một lần |
| Lịch môi trường | Round hợp lệ trong 1–10; đủ thời gian báo trước và không dồn các đợt nguy hiểm |

Thời hạn tường/turret/mìn/keo: `expiresAfterTurnId = createdTurnId + durationTeamTurns − 1`; dọn sau Resolve của lượt đó, trước Hand Over, không làm mốc hết hạn lùi vì gửi lại hoặc đổi người điều khiển. Bốn lượt đội là baseline thay cách đếm hai round trước đây. Mìn dùng layer Hazard; trigger phát hiện goblin tách khỏi collider nhận đạn, không làm mặt đất để nhảy.

Với gravity và Mass hiện tại, độ cao nhảy lý tưởng từ nền bằng xấp xỉ Bruiser 1,27 u; Tinkerer 1,83 u; Sneak 2,66 u; Digger 1,78 u. Đây là khác biệt Provisional theo vai trò, cần playtest; không suy ra từ animation.

Các số balance trong bảng dùng dấu phẩy thập phân để đọc tiếng Việt. Khi nhập cấu hình phải dùng cú pháp số của công cụ tương ứng, không chép chuỗi có dấu phẩy thành giá trị máy đọc.

## 4.6.12 Economy Data

Số liệu dưới đây là **Provisional**, chỉnh sau playtest. Luật nhận và dùng Coins theo [4.7 Tiến trình ngoài trận](core-gameplay-rules.md#47-tiến-trình-ngoài-trận).

| Thông số | Giá trị | Ghi chú |
| --- | --- | --- |
| Starting Coins | 300 | Đủ mua một tướng ngay khi demo |
| Win Reward | 100 | Mỗi người trong đội thắng, trước khi nhân tỉ lệ lượt tự điều khiển |
| Draw Reward | 60 | Mỗi người, trước khi nhân tỉ lệ |
| Loss Reward | 40 | Mỗi người trong đội thua, trước khi nhân tỉ lệ |
| Người bỏ trận | 0 | Đồng đội vẫn nhận thưởng |
| Technical Failure / Hủy trận | 0 | Không ai nhận thưởng |
| Offline Practice | 0 | Hot-seat không cho Coins |
| Tutorial Reward | 100 | Một lần mỗi tài khoản |
| Default Heroes | `tinkerer`, `bruiser` | Sở hữu sẵn |

| Món | Loại | Giá (Coins) |
| --- | --- | --- |
| `sneak` | Tướng | 300 |
| `digger` | Tướng | 300 |
| 3 skin | Cosmetic | 150 mỗi món |
| 3 mũ | Cosmetic | 100 mỗi món |
| 3 bia mộ | Cosmetic | 50 mỗi món |

Starting Coins mua ngay được một tướng. Khi tự điều khiển đủ mọi lượt, tướng thứ hai cần thêm 300 Coins, tức 3 trận thắng hoặc 8 trận thua. Toàn bộ shop (2 tướng, 9 cosmetic) giá 1.500 Coins; trừ 300 ban đầu và 100 Tutorial thì cần 11 trận thắng.
