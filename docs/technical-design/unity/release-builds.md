# Build bản phát hành

REL-002 dùng Unity **6000.3.30f1** và các Build Profile đã commit. Chạy từ checkout sạch phần `Assets/`; đóng Editor đang mở cùng project trước khi dùng batch mode. Các thay đổi MCP chỉ dùng trong Editor không được đưa vào commit phát hành.

## Tạo build

Trên macOS hoặc Git Bash, đặt `UNITY_EDITOR_PATH` nếu Unity không nằm ở đường dẫn mặc định trong script:

```sh
./scripts/build/build-release.sh all
```

Có thể thay `all` bằng một target trong bảng. Mỗi target chạy một tiến trình Unity riêng, chọn profile trước khi compile theo [hướng dẫn Unity](https://docs.unity.com/en-us/engine/6000.3/manual/building-and-publishing/build-command-line).

| Target | Profile | File chạy |
| --- | --- | --- |
| `macos` | `Client_macOS` | `Scrappy Goblins.app` |
| `windows64` | `Client_Windows` | `Scrappy Goblins.exe` |
| `linux64` | `Client_Linux` | `scrappy-goblins.x86_64` |
| `server-linux64` | `Server_Linux` | `scrappy-goblins-server.x86_64` |

Cần cài build module tương ứng. Các profile dùng Mono; profile macOS hiện dùng Apple Silicon. Kết quả ở `builds/release/<target>/`, gồm `BUILD_INFO.json` ghi commit, phiên bản Editor, scene, kết quả và trạng thái Development Build. `unity-build.log` phục vụ chẩn đoán, không đóng gói cùng game.

## Phạm vi bản release

Build thường tắt Development Build, Script Debugging và Profiler. Offline Setup ẩn nút DEV MODE; `SG_DEV_MODE` và `-devMode` không mở khóa level trong build thường. Editor và Development Build vẫn giữ công cụ này. Các scene Sandbox không nằm trong danh sách phát hành.

Client có ba arena và Tutorial. Server giữ Scene List riêng theo `Server_Linux`; hiện chỉ có Desert, nên chưa quảng bá Sea/Volcano là map online. Không tự đổi lịch sự kiện hoặc thông số gameplay khi đóng gói.

## Kiểm tra và phát hành

Chạy thử từng build trên đúng hệ điều hành. Việc build thành công trên macOS chưa xác nhận file Windows/Linux chạy được. Ghi bằng chứng tại [nghiệm thu M-04](../../testing/m04-release-verification.md); QA giao diện cần cả 1920×1080 và 1280×720 theo TEST-005.

Đóng gói đầy đủ thư mục game, giữ quyền thực thi của Linux/macOS, kèm `BUILD_INFO.json` và SHA-256 của từng archive. Release candidate dùng để nghiệm thu, giữ nhãn pre-release cho tới khi QA và các điều kiện M-04 được xác nhận. Không chứa save cá nhân, khóa ký ticket, file `.env` hay log đăng nhập.

Sau khi đủ bốn build, đóng gói trên macOS bằng Python 3 và `ditto` có sẵn:

```sh
python3 scripts/build/package-release.py builds/release dist/m04-rc
```

Script yêu cầu cả bốn build thành công, cùng commit và không bật Development Build. Nó tạo archive riêng từng target, `SHA256SUMS.txt` và `BUILD_MANIFEST.json`, kèm asset register và bỏ log/debug symbols. Cấu hình backend mặc định vẫn là localhost; bản online cần cấu hình `SG_NAKAMA_HOST` và `SG_NET_ADDRESS` theo host đã triển khai, không coi health check của Nakama là bằng chứng Match Server cùng phiên bản.

Triển khai server theo [runbook Azure](azure-deployment.md). Client và server phải cùng phiên bản wire; cần giữ bản server trước để rollback. Hạ tầng đang dùng có thể có người chơi, nên chỉ restart khi đã kiểm tra trạng thái vận hành và baseline sắp triển khai.
