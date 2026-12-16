# Bộ sinh hình ART-002

Vẽ toàn bộ sprite goblin, boss, vũ khí, đạn, nguyên liệu và rương từ code. Đây là nguồn chỉnh sửa của các file PNG tương ứng trong `ScrappyGoblins/Assets/_Game/Content/`; sửa ở đây rồi chạy lại, không sửa thẳng PNG.

| File | Nội dung |
| --- | --- |
| `goblins.mjs` | Một khung xương cho bốn nhân vật, pose của 16 clip |
| `props.mjs` | Vũ khí, đạn, nguyên liệu, rương; điểm cầm và điểm ra đạn |
| `bosses.mjs` | Boss nhỏ và boss lớn |
| `lib.mjs` | Nét vẽ dùng chung |
| `build-art.mjs` | Xuất PNG và `hat-anchors.json` |
| `hat-anchors.json` | Vị trí và góc đỉnh đầu ở từng frame, nguồn của đường `HatAnchor` trong clip |

## Chạy lại

Cần Node 18 trở lên và `rsvg-convert` (macOS: `brew install librsvg`).

```bash
node scripts/art/build-art.mjs
```

File `.meta` giữ cách cắt frame, pivot và PPU, nên chạy lại không làm mất tham chiếu. Nếu đổi số frame hoặc thứ tự clip thì phải cắt lại atlas và cập nhật clip trong Unity. Đổi pose thì chép lại giá trị từ `hat-anchors.json` vào đường `HatAnchor` của clip tương ứng.

## Điểm cầm và điểm ra đạn

Pivot của `Weapon_*.png` là điểm cầm. Khi goblin ở pose Aim hoặc khung cuối của Fire, bàn tay trước cách chân khoảng (0,40; 0,50) u, dùng làm mốc đặt `WeaponGrip`. `Muzzle` tính bằng pixel trong `props.mjs`: lấy (muzzle − grip) / 64, đổi dấu trục y.
