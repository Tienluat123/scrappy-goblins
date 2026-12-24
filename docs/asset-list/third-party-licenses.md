# Sổ đăng ký bản quyền tài nguyên và phần mềm bên thứ ba

**DOC-001**, liên kết [task #67](https://github.com/Tienluat123/scrappy-goblins/issues/67).

Tài liệu này tổng hợp nguồn gốc, công cụ tạo và giấy phép của toàn bộ tài nguyên shipped cùng phần mềm/package mà Scrappy Goblins sử dụng, làm cơ sở cho màn hình Credits trong game và nghiệm thu tiêu chí `AC-SOURCE` của [asset-register.csv](asset-register.csv).

## Phạm vi và trạng thái kiểm tra

Toàn bộ art, sprite, atlas nhân vật, cosmetic, texture arena, hiệu ứng, âm thanh, nhạc nền và UI prefab dưới `ScrappyGoblins/Assets/_Game/Content/` đều do nhóm tự sản xuất bằng code/script trong repo và Unity Editor. Tài nguyên bên thứ ba duy nhất là font Paytone One trong `ScrappyGoblins/Assets/_Game/Content/UI/Fonts/`; `ScrappyGoblins/Assets/ThirdParty/` chỉ chứa `.gitkeep`, không ship file hình ảnh hay âm thanh bên ngoài nào. Danh mục chi tiết từng asset (Asset ID, đường dẫn, trạng thái và tiêu chuẩn nghiệm thu) được giữ tại [asset-list.md](asset-list.md) và [asset-register.csv](asset-register.csv).

## Tài nguyên game tự sản xuất và công cụ AI

Nhóm sử dụng Claude Code để hỗ trợ viết script sinh tài nguyên và code; toàn bộ đầu ra đều được nhóm review, chỉnh sửa và chịu trách nhiệm sở hữu trong phạm vi đồ án môn học.

| Nhóm tài nguyên | Đường dẫn shipped | Nguồn chỉnh sửa / script | Chủ sở hữu | Ghi chú AI & bản quyền | Trạng thái |
| --- | --- | --- | --- | --- | --- |
| Nhân vật & Skin | `ScrappyGoblins/Assets/_Game/Content/Characters/` | `scripts/art/heroes.mjs`, `scripts/art/hero-clips.mjs`, `scripts/art/skins.mjs`, `scripts/art/rig.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| Cosmetic (Hats, Gravestones) | `ScrappyGoblins/Assets/_Game/Content/Cosmetics/` | `scripts/art/cosmetics.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| Arena & Level (chính) | `ScrappyGoblins/Assets/_Game/Content/Arenas/Desert/`, `ScrappyGoblins/Assets/_Game/Content/Arenas/Sea/`, `ScrappyGoblins/Assets/_Game/Content/Arenas/Volcano/`, `ScrappyGoblins/Assets/_Game/Content/Arenas/Training/` | `scripts/levels/build-levels.mjs`, `scripts/levels/desert.mjs`, `scripts/levels/sea.mjs`, `scripts/levels/volcano.mjs`, `scripts/levels/training.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| Arena Prototype (`ARENA-PROTO-01`) | `ScrappyGoblins/Assets/_Game/Content/Arenas/Prototype/TerrainShape_Arena.png` | Commit `38d222a` (INT-001) | Nhóm Scrappy Goblins (Khoa) | Tự sản xuất cho `Arena_Prototype`; không dùng tài nguyên bên thứ ba | Cleared |
| Vũ khí, Vật phẩm & Loot | `ScrappyGoblins/Assets/_Game/Content/Weapons/`, `ScrappyGoblins/Assets/_Game/Content/Items/` | `scripts/art/props.mjs`, `scripts/art/abilities.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| Môi trường & Boss | `ScrappyGoblins/Assets/_Game/Content/Environment/` | `scripts/art/bosses.mjs`, `scripts/art/effects.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| VFX Textures | `ScrappyGoblins/Assets/_Game/Content/VFX/Textures/` | `scripts/art/effects.mjs` | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code; không dùng tài nguyên bên thứ ba | Cleared |
| VFX Particles (`VFX-PRT-01`) | `ScrappyGoblins/Assets/_Game/Content/VFX/Particles/` (`Particle_Chip.png`, `Particle_Puff.png`, `Particle_Sparkle.png`, `Vfx_ChestOpening.prefab`) | Commit `9aa72aa` (GP-006) | Nhóm Scrappy Goblins (Khoa) | Tự sản xuất cùng Claude Opus 5.5; không dùng tài nguyên bên thứ ba | Cleared |
| Placeholder & Integration (`TMP-001`–`TMP-003`) | `ScrappyGoblins/Assets/_Game/Content/Arenas/Shared/PlaceholderSquare.png`, `ScrappyGoblins/Assets/_Game/Content/Arenas/Shared/PlaceholderCircle.png`, `ScrappyGoblins/Assets/_Game/Content/Characters/Shared/Goblin_Placeholder.prefab` | Commit `de28d67` (SET-003–006) và `6a0c853` (INT-001) | Nhóm Scrappy Goblins (Luật, Khoa) | Tự sản xuất trong Unity/repo; không dùng tài nguyên bên thứ ba (đã gắn nhãn `In Review` trong `asset-register.csv` để xác nhận nguồn `de28d67`) | Cleared (chờ Luật xác nhận `de28d67`) |
| Nhạc nền (Music) | `ScrappyGoblins/Assets/_Game/Content/Audio/Music/` | `scripts/audio/music.mjs`, `scripts/audio/synth.mjs`, `scripts/audio/build-audio.mjs` | Nhóm Scrappy Goblins (Luật) | Tổng hợp bằng code viết cùng Claude Code; không dùng mẫu âm thanh bên thứ ba | Cleared |
| Hiệu ứng âm thanh & Voice | `ScrappyGoblins/Assets/_Game/Content/Audio/SFX/`, `ScrappyGoblins/Assets/_Game/Content/Audio/Voice/` | `scripts/audio/effects.mjs`, `scripts/audio/synth.mjs`, `scripts/audio/build-audio.mjs` | Nhóm Scrappy Goblins (Luật) | Tổng hợp bằng code viết cùng Claude Code; không dùng mẫu âm thanh bên thứ ba | Cleared |
| UI Prefabs, Textures, Cards & Icons | `ScrappyGoblins/Assets/_Game/Content/UI/` | `scripts/art/menu.mjs`, Unity Editor (uGUI) | Nhóm Scrappy Goblins (Luật) | Sinh bằng code viết cùng Claude Code và lắp ghép trong Unity; không dùng tài nguyên bên thứ ba | Cleared |

## Phần mềm, engine và gói bên thứ ba

Phiên bản dưới đây được đọc trực tiếp từ `ScrappyGoblins/Packages/manifest.json`, `ScrappyGoblins/ProjectSettings/ProjectVersion.txt` và `backend/nakama/docker-compose.yml`. Bảng liệt kê toàn bộ dependency trực tiếp ngoài các module tích hợp sẵn `com.unity.modules.*` (cũng thuộc Unity Terms of Service).

| Thành phần | Phiên bản | Nhà cung cấp | Giấy phép | Vai trò |
| --- | --- | --- | --- | --- |
| Unity Editor (Unity 6 LTS) | `6000.3.30f1` | Unity Technologies | Unity Terms of Service | Engine cho Client và Dedicated Server |
| `com.unity.render-pipelines.universal` | `17.3.0` | Unity Technologies | Unity Companion License | Pipeline render Universal 2D (URP) |
| `com.unity.netcode.gameobjects` | `2.14.0` | Unity Technologies | Unity Companion License | Kết nối NGO giữa Client và Dedicated Server |
| `com.unity.transport` | `2.6.0` | Unity Technologies | Unity Companion License | Tầng UDP transport cho NGO |
| `com.unity.dedicated-server` | `2.0.2` | Unity Technologies | Unity Companion License | Build và cấu hình Linux/Desktop Dedicated Server |
| `com.unity.multiplayer.playmode` | `2.0.2` | Unity Technologies | Unity Companion License | Kiểm thử nhiều cửa sổ Editor cục bộ |
| `com.unity.multiplayer.tools` | `2.2.13` | Unity Technologies | Unity Companion License | Công cụ đo đạc/chẩn đoán multiplayer |
| `com.unity.cinemachine` | `3.1.8` | Unity Technologies | Unity Companion License | Điều khiển camera trong trận |
| `com.unity.inputsystem` | `1.20.1` | Unity Technologies | Unity Companion License | Input System mới (bàn phím, chuột, rebind) |
| `com.unity.ugui` | `2.0.0` | Unity Technologies | Unity Companion License | Hệ thống giao diện uGUI |
| `com.unity.timeline` | `1.8.13` | Unity Technologies | Unity Companion License | Dependency Unity Timeline |
| `com.unity.visualscripting` | `1.9.13` | Unity Technologies | Unity Companion License | Dependency Unity Visual Scripting |
| `com.unity.test-framework` | `1.6.0` | Unity Technologies | Unity Companion License | EditMode / PlayMode tests |
| `com.unity.2d.animation`, `2d.aseprite`, `2d.psdimporter`, `2d.sprite`, `2d.spriteshape`, `2d.tilemap`, `2d.tilemap.extras`, `2d.tooling` | `13.0.6`, `3.0.2`, `12.0.2`, `1.0.0`, `13.0.0`, `1.0.0`, `6.0.3`, `1.0.4` | Unity Technologies | Unity Companion License | Rigging, sprite, terrain, import và tilemap 2D |
| `com.unity.collab-proxy`, `com.unity.learn.iet-framework`, `com.unity.pipeline`, `com.unity.ide.rider`, `com.unity.ide.visualstudio` | `2.14.0`, `6.0.8`, `1.2.0`, `3.1.0`, `2.0.26` | Unity Technologies | Unity Companion License | Công cụ Editor/IDE mặc định trong manifest |
| Font Paytone One (`PaytoneOne-Regular.ttf`) | Bản trên `github.com/google/fonts`, tải ngày 2026-12-24 | The Paytone Project Authors | SIL Open Font License 1.1 | Toàn bộ chữ trên UI và trong trận; giấy phép kèm tại `ScrappyGoblins/Assets/_Game/Content/UI/Fonts/PaytoneOne-OFL.txt` |
| `com.heroiclabs.nakama-unity` | `v3.23.0` | Heroic Labs | Apache-2.0 | SDK kết nối Unity Client tới Nakama |
| `heroiclabs/nakama` (Docker) | `3.37.0` | Heroic Labs | Apache-2.0 | Backend tài khoản, lobby, matchmaking và economy |
| `postgres` (Docker) | `16.8-alpine` | PostgreSQL Global Development Group | PostgreSQL License | Cơ sở dữ liệu của Nakama |

## Dữ liệu Credits trong game

Nội dung hiển thị trong game được lưu tại `ScrappyGoblins/Assets/_Game/Content/UI/Credits.txt` và phải khớp với sổ đăng ký này. Component `CreditsScreen` (`ScrappyGoblins/Assets/_Game/Presentation/UI/CreditsScreen.cs`) đọc `TextAsset` này trên prefab `ScrappyGoblins/Assets/_Game/Content/UI/Prefabs/Resources/ScrappyGoblins/UI_Credits.prefab`, được mở từ nút Credits trên `MainMenuView` thông qua `ClientMenuFlow.OpenCredits()` (`ScrappyGoblins/Assets/_Game/Bootstrap/UI/ClientMenuFlow.cs`).
