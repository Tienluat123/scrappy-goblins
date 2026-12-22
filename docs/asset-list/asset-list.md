# Danh sách asset và tiêu chuẩn sản xuất

**ART-001**, bước 4.7, phiên bản `0.6.0`, cập nhật 17/12/2026

Luật điều phối, cả nhóm đóng góp. **Draft** về kế hoạch sản xuất và hình ảnh; chuẩn kỹ thuật dùng cho prototype, cần nghiệm thu qua bộ asset mẫu.

## 4.7.1 Phạm vi và tổng quan

Bám [luật gameplay](../specifications/core-gameplay-rules.md) và [dữ liệu 4.6](../specifications/game-data-balance.md). [asset-register.csv](asset-register.csv) là nguồn chính cho từng Asset ID, Specification, Priority, Owner, Production/Design Status, File Path, Reuse Plan và Source/License; tổng hợp bản quyền và công cụ AI nằm tại [third-party-licenses.md](third-party-licenses.md). Markdown giữ art direction, yêu cầu dùng chung và tiêu chuẩn nghiệm thu.

| Nhóm | Phạm vi |
| --- | --- |
| Playable Characters | 4 |
| Weapons | 12: 2 Basic, 6 Light, 4 Heavy; thêm công cụ Shovel |
| Materials | 7, nguồn thu thập theo Material Data |
| Character Abilities | 8, một số tác dụng còn Provisional |
| Boss Types | 2, chi tiết chiêu còn Provisional |
| Loot Containers | 2 |
| Animation States / Character | 16; P0 dùng pose tĩnh; 9 clip Shared ở P1 |
| HUD Components | 15 |
| Menu Panels | 8 |
| Sound Effects | 19 |
| Visual Effects | 17 |
| Music & Jingles | 4 |
| Shop Cosmetics | 9: 3 skin, 3 mũ, 3 bia mộ; thêm thẻ của 4 nhân vật và icon Coins |
| Sổ chi tiết | 305 đầu ra/vai trò, không phải 305 hình hoặc file phải sản xuất độc lập |

Ý tưởng hình ảnh không bổ sung gameplay.

## 4.7.2 Định hướng hình ảnh

| Nội dung | Định hướng theo yêu cầu 4.7 |
| --- | --- |
| Phong cách | 2D Hand-drawn Cartoon, chủ đề goblin nhặt phế liệu và tự chế thiết bị |
| Nhân vật | Đầu to, thân nhỏ, silhouette dễ phân biệt bốn nhân vật |
| Mức chi tiết | Thấp đến vừa, đọc được trong góc camera gameplay |
| Màu | Nền thiên màu đất, dịu; nhân vật, loot và cảnh báo nổi bật |
| Arena | Nhiều tầng và khoảng trống, đất phá được/không phá được phải phân biệt |
| Vũ khí/vật phẩm | Hình khối phế liệu, nhận ra công dụng bằng silhouette và icon |
| VFX | Vui nhộn, ngắn gọn, không che đường ngắm hoặc vùng cảnh báo |

Chuẩn kỹ thuật không chốt thay concept sheet hoặc bảng màu cuối cùng; phần hình ảnh này chưa được nghiệm thu. Placeholder được phép dùng để kiểm chứng bố cục và khả năng đọc hình trước khi làm art cuối.

### 4.7.2.1 Nhận diện nhân vật đề xuất

| Nhân vật | Hướng vẽ để nhóm duyệt |
| --- | --- |
| Bruiser | Vai rộng, thân chắc, giáp phế liệu; vẫn giữ đầu to/thân nhỏ |
| Tinkerer | Kính bảo hộ, túi dụng cụ và chi tiết cơ khí |
| Sneak | Dáng gọn, khăn trùm/áo choàng ngắn, silhouette linh hoạt |
| Digger | Mũ bảo hộ, trang phục đào bới, chi tiết dụng cụ khoan |

