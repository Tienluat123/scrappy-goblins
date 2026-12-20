# Triển khai Dedicated Server lên Azure

**M02-TEST-002**, phiên bản `0.1.0`

Khôi phụ trách, phối hợp với Luật và Khoa

Cập nhật ngày 15/12/2026 tại [task #90](https://github.com/Tienluat123/scrappy-goblins/issues/90)

## Hạ tầng hiện tại

Bản First Playable chạy trên một VM Azure dùng chung cho Match Server và Nakama. Client kết nối thẳng tới Match Server bằng địa chỉ IPv4 nhập ở màn hình Main Menu; luồng tìm trận qua Nakama chưa nằm trong phạm vi `M-02`.

| Thành phần | Giá trị |
| --- | --- |
| VM | `scrappy-server`, resource group `SCRAPPY-GOBLINS`, subscription `Azure for Students`, Ubuntu 24.04, `Standard_B2als_v2` |
| Public IP | `40.83.74.173` (`scrappy-serverPublicIP`) |
| Match Server | systemd `scrappy-match.service`, `UDP 7777`, bản build tại `/opt/scrappy-goblins/server/current` |
| Nakama + PostgreSQL | Docker Compose tại `/opt/scrappy/Server` (`server-nakama-1`, `server-postgres-1`), `TCP 7350` |
| SSH | user `azureuser`, khóa `~/.ssh/scrappy_azure`, alias `scrappy-azure` trong `~/.ssh/config` |

NSG `scrappy-serverNSG` mở `UDP 7777` và `TCP 7350` cho mọi nguồn; rule `ssh-from-dev` chỉ cho phép `TCP 22` từ IP của thành viên. Khi IP nhà mạng đổi, SSH sẽ timeout; thêm IP mới (giữ các IP cũ) bằng lệnh sau:

```sh
az network nsg rule update -g SCRAPPY-GOBLINS --nsg-name scrappy-serverNSG -n ssh-from-dev \
  --source-address-prefixes <ip-cũ-1> <ip-cũ-2> <ip-mới>
```

Tài khoản có bật security defaults nên `az login --use-device-code` bị chặn; dùng `az login --tenant 654f7238-d92b-48cf-9d3f-470c5bfbebd5` để đăng nhập qua trình duyệt.

## Build và triển khai

Build bằng đúng phiên bản Unity ghim trong `ProjectVersion.txt` (`6000.3.30f1`); bản cũ hơn sẽ migrate lại asset URP và build thất bại. Sau khi [build Server_Linux](dedicated-server-setup.md#hướng-dẫn-build-dedicated-server), chạy script triển khai từ Git Bash, WSL hoặc macOS:

```sh
./scripts/deployment/deploy-match-server.sh
```

Script đóng gói `builds/server/linux-x64/`, ghi commit vào `BUILD_COMMIT` (thêm hậu tố `-dirty` nếu `ScrappyGoblins/Assets` có thay đổi chưa commit), giải nén vào `/opt/scrappy-goblins/server/releases/<thời-điểm>-<commit>`, trỏ symlink `current`, cài [`scrappy-match.service`](../../../scripts/deployment/scrappy-match.service) rồi khởi động lại dịch vụ. Script chỉ báo thành công khi file sức khỏe `/run/scrappy-match/health.json` chuyển sang `"ready"`, và giữ năm release gần nhất để rollback.

Cấu hình trận nằm trong `/etc/scrappy-goblins/match-server.env` (mặc định `SG_SERVER_MATCH_FORMAT=1v1`, `SG_SERVER_MAX_CLIENTS=4`); script không ghi đè file này nếu đã tồn tại. Danh sách biến hợp lệ xem tại [cấu hình lắng nghe](dedicated-server-setup.md#cấu-hình-lắng-nghe-và-nguyên-tắc-fail-fast).

Để bật xác thực vé vào trận (BE-003) và cộng Coins sau trận (BE-005), đặt thêm trong `/etc/scrappy-goblins/match-server.env` (khớp với biến môi trường phía Docker Compose của Nakama):

- `SG_SERVER_ADMISSION_KEY` (khớp `SG_SERVER_ADMISSION_KEY` trên Nakama): khóa HMAC xác thực vé vào trận.
- `SG_SERVER_NAKAMA_HTTP_KEY` (khớp `NAKAMA_RUNTIME_HTTP_KEY` trên Nakama): khóa gọi server-to-server RPC `economy_submit_match_result`.

Server chạy theo nguyên tắc fail-closed: nếu đặt `SG_SERVER_NAKAMA_HTTP_KEY` mà thiếu `SG_SERVER_ADMISSION_KEY`, server sẽ ghi lỗi và **không** gửi phần thưởng Coins (tránh cộng nhầm cho `UserId` chưa xác thực). Giao tiếp Match Server → Nakama diễn ra nội bộ trên cùng VM qua HTTP cổng `7350` (kể cả bản release).

## Vận hành

```sh
ssh scrappy-azure 'cat /run/scrappy-match/health.json'
ssh scrappy-azure 'sudo journalctl -u scrappy-match -f'
ssh scrappy-azure 'sudo journalctl -u scrappy-match --no-pager | grep -E "NET-00[23]"'
ssh scrappy-azure 'sudo systemctl restart scrappy-match'
ssh scrappy-azure 'cat /opt/scrappy-goblins/server/current/BUILD_COMMIT'
```

Sau khi đổi file env, chạy `sudo systemctl restart scrappy-match`. Server tự khởi động lại sau 3 giây nếu tiến trình thoát; dòng `[NET-002][FATAL]` lặp lại trong journal nghĩa là cấu hình sai.

Để rollback, trỏ lại `current` về release trước rồi khởi động lại:

```sh
ssh scrappy-azure 'ls -1t /opt/scrappy-goblins/server/releases'
ssh scrappy-azure 'sudo ln -sfn /opt/scrappy-goblins/server/releases/<release> /opt/scrappy-goblins/server/current && sudo systemctl restart scrappy-match'
```

Bản server prototype trước `NET-002` vẫn còn tại `/opt/scrappy/match-server`, unit cũ lưu ở `/etc/systemd/system/scrappy-match.service.pre-net002.bak`. Chỉ khôi phục unit này khi cần so sánh hành vi cũ, vì client hiện tại dùng giao thức `SG-NET-001` không tương thích với bản prototype.

Nakama do Docker Compose quản lý độc lập với Match Server:

```sh
ssh scrappy-azure 'cd /opt/scrappy/Server && sudo docker compose ps'
ssh scrappy-azure 'cd /opt/scrappy/Server && sudo docker compose logs --tail 100 nakama'
```
