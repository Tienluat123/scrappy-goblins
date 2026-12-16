# Hình các màn chơi LVL-001

Địa hình và nền của từng màn được vẽ bằng code trong thư mục này. File kết quả nằm ở `ScrappyGoblins/Assets/_Game/Content/Arenas/<Màn>/`; không sửa tay các file đó vì lần dựng sau sẽ ghi đè.

| File | Nội dung |
| --- | --- |
| `lib.mjs` | Hàm vẽ dùng chung, tọa độ theo đơn vị Unity, y hướng lên |
| `desert.mjs` | Màn Sa mạc: đường viền đất, hang, màu đất và các lớp nền |
| `build-levels.mjs` | Dựng toàn bộ file |

## Dựng lại

Cần Node.js 20 trở lên và `rsvg-convert` (librsvg):

```bash
node scripts/levels/build-levels.mjs
```

## Sửa địa hình

1. Sửa các điểm trong `LANDS` (viền từng khối đất), `CAVES` (phần khoét rỗng), `ISLANDS` (đảo bay) và `GIRDERS` (dầm thép, không phá được). Goblin đứng được trên dốc dưới 45° và nhảy cao khoảng 1,8 u.
2. Không để hang xuyên thủng hẳn một ngọn núi, vì phần trên sẽ treo lơ lửng.
3. Dựng lại, mở scene của màn và đặt lại điểm xuất phát, điểm đồ trên `[Level]` nếu mặt đất đã đổi.
4. Chạy **Scrappy Goblins > Validate Open Arena** và sửa hết lỗi được báo.

## Thêm màn mới

Tạo một file như `desert.mjs` có `mask()`, `colors()` và `backgrounds()`, rồi thêm vào danh sách trong `build-levels.mjs`. Cách lắp vào scene ở [scene-setup.md](../../docs/technical-design/unity/scene-setup.md).