Các mô tả nhận diện là **đề xuất concept**, không đổi collider, Mass, chỉ số hoặc kỹ năng. Hướng hình vũ khí/nguyên liệu ở bảng 4.7.4 cũng cần duyệt trước art cuối.

## 4.7.3 Tiêu chuẩn sản xuất

### 4.7.3.1 Kích thước sprite

| Loại | Chuẩn bản đầu | Trạng thái |
| --- | --- | --- |
| Character frame | Canvas nguồn 160 × 160 px; từng frame **không vượt 160 × 160** | Chốt cho art bản đầu, cho phép placeholder nhỏ hơn |
| Weapon sprite | Canvas 128 × 128 px, hình vũ khí độc lập | Mốc thử |
| Projectile sprite | 32 × 32 px mặc định, cho phép 16–64 px khi cần đọc rõ hình | Mốc thử, giữ cùng PPU |
| Material/world icon | 64 × 64 px | Dùng cùng một Sprite asset PPU 64 cho vật phẩm và icon, không xuất thêm PNG UI |
| Weapon/ability icon | 64 × 64 px | Mốc thử |
| Character portrait | 256 × 256 px | Mốc thử |
| Mũ, bia mộ của shop | 96 × 96 px, PPU 64 | Mốc thử |
| Icon món shop, Coins | 128 × 128 px | Mốc thử |
| Thẻ nhân vật | 256 × 320 px, có bản khoá | Mốc thử |
| HUD/menu | Scale With Screen Size, tham chiếu 1920 × 1080, Match Width/Height 0,5 | Chuẩn kỹ thuật bản đầu |
| Terrain texture | Theo mask và cách vẽ của Terrain System | Cần prototype xác nhận kích thước, không tự khóa |
| Background | Theo vùng camera và arena sau khi xác nhận framing | Không lấy 1920 × 1080 làm kích thước cả map |

Spritesheet có thể lớn hơn 160 × 160 vì chứa nhiều frame; từng frame được cắt ra vẫn phải đúng giới hạn. Thu nhỏ ảnh lớn bằng Transform Scale không đáp ứng yêu cầu frame nguồn. PNG dùng alpha trong suốt, giữ vùng canvas và vị trí chân nhất quán giữa các frame.

### 4.7.3.2 Animation

Chốt **10 FPS** làm tốc độ animation mẫu. Số frame dưới là mốc sản xuất bản đầu. Không bắt mỗi trạng thái phải có spritesheet riêng; có thể dùng sprite tĩnh, clip dùng chung hoặc cùng atlas khi phù hợp. Đây là FPS của animation, không phải Physics Fixed Timestep.

| Trạng thái | Frame | Bruiser | Tinkerer | Sneak | Digger | Ưu tiên clip |
| --- | --- | --- | --- | --- | --- | --- |
| 01 Idle | 6 | Cần | Cần | Cần | Cần | P1 |
| 02 Walk | 8 | Cần | Cần | Cần | Cần | P1 |
| 03 Jump | 2 | Cần | Cần | Cần | Cần | P1 |
| 04 Fall | 2 | Cần | Cần | Cần | Cần | P1 |
| 05 Land | 2 | Cần | Cần | Cần | Cần | P1 |
| 06 Aim | 1 | Cần | Cần | Cần | Cần | P1 |
| 07 Fire | 3 | Cần | Cần | Cần | Cần | P1 |
| 08 Hit | 2 | Cần | Cần | Cần | Cần | P1 |
| 09 Death | 6 | Cần | Cần | Cần | Cần | P1 |
| 10 Dig | 4 | Cần | Cần | Cần | Cần | P1 |
| 11 Craft | 3 | Cần | Cần | Cần | Cần | P1 |
| 12 Active Ability | 4 khung mẫu | Cần | Cần | Cần | Cần | P1 |
| 13 Pick Up | 4 | Cần | Cần | Cần | Cần | P2 |
| 14 Throw | 4 | Cần | Cần | Cần | Cần | P2 |
| 15 Victory | 6 | Cần | Cần | Cần | Cần | P2 |
| 16 Defeat | 4 | Cần | Cần | Cần | Cần | P2 |

