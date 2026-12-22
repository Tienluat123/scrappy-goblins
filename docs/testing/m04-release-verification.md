# Nghiệm thu bản phát hành M-04

## Baseline

Ngày kiểm tra: 22/12/2026. Unity: `6000.3.30f1`. Nguồn gameplay đã merge: `2888b95`, gồm NET-009 và tích hợp UI-007. Cả bốn binary của candidate `m04-rc-d252e47` được build tại `d252e47d25b62c1105b30a1c838faff5855a59ef`, tắt Development Build và có `BUILD_INFO.json` đi kèm. Công cụ phát hành và bằng chứng kiểm tra nằm trong [PR #169](https://github.com/Tienluat123/scrappy-goblins/pull/169).

## Build và QA

| Hạng mục | Bằng chứng / trạng thái |
| --- | --- |
| Windows x64 | Build thành công, PE x86-64; chờ chạy trên Windows |
| Linux x64 | Build thành công, ELF x86-64; chờ chạy trên Linux |
| macOS Apple Silicon | Build thành công; app sống sau 12 giây, không ghi nhận exception nghiêm trọng; JSON save cá nhân không đổi |
| Linux Dedicated Server | Build thành công, ELF x86-64; chờ chạy và deploy lên Linux |
| DEV MODE và debug overlay trong release | Build thường ẩn nút DEV MODE và bỏ qua biến/phím mở khóa; Sandbox không nằm trong Scene List |
| Menu/HUD ở 1920×1080 và 1280×720 | Chưa nghiệm thu trên release build |
| Hai Client khác mạng chơi tới kết quả | Chưa nghiệm thu baseline này |
| Coins, cosmetic và reconnect | Chưa nghiệm thu trên release build |
| Stress 2v2 đạt 60 FPS | Chưa có số đo cho release candidate |

SHA-256 của bốn archive đã khớp. Kiểm tra ZIP/TAR đọc được, giữ quyền thực thi Linux và không chứa log hay thư mục debug. Bundle macOS sau giải nén đạt `codesign --verify --deep --strict`; chưa có Apple notarization. Kiểm tra khởi động macOS không thay cho QA toàn bộ menu/HUD ở hai độ phân giải.

## Test tự động

| Lần chạy | Kết quả |
| --- | --- |
| Client EditMode | 705/705 đạt |
| Client PlayMode, cấu hình Editor đã commit và có đồ họa | 41/42 đạt |
| Chạy riêng test điều khiển/camera còn lỗi | 0/1 đạt |
| Server EditMode sau khi chặn fixture UI004 khỏi `UNITY_SERVER` | 676/677 đạt |

`ArenaControlsPlayModeTests.ControlsReachTheRealMatchAndTheCameraFramesIt` chưa đạt: lần chạy toàn bộ không quan sát được projectile sau click; chạy riêng chưa dựng xong trận trong giới hạn frame của test. Chưa xác nhận đây là lỗi gameplay hay điều kiện chạy batch; giữ TEST-004 và TEST-005 mở.

Test còn lỗi trên Server là `GameSettingsTests.SavedSettingsComeBackAndResetKeepsTheDisplayMode`. Test UI này rebind qua `PersistentDataHost.Current`, trong khi host cố ý trả `null` trên Dedicated Server. Cần chỉnh phạm vi/fixture trong TEST-004, giữ nguyên kiểm tra lưu cài đặt của Client.

Lần chạy PlayMode đầu bằng `-nographics` và cấu hình Play Mode cá nhân đạt 22/42; không dùng lần đó để ký QA. XML/log các lần chạy được giữ tại `artifacts/m04-release/`, còn bản tóm tắt công khai trong candidate là `QA_RESULTS.json`. Chưa ký nghiệm thu final.

## Các task M-04 còn mở

| Task | Phần cần xác nhận |
| --- | --- |
| REL-002 #66 | Có bốn build, script, metadata và archive; còn review và chạy thử trên Windows/Linux |
| REL-001 #65 | Chưa deploy: máy build thiếu alias/khóa SSH trong runbook; cần Khôi triển khai và test hai mạng |
| DOC-001 #67 | Asset register có 316 dòng, không trống Source/License; còn đối chiếu asset được ship, Credits và tài liệu design pattern |
| TEST-003 #68 | Profile trận 2v2 nặng, FPS và GC trong Resolve |
| GP-012 #69 | Cân bằng từ kết quả chơi thử của TEST-002 |
| TEST-004 #70 | Còn hai trường hợp chưa đạt trong bảng test tự động |
| TEST-005 #71 | QA trên binary, đối chiếu rubric, không còn lỗi blocker/critical |
| DOC-002 #72 | Trailer 60–90 giây đã xuất file |
| DOC-003 #73 | Slide, kịch bản demo và một buổi tập đủ ba thành viên |
| UI-009 #152 | Giao diện thống nhất, đủ hai tỷ lệ màn hình và bốn lỗi đã nêu trong issue |

NET-009 #160 đã đóng qua PR #168. Các mục cần người chơi thật theo [kế hoạch M-03](m03-playtest.md) vẫn giữ yêu cầu năm tình nguyện viên, không thay bằng test tự động.
