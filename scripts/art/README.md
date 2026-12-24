# Bộ sinh hình

Vẽ toàn bộ sprite goblin, boss, vũ khí, đạn, nguyên liệu, rương, đồ shop, kỹ năng, sự kiện, hiệu ứng và menu từ code. Đây là nguồn chỉnh sửa của các file PNG tương ứng trong `ScrappyGoblins/Assets/_Game/Content/`; sửa ở đây rồi chạy lại, không sửa thẳng PNG.

| File | Nội dung |
| --- | --- |
| `rig.mjs` | Khung xương, tay chân và cách tô dùng chung cho bốn nhân vật |
| `heroes.mjs` | Hình của từng nhân vật |
| `hero-clips.mjs` | Pose của 16 clip cho từng nhân vật |
| `skins.mjs` | Ba skin của shop: cách đổi màu và bộ phận thay thế trên từng nhân vật |
| `cosmetics.mjs` | Mũ, bia mộ, icon đồ shop, icon Coins và thẻ nhân vật |
| `props.mjs` | Vũ khí, đạn, nguyên liệu, rương; điểm cầm và điểm ra đạn |
| `bosses.mjs` | Boss nhỏ, boss lớn, bạch tuộc và xúc tu |
| `abilities.mjs` | Vật thể của kỹ năng (tường khiên, ụ súng, hình nộm), Meteor, Power Ring và icon kỹ năng |
| `effects.mjs` | Khung hình của hiệu ứng: nổ, keo, nam châm, luồng gió, tia lửa, chớp nòng, trúng đòn, đất bụi, vệt đạn, nhặt đồ, mở rương |
| `menu.mjs` | Logo, nền nút và khung 9-slice, nhóm nhân vật của menu chính, ảnh ba màn chơi |
| `hud.mjs` | Icon điều khiển của HUD trong trận và ô vũ khí 9-slice |
| `lib.mjs` | Nét vẽ dùng chung của boss, vũ khí và vật phẩm |
| `build-art.mjs` | Xuất PNG và `anchors.json` |
| `anchors.json` | Vị trí và góc của đỉnh đầu và bàn tay cầm ở từng frame, nguồn của đường `HatAnchor` và `WeaponGrip` trong clip |

## Chạy lại

Cần Node 18 trở lên và `rsvg-convert` (macOS: `brew install librsvg`).

```bash
node scripts/art/build-art.mjs
```

File `.meta` giữ cách cắt frame, pivot và PPU, nên chạy lại không làm mất tham chiếu. Nếu đổi số frame hoặc thứ tự clip thì phải cắt lại atlas và cập nhật clip trong Unity. Đổi pose thì chép lại giá trị từ `anchors.json` vào đường `HatAnchor` và `WeaponGrip` của clip tương ứng.

## Thêm skin

Mỗi bộ phận trong `heroes.mjs` mà skin thay được đều có tên ở `part`. Một skin trong `skins.mjs` gồm hàm đổi màu và hàm vẽ cho các bộ phận đó; bộ phận không khai báo thì giữ hình gốc và chỉ đổi màu. Skin dùng chung pose nên tự có đủ 16 clip.

## Điểm cầm và điểm ra đạn

Pivot của `Weapon_*.png` là điểm cầm. Đặt pivot này tại `WeaponGrip` của nhân vật. `Muzzle` tính bằng pixel trong `props.mjs`: lấy (muzzle − grip) / 64, đổi dấu trục y.