P0 dùng sprite tĩnh/pose placeholder; các clip Shared và bộ riêng theo từng nhân vật tra CSV. Mọi nhân vật dùng chung yêu cầu trạng thái trong matrix; frame/FPS là mốc sản xuất bản đầu, cho phép dùng lại pose/clip thay vì vẽ riêng từng đầu ra. Bảy trạng thái chưa có clip Shared (Dig, Craft, Ability, PickUp, Throw, Victory, Defeat) dùng pose tĩnh tới khi có clip riêng; không yêu cầu thêm clip để qua P0.

Loop Idle, Walk, Fall và Victory; Aim giữ pose. Dig chỉ lặp khi có phản hồi đang đào. Jump, Land, Fire, Hit, Death, Craft, Ability, PickUp, Throw và Defeat chạy một lần; Death/Defeat giữ frame cuối khi còn ở trạng thái tương ứng. Clip Ability bốn frame là mẫu kỹ thuật, động tác riêng vẫn cần chốt theo kỹ năng.

Nguồn vẽ quay phải, flip ngang khi cần. Character Pivot dùng Bottom Center; chân không nhảy vị trí khi đổi pose. Dành điểm gắn vũ khí và điểm ra đạn nhất quán, dùng tên `WeaponGrip` cho điểm cầm và `Muzzle` cho điểm ra đạn. Offset cụ thể theo hình từng vũ khí do Khoa xác nhận khi lắp mẫu.

Mỗi nhân vật gồm sáu atlas cùng cách cắt. Clip đổi sprite của cả sáu `SpriteRenderer` cùng lúc, nên prefab phải đặt đúng tên object con dưới object gắn Animator:

| Object | Atlas | Vai trò |
| --- | --- | --- |
| `Back` | `*_Back.png` | Đồ đeo lưng: khiên, ụ súng, bao và khoan. Clip Ability bỏ món kỹ năng đã lấy ra; Sneak để trống |
| Object gắn Animator | `*_Atlas.png` | Thân và đầu trần |
| `TeamAccent` | `*_TeamAccent.png` | Phụ kiện màu trắng, nhuộm màu đội |
| `Headgear` | `*_Headgear.png` | Đồ đội đầu mặc định |
| `Headgear/TeamAccent` | `*_HeadgearAccent.png` | Phần màu đội trên đồ đội đầu |
| `HatAnchor` | Không có | Chỗ đội mũ, gần đỉnh đầu; clip đặt vị trí và góc theo từng frame |
| `WeaponGrip` | Không có | Bàn tay cầm; clip đặt vị trí và góc cầm theo từng frame |
| `FrontArm` | `*_FrontArm.png` | Tay trước, nằm trên vũ khí |

