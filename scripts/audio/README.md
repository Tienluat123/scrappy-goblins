# Âm thanh AUD-001

Toàn bộ hiệu ứng, giọng goblin và nhạc được tổng hợp bằng code trong thư mục này, không dùng mẫu âm thanh bên ngoài. File kết quả nằm ở `ScrappyGoblins/Assets/_Game/Content/Audio/`; không sửa tay các file đó vì lần dựng sau sẽ ghi đè.

| File | Nội dung |
| --- | --- |
| `synth.mjs` | Bộ tạo sóng, lọc, tiếng kim loại, dây gảy, giọng và ghi WAV |
| `effects.mjs` | Các `SFX_*` và `VOX_*` |
| `music.mjs` | Nhạc menu, ba chủ đề trận đấu và nhạc thắng/thua |
| `build-audio.mjs` | Dựng toàn bộ file |

## Dựng lại

Cần Node.js 20 trở lên và `ffmpeg` có `libvorbis`:

```bash
node scripts/audio/build-audio.mjs
```

## Quy tắc khi sửa

- Lớp `_Intense` phải dài đúng bằng bản gốc vì hai lớp phát song song; test `AudioLibraryTests` kiểm tra điều này.
- Âm lượng, độ lệch cao độ, khoảng lặp tối thiểu, âm theo vũ khí và cao độ giọng chỉnh trong asset `Content/Audio/Resources/ScrappyGoblins/AudioLibrary.asset`, không cần dựng lại.
- Để gắn nhạc cho màn mới, thêm một dòng vào `Arenas` của `AudioLibrary` với `ArenaId`, `Base` và `Intense`.
- Âm thanh mới cần một dòng trong [asset-register.csv](../../docs/asset-list/asset-register.csv).
