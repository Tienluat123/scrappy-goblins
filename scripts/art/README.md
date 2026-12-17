# Bộ sinh hình ART-002

Vẽ toàn bộ sprite goblin, boss, vũ khí, đạn, nguyên liệu và rương từ code. Đây là nguồn chỉnh sửa của các file PNG tương ứng trong `ScrappyGoblins/Assets/_Game/Content/`; sửa ở đây rồi chạy lại, không sửa thẳng PNG.

| File | Nội dung |
| --- | --- |
| `rig.mjs` | Khung xương, tay chân và cách tô dùng chung cho bốn nhân vật |
| `heroes.mjs` | Hình của từng nhân vật |
| `hero-clips.mjs` | Pose của 16 clip cho từng nhân vật |
| `props.mjs` | Vũ khí, đạn, nguyên liệu, rương; điểm cầm và điểm ra đạn |
| `bosses.mjs` | Boss nhỏ và boss lớn |
| `lib.mjs` | Nét vẽ dùng chung của boss, vũ khí và vật phẩm |
| `build-art.mjs` | Xuất PNG và `anchors.json` |
| `anchors.json` | Vị trí và góc của đỉnh đầu và bàn tay cầm ở từng frame, nguồn của đường `HatAnchor` và `WeaponGrip` trong clip |

## Chạy lại

Cần Node 18 trở lên và `rsvg-convert` (macOS: `brew install librsvg`).

```bash
node scripts/art/build-art.mjs
```

File `.meta` giữ cách cắt frame, pivot và PPU, nên chạy lại không làm mất tham chiếu. Nếu đổi số frame hoặc thứ tự clip thì phải cắt lại atlas và cập nhật clip trong Unity. Đổi pose thì chép lại giá trị từ `anchors.json` vào đường `HatAnchor` và `WeaponGrip` của clip tương ứng.

## Điểm cầm và điểm ra đạn

Pivot của `Weapon_*.png` là điểm cầm. Đặt pivot này tại `WeaponGrip` của nhân vật. `Muzzle` tính bằng pixel trong `props.mjs`: lấy (muzzle − grip) / 64, đổi dấu trục y.