Thứ tự vẽ từ dưới lên theo bảng; `Back` nằm dưới thân nên cần `Order in Layer` thấp hơn. Vũ khí là object con của `WeaponGrip`, đổi vũ khí chỉ thay object này. Animator ghi đè góc của `WeaponGrip` ở mỗi frame, nên góc ngắm đặt trên object con. Khi trang bị mũ của shop, tắt object `Headgear` và đặt sprite mũ dưới `HatAnchor` theo [4.7.3.5](#4735-đồ-shop). Hình mặc định đã đúng tỷ lệ ở Scale 1, không kéo giãn như placeholder. Clip boss chỉ có lớp thân. Nguồn vẽ, cách xuất lại và mốc điểm cầm ở [scripts/art](../../scripts/art/README.md).

**Không vẽ vũ khí cố định vào sprite nhân vật.** Mọi goblin dùng được cùng hệ vũ khí, hình vũ khí phải độc lập để thay và xoay góc ngắm. Animation/VFX phản ánh state đã xác nhận, không tự quyết định trừ máu, chi phí hoặc tạo đạn.

### 4.7.3.3 Unity import

| Thuộc tính | Baseline prototype |
| --- | --- |
| Texture Type | Sprite (2D and UI) |
| Sprite Mode | Single hoặc Multiple theo file, slice đúng frame |
| Pixels Per Unit | Gameplay 64; sprite UI/icon/portrait vẽ riêng 100. Nếu UI dùng lại sprite gameplay thì giữ PPU 64 của sprite gốc; Canvas giữ 100 |
| Filter Mode | Bilinear theo phong cách vẽ tay; placeholder hiện có dùng giá trị tương ứng |
| Compression | None cho sprite nhỏ trong prototype, gồm override platform nếu có; tối ưu sau bằng thay đổi được review |
| Mip Maps | Tắt cho sprite thông thường, ngoại lệ terrain/background cần kiểm tra riêng |
| Transparency | Alpha, không để viền nền đen/trắng quanh sprite |
| Character Pivot | Bottom Center, thống nhất chân và socket qua các frame |
| Weapon Pivot | Theo vị trí cầm, giữ điểm ra đạn khi xoay/flip |
| Collider | Gameplay cấu hình riêng, không coi viền alpha hoặc Auto Physics Shape là collider đã được duyệt |
| Sorting Layer | Dùng layer hiện có theo Project Settings, không tự tạo thêm |
| Lighting | Sprite Lit phải được kiểm tra dưới Global Light 2D; UI/VFX dùng material phù hợp nhu cầu, chưa áp đặt tất cả sprite đều Lit |

Icon dùng lại sprite gameplay: gán trực tiếp cùng Sprite asset vào UI Image kiểu Simple, giữ tỉ lệ và đặt kích thước bằng RectTransform/ô layout. Không dùng Set Native Size hoặc Sliced để tự suy kích thước icon từ PPU; không đổi PPU của sprite gốc và không tạo bản sao PNG chỉ để có PPU 100. Canvas reference PPU 100 vẫn giữ nguyên.

Ở 64 PPU, 64 pixel tương ứng 1 world unit trước Transform Scale. Cần kiểm tra baseline này với một bộ mẫu nhân vật/collider/camera trước khi sản xuất hàng loạt. Nội dung vẽ trong canvas nguồn phải khớp kích thước gameplay, không lấy canvas tối đa để tự đổi collider hoặc Mass.

### 4.7.3.4 Định dạng và âm thanh

| Loại | Định dạng | Ví dụ tên dự kiến |
| --- | --- | --- |
| Sprite/UI | PNG | `Bruiser_Idle_01.png`, `Weapon_ScrapBomb.png` |
| Nguồn chỉnh sửa | PSD hoặc Aseprite | `Bruiser_Source.psd`, vị trí lưu nguồn chờ nhóm chốt |
| Animation | .anim | `Bruiser_Walk.anim` |
| Animator Controller | .controller | `Bruiser.controller` |
| Prefab | .prefab | `Goblin_Bruiser.prefab`, `Weapon_ScrapBomb.prefab` |
| SFX | WAV | `SFX_ExplosionSmall.wav` |
| Music | OGG | `BGM_Battle.ogg` |
| VFX prefab | .prefab | `VFX_ExplosionSmall.prefab` |
| Game configuration | .asset | `Weapon_ScrapBomb.asset`, do bước triển khai tạo |

Tên file tiếng Anh, không dấu cách hoặc ký tự tiếng Việt. Chốt nguồn SFX WAV PCM 44,1 kHz/16-bit mono; BGM xuất OGG 44,1 kHz stereo. Âm thanh cần cắt khoảng im lặng thừa, không rè; track loop không có điểm nối gây giật.

### 4.7.3.5 Đồ shop

Đồ trang trí chỉ đổi hình, theo [luật gameplay](../specifications/core-gameplay-rules.md). Tên file theo mã món trong catalog: `skin-rust` là `Rust`, `hat-crown` là `Crown`, `grave-wood` là `Wood`.

| Món | Cách gắn |
| --- | --- |
| Skin | Mỗi lớp của nhân vật có một atlas thay thế `Skins/{Hero}_{Skin}_{Lớp}.png`, cùng kích thước và thứ tự ô với atlas gốc. Giữ nguyên clip |
| Mũ | Tắt object `Headgear`, đặt sprite `Hat_*` dưới `HatAnchor` tại vị trí 0. Scale của `HatAnchor`: Bruiser 1; Tinkerer 0,92; Sneak 1,08; Digger 1,1. Sneak không có đồ đội đầu riêng nên mũ nằm trên mũ trùm |
| Bia mộ | Đặt tại điểm chân của nhân vật, cùng pivot giữa đáy |

Atlas của skin không cắt sẵn từng frame. Sau khi Animator đổi sprite (`LateUpdate`), lấy `rect` của sprite gốc để tạo sprite trên atlas của skin và lưu lại dùng cho các lần sau:

```csharp
Sprite.Create(skinSheet.texture, frame.rect, new Vector2(0.5f, 0f), 64f, 0, SpriteMeshType.FullRect);
```

Sneak không có `Headgear` và `HeadgearAccent` trong skin; hai lớp này của Sneak luôn trống nên giữ atlas gốc. Chỉ nạp atlas của skin đang dùng, không gắn sẵn cả ba skin vào prefab. Atlas của skin nén chất lượng cao để giảm bộ nhớ, khác với mức None của sprite nhỏ.

## 4.7.4 Yêu cầu hình ảnh theo nhóm

Chi tiết từng đầu ra tra CSV. Hướng nhận diện dưới đây là **đề xuất concept**, không quyết định số đạn, collider, damage hoặc tác dụng kỹ năng.

### 4.7.4.1 Nhân vật và vũ khí

Nhân vật cần sprite set, portrait, Animator và presentation prefab theo matrix. Placeholder dùng chung phải có socket và phản hồi trạng thái; logic/collider do gameplay review. Mỗi vũ khí có sprite độc lập và icon; projectile, vật thể đặt, đạn mẹ/con hoặc luồng VFX theo cơ chế đã duyệt. Dùng chung SFX/VFX theo Reuse Plan, không bắt 12 bộ hiệu ứng riêng.

| Vũ khí | Hướng nhận diện đề xuất |
| --- | --- |
| Slingshot | Chạc gỗ chữ Y, dây Rubber rõ; projectile |
| ScrapBomb | Vỏ lon kim loại móp, đinh/băng buộc; projectile |
| BouncyGrenade | Quả cầu có lớp Rubber dày; projectile |
| ScrapShotgun | Nòng ngắn rộng, tay cầm gỗ; projectile |
| SawDisc | Đĩa răng cưa, trục cơ khí rõ; projectile |
| ScrapMine | Đĩa thấp, chốt kim loại; sprite dùng lại cho mìn đặt |
| AirBlaster | Ống loe và bầu Rubber/cơ cấu bơm; luồng VFX thay đạn bay |
| GlueBomb | Bình kín có dấu keo dính; projectile |
| RustyRocket | Ống rỉ sét, cánh giữ hướng; projectile |
| ClusterBomb | Vỏ bom có các cụm nhỏ gắn ngoài, không chốt số bom con bằng art; đạn mẹ/con |
| Shovel | Cán gỗ, lưỡi thép nhọn; không có projectile |
| DrillRocket | Mũi khoan xoắn dễ nhận diện; projectile |
| MagnetBomb | Nam châm và Crystal ở giữa; projectile |

### 4.7.4.2 Nguyên liệu và loot

World sprite/icon theo chuẩn 4.7.3; màu và hình phải phân biệt trong kho lẫn thế giới.

| Nguyên liệu | Hướng nhận diện đề xuất |
| --- | --- |
| MetalScrap | Mảnh kim loại, đinh/tấm rỉ |
| Wood | Thanh gỗ có vân |
| Rubber | Cuộn/vòng Rubber |
| Gunpowder | Túi/lọ bột có dấu nổ |
| MechanicalGear | Bánh răng có răng cưa rõ |
| EnergyCrystal | Tinh thể nhiều mặt |
| AncientCore (Provisional) | Lõi cổ có vòng/vân khắc |

Supply Crate phân biệt nguyên vẹn/mở/vỡ; Gold Chest phân biệt đóng/mở. Dù thả rương chỉ cần khi cơ chế đó được duyệt. Đồ rơi dùng lại hình vũ khí; highlight, mảnh vỡ và hiệu ứng dùng chung nếu phù hợp.

### 4.7.4.3 Arena, kỹ năng và môi trường

Arena phân biệt đất phá được/bất hoại và mặt platform đi được; background/foreground không che gameplay. Texture phải khớp mask, điểm Metal Scrap khớp Terrain; props mới không tự thêm tương tác.

Mỗi kỹ năng có icon riêng và phản hồi vòng đời đã duyệt: tường tạo/thu/bị phá, turret đặt/bắn/bị phá, Drill Rush có vệt khoan. Heavy Body dùng Hit/knockback chung; Magnetic Collector phản hồi nhặt, không vẽ lực hút vật lý. Khi đối thủ gây damage lên Sneak đang Vanish, dùng biến thể dấu ! của Hit feedback (VFX-07), không hiện sprite/Hit animation hoặc thanh máu Sneak. Decoy ưu tiên dùng lại sprite Sneak; quyền hiển thị theo luật Vanish/Decoy ở 4.5. Hidden Treasure dùng phản hồi rơi/nhặt thêm Metal Scrap đã chốt, tái sử dụng ItemCollection; không phụ thuộc con số xác suất để sản xuất icon/VFX.

Boss nhỏ là thùng bom đi bộ, pivot giữa đáy. Boss lớn là rồng robot bay, pivot giữa thân; clip Death vỡ ngay trên không nên không cần mặt đất; riêng clip Idle chạy 20 FPS cho mượt vì hình lớn và luôn hiện. Cả hai là đề xuất concept. Boss cần Idle/Attack/Hit/Death, dùng lại Health Bar và hiệu ứng cảnh báo/nổ. Meteor có cảnh báo/impact; Power Ring hiển thị cường hóa projectile; sạt lở dùng bụi/mảnh đất. Vùng cảnh báo, keo/hút và vòng đời hiệu ứng phải khớp profile được duyệt, không tự quyết định collider hoặc lịch sự kiện.

### 4.7.4.4 UI, audio và VFX

HUD đọc state xác nhận, gồm máu, Energy, lượt/round/timer, lực/góc bắn, vũ khí, gió, nguyên liệu, kỹ năng, cảnh báo/tương tác và trạng thái hành động từng người trong 2v2. Results dùng kết quả thắng/thua/hòa chính thức; thống kê mở rộng còn TBD.

P0 dùng UI mặc định, gồm Wind Indicator, Player Action State, End Turn và Results đơn giản; không phụ thuộc custom font/texture. CharacterSelection, Backpack, CraftingBook và Pause là panel, không thêm Base Scene. UI kit cần font/button/panel/slot/status icon thống nhất, có focus bàn phím và đọc được khi đổi Game View.

Audio dùng chung theo CSV, không che cảnh báo. Track dài loop liền khi cần, jingle không cần loop. P0 dùng flash/shape placeholder cho trúng, nổ và thay đổi đất; VFX trang trí không làm lệch damage/collider hoặc che HUD/đường ngắm.

## 4.7.5 Tên file, thư mục và truy vết

Tên file theo [PascalCase](../technical-design/unity/project-structure.md#đặt-tên-và-namespace), giữ tên hiện có và đuôi viết thường để khớp Git LFS.

File Path trong CSV dùng `C/` = `ScrappyGoblins/Assets/_Game/Content/`, theo [Project Structure](../technical-design/unity/project-structure.md). Đường dẫn dự kiến không chứng minh asset đã tồn tại. Nhiều Asset ID có thể cùng File Path khi Reuse Plan chỉ rõ Sprite nguồn; bảy icon nguyên liệu trỏ trực tiếp về world sprite tương ứng. Asset ID theo vai trò không đồng nghĩa phải có file mới. Metal Scrap dùng `Items/Scrap/`; GameData tách khỏi hình/âm thanh. Ghi đường dẫn nguồn chỉnh sửa thực tế vào Source/License trước nghiệm thu.

Source/License giữ S1 = dự kiến tự sản xuất, tác giả/nguồn chỉnh sửa còn TBD; S2 = nguồn trong repo, vẫn cần truy vết tác giả/giấy phép; S3 = nguồn ngoài/font chưa chọn, giấy phép TBD. Khi có file thật phải thay mã nguồn chung bằng tác giả, đường dẫn chỉnh sửa, nguồn và điều kiện dùng cụ thể. Tiêu chí AC-* tra ở 4.7.7.

Production Status, Design Status và Reuse Plan là ba thông tin độc lập. Asset có sẵn chỉ là ứng viên tái sử dụng, vẫn cần nghiệm thu theo mục đích mới.

## 4.7.6 Kế hoạch sản xuất

| Giai đoạn | Cần có | Mốc đề xuất |
| --- | --- | --- |
| P0 — Core Implementation & First Playable | Một goblin placeholder, hai Basic/đạn, terrain/platform, HUD chức năng gồm gió, trạng thái 2v2, End Turn và Results đơn giản | 16/12/2026 |
| P1 — Nội dung chính | Bốn bộ art/animation, portrait, vật phẩm, các món theo ưu tiên 4.6, skin UI, audio/VFX dùng chung | 20/12/2026 |
| P2 — Phần sau | Vũ khí cơ chế phức tạp theo 4.6, art Goblin Toss, animation phụ, Ancient Core khi có công thức, trang trí/polish | 21–23/12/2026, phạm vi cần nhóm duyệt |

Các mốc là đề xuất sản xuất; deadline chung giữ 23/12/2026. P0 dùng placeholder/UI mặc định; không loại các món P2 khỏi roster. Lịch và phân công thực tế theo GitHub Issues/Project.

| Phần việc | Trách nhiệm |
| --- | --- |
| Điều phối ART-001, UI | Luật; người vẽ/tác giả nguồn cụ thể vẫn cần giao |
| Arena_Prototype/scene chung | Luật tích hợp, trao đổi trước khi sửa scene chung |
| Animation/socket/collider | Khoa phối hợp xác nhận lắp và phản hồi gameplay; không tự coi là tác giả mọi sprite |
| Dữ liệu/visibility online | Khôi review Client được hiển thị gì; asset không quyết định state server |
| Sản xuất art/audio | Luật tự phân công ở đầu M-02; Owner còn TBD là phần đã dời lịch, không yêu cầu Khoa/Khôi chia giúp |

| Production Status | Ý nghĩa |
| --- | --- |
| Backlog | Chưa bắt đầu sản xuất/kiểm nhận đầu ra |
| In Progress | Đang làm |
| In Review | Có đầu ra chờ kiểm tra |
| Done | Có bằng chứng đạt tiêu chí và nguồn rõ |

| Design Status trong CSV | Ý nghĩa |
| --- | --- |
| Approved | Nhu cầu nội dung đã xác nhận, không phải concept/art cuối đã nghiệm thu |
| Provisional | Phụ thuộc tác dụng/quyền nhìn/chi tiết chưa duyệt |

## 4.7.7 Nghiệm thu và phụ thuộc

### 4.7.7.1 Tiêu chí dùng chung

| Mã | Tiêu chí nhận asset sau khi sản xuất |
| --- | --- |
| AC-CHR | Frame không vượt 160 × 160, chân/pivot và silhouette rõ, không gắn cứng vũ khí |
| AC-ANIM | Đúng động tác/thứ tự frame, pivot ổn định, loop đúng nhu cầu, không phát gameplay từ hình ảnh |
| AC-WPN | Đúng loại vũ khí, điểm cầm/ra đạn rõ khi xoay/flip, world sprite và icon đọc được |
| AC-MAT | Nhận đúng MaterialId, màu và hình phân biệt trong kho lẫn thế giới |
| AC-LOOT | Nhận đúng loại rương/đồ rơi, phân biệt nguyên vẹn/đã mở/bị phá khi cần |
| AC-SHOP | Nhận ra món khi đeo trên cả bốn nhân vật, không che mắt, không rời khỏi đầu hoặc chân qua 16 clip, không đổi vùng va chạm |
| AC-ARENA | Đọc rõ vùng đi được/đất bất hoại; texture phù hợp mask/collider đã được kiểm chứng |
| AC-FX | Đúng thời điểm/vùng tác động đã xác nhận, không che HUD; không giả định hiệu ứng mới thành luật |
| AC-UI | Cùng font/button/panel style, đọc rõ khi đổi tỷ lệ Game View, có focus bàn phím; icon trạng thái phân biệt ngoài màu sắc |
| AC-AUDIO | Không rè hoặc khoảng lặng thừa, âm lượng tương đối nhất quán; loop liền nếu cần |
| AC-SOURCE | Có tác giả, đường dẫn nguồn và giấy phép/điều kiện dùng nếu bên thứ ba; chưa rõ thì chưa nghiệm thu làm asset cuối |

Mọi asset cần đúng ID/path, đánh dấu placeholder và đạt AC-SOURCE ngoài tiêu chí riêng. Preview trong Unity với camera, Sorting Layer, ánh sáng, flip/pose và tỷ lệ UI thực tế; chỉ cập nhật trạng thái CSV khi có bằng chứng. Review art không thay kiểm thử gameplay.

### 4.7.7.2 Phụ thuộc trước sản xuất cuối

| Phụ thuộc | Yêu cầu |
| --- | --- |
| Concept và tác giả | Người làm từng asset, bảng màu, nguồn chỉnh sửa và Source/License |
| Kiểm chứng baseline | Gameplay/sprite dùng chung PPU 64, UI vẽ riêng PPU 100, kích thước icon dùng lại theo RectTransform, 10 FPS, pivot/socket và kích thước đã chọn cần preview qua một bộ mẫu trước sản xuất hàng loạt |
| Terrain System | Kích thước texture/mask, cách lộ mép đất và collider; placeholder trước, chưa vẽ texture cuối theo một mask tự đoán |
| Chi tiết sản xuất kỹ năng | Hình chiêu boss và cách thể hiện dễ đọc; Decoy/Hidden Treasure đã có luật, không để lại nhãn chưa chốt cho nhu cầu icon/VFX |
| Vũ khí đặc biệt | Hình đạn mẹ/con, mìn, vùng keo/hút, độ sâu khoan và các mốc tác động chưa được duyệt |
| Nguyên liệu và loot | Công thức/nhặt/đồ rơi đã chốt ở 4.6; hình ảnh cần khớp MaterialId và phản hồi đúng state |
| UI | Giao diện thống nhất và dữ liệu thật sự được cung cấp; thống kê Results ngoài kết quả trận còn cần quyết định |
| Kế hoạch | Luật phân công owner đầu M-02; giữ ưu tiên hiện tại, tác giả/nguồn phải rõ trước nghiệm thu asset cuối |
