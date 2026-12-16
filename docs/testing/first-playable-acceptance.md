# Nghiệm thu First Playable

**M02-TEST-002**, phiên bản `0.1.0`

Luật chịu trách nhiệm, Khoa và Khôi tham gia

Cập nhật ngày 15/12/2026 tại [task #90](https://github.com/Tienluat123/scrappy-goblins/issues/90)

## Bản build được nghiệm thu

Server và hai client được build từ cùng commit `d0d5e8b` (nhánh `test/M02-TEST-002-first-playable` sau khi merge `develop` gồm #119 UI-002, đã có các bản sửa lỗi chặn bên dưới, hai bản sửa đồng bộ state `96944b8`, `e50fee0` và bản reset server rỗng giữa trận `ba82f83`) bằng Unity `6000.3.30f1`. Khi build, Unity tự thêm các package toolchain Linux (`com.unity.sdk.linux-*`, `com.unity.toolchain.win-x86_64-linux`) và serialize lại asset URP; các thay đổi này không đổi phiên bản NGO (`2.14.0`) hay Transport (`2.6.0`) nên không ảnh hưởng tương thích client/server, và không được commit. Vì vậy các artifact báo `BUILD_COMMIT` là `d0d5e8b-dirty`.

| Artifact | Vị trí | Cách chạy |
| --- | --- | --- |
| Linux Dedicated Server | Azure `40.83.74.173`, release `20261216024244-d0d5e8b-dirty` | Chạy sẵn qua `scrappy-match.service`, xem [runbook Azure](../technical-design/unity/azure-deployment.md) |
| Windows Client | `builds/ScrappyGoblins-Client-Windows-d0d5e8b.zip` (build profile `Client_Windows`) | Giải nén, mở `ScrappyGoblins.exe`, tại Main Menu nhập `40.83.74.173` và cổng `7777`, bấm Connect |
| Linux Client | `builds/ScrappyGoblins-Client-Linux-d0d5e8b.tar.gz` (build profile `Client_Linux`, IL2CPP) | `tar xzf` rồi chạy `./ScrappyGoblins-Linux/ScrappyGoblins.x86_64`, nhập địa chỉ như bản Windows |

Thư mục `builds/` bị `.gitignore` loại trừ nên các gói client được chia sẻ trực tiếp cho thành viên, không nằm trong repository.

Server đang chạy thể thức `1v1`; đổi sang `2v2` bằng `SG_SERVER_MATCH_FORMAT=2v2` trong `/etc/scrappy-goblins/match-server.env` rồi khởi động lại dịch vụ.

## Kiểm tra đã thực hiện

| Kiểm tra | Kết quả | Bằng chứng |
| --- | --- | --- |
| Build Server_Linux bằng `build-dedicated-server.ps1` | Đạt | `[NET-002][BUILD][SUCCESS]`, 92,9 MB |
| Build Client_Windows bằng `-activeBuildProfile` | Đạt | `Build Finished, Result: Success.` |
| Build Client_Linux (IL2CPP) bằng `-activeBuildProfile` | Đạt | `Build Finished, Result: Success.`; `ldd` trong `debian:bookworm-slim` không thiếu thư viện. Chưa chạy thử giao diện trên máy Linux |
| Chạy server trong container `debian:bookworm-slim` | Đạt | `[NET-002][READY]` rồi `[NET-002][STOPPED]`, mã thoát `0` |
| Triển khai lên Azure | Đạt | `health.json` báo `"ready"`, journal có `[NET-002][READY] ... format=OneVsOne` |
| EditMode `OnlineMatchCompositionTests` và `ScrappyGoblins.Tests.EditMode.UI002` | Đạt | 28/28 test trên `d0d5e8b` |
| PlayMode `OnlineArenaInstallerPlayModeTests`, `OnlineMultiplayerPlayModeTests` và `MenuHudPlayModeTests` | Đạt | 8/8 test trên `d0d5e8b`, gồm 1v1, 1v1 có RTT giả lập, 2v2 qua NGO loopback và menu/HUD UI-002 |

## Lỗi chặn đã sửa

Bản client đầu tiên mở ra màn hình trống: danh sách build chung đặt `Bootstrap` ở index 0 nhưng scene này chỉ có camera, light và các GameObject giữ chỗ chưa gắn script nên không bao giờ chuyển sang `MainMenu`. Trong Editor nhóm thường bấm Play từ `MainMenu` hoặc `Arena_Prototype` nên không phát hiện. Đã đưa `MainMenu` lên index 0 trong `EditorBuildSettings.asset` (xem [hướng dẫn scene](../technical-design/unity/scene-setup.md)), build lại hai client và xác nhận bản Windows mở thẳng vào Main Menu.

Trong lần chơi thử đầu tiên qua Azure, server nhận đủ hai người chơi (`[NET-003][ADMIT] ... (2/2)`) nhưng không bắt đầu trận nên cả hai client đứng ở màn hình chờ. `DedicatedServerBootstrap` chỉ tạo `MatchSessionManager` trong `Start` của chính nó, chạy sau `Start` của `OnlineArenaInstaller` trong `Arena_Prototype`; installer thấy session chưa tồn tại nên thoát im lặng và không bao giờ gắn `OnlineMatchSessionCoordinator`. Test PlayMode và client không gặp lỗi vì session được tạo trước khi nạp arena. Đã cho installer thử lại ở mỗi `FixedUpdate` tới khi session xuất hiện, ghi log `[INT-001] Dedicated server match started` khi trận bắt đầu và thêm test `Installer_BindsWhenSessionManagerIsCreatedAfterArenaStart`.

## Nghiệm thu của nhóm

Mỗi thành viên chơi trọn một trận qua server Azure (hai máy, hai mạng khác nhau nếu có thể) và xác nhận kết quả trận hiển thị giống nhau ở cả hai client. Ghi lỗi chặn vào GitHub Issues và liên kết tại đây.

| Thành viên | Trận đầy đủ qua Azure | Kết quả hai client khớp nhau | Lỗi chặn | Xác nhận |
| --- | --- | --- | --- | --- |
| Luật | Chưa | Chưa | | |
| Khoa | Chưa | Chưa | | |
| Khôi | Chưa | Chưa | | |

Trong lúc chơi, theo dõi phía server bằng `ssh scrappy-azure 'sudo journalctl -u scrappy-match -f'` để đối chiếu việc cấp ghế (`NET-003`) và kết thúc trận.

Nếu cả hai người chơi thoát giữa trận khi đang thử nghiệm trên bản build `e50fee0` (trước khi build/deploy bản sửa reset trận khi trống người chơi), chạy `ssh scrappy-azure 'sudo systemctl restart scrappy-match'` để đưa server về trạng thái chờ trận mới.
