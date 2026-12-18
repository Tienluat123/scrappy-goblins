# Thiết lập Nakama và cơ sở dữ liệu cục bộ

**BE-001**, phiên bản `0.1.0`

Khôi phụ trách, phối hợp với Luật và Khoa

Cập nhật ngày 11/12/2026 tại [task #14](https://github.com/Tienluat123/scrappy-goblins/issues/14)

## Phạm vi và phiên bản tương thích

Tài liệu này cung cấp cấu hình Docker Compose cục bộ cho cụm dịch vụ **Nakama** và **PostgreSQL** theo kiến trúc [DES-001](../architecture/architecture.md). Bước `BE-001` chuẩn bị hạ tầng dịch vụ có thể tái lập trên Windows, macOS (Intel/Apple Silicon) và Linux cho các task xác thực tài khoản, profile, lobby, matchmaking và lưu trữ dữ liệu về sau. Các luồng đăng nhập, phòng chờ, matchmaking hay cấp phát Match Server sẽ được triển khai ở những task backend tiếp theo, không nằm trong phạm vi cấu hình nền tảng này.

| Thành phần | Phiên bản pin | Vai trò |
| --- | --- | --- |
| Nakama Server | `registry.heroiclabs.com/heroiclabs/nakama:3.37.0` | Dịch vụ tài khoản, session, lobby, matchmaking, storage và Admin Console |
| PostgreSQL | `postgres:16.8-alpine` | Cơ sở dữ liệu quan hệ lưu trữ bền vững cho Nakama |
| Nakama Unity SDK | `com.heroiclabs.nakama-unity@3.23.0` | Gói client trong `ScrappyGoblins/Packages/manifest.json` kết nối tới cổng `7350` |

Cấu hình nằm gọn trong thư mục `backend/`:

```text
backend/
├── modules/                 Thư mục mount chỉ đọc vào /nakama/data/modules cho server module sau này
└── nakama/
    ├── .env.example         Mẫu biến môi trường cục bộ (được track trong Git)
    ├── .env                 Biến môi trường máy cá nhân (bị .gitignore loại trừ, không commit)
    ├── docker-compose.yml   Định nghĩa dịch vụ postgres, nakama, healthcheck và named volume
    └── local.yml            Cấu hình phi nhạy cảm của node scrappy-nakama
```

## Biến môi trường và bảo mật thông tin cấu hình

Không có mật khẩu hay khóa bí mật nào được ghi cứng trong `docker-compose.yml` hoặc `local.yml`. Toàn bộ thông tin đăng nhập cơ sở dữ liệu, tài khoản Admin Console và các khóa cấu hình đều được nạp từ file `backend/nakama/.env` trên từng máy phát triển (đã được `.gitignore` ở gốc repository loại trừ). Chỉ `NAKAMA_SOCKET_SERVER_KEY` là khóa kết nối cần khớp với `Nakama.Client` phía Unity, còn `NAKAMA_RUNTIME_HTTP_KEY`, `NAKAMA_SESSION_ENCRYPTION_KEY` và `NAKAMA_REFRESH_ENCRYPTION_KEY` chỉ dùng phía backend tin cậy và không được nhúng vào Game Client.

Giá trị `POSTGRES_USER` và `POSTGRES_PASSWORD` trong `.env` được ghi ở dạng chuỗi thô cho PostgreSQL; entrypoint của container Nakama sẽ tự mã hóa phần trăm (percent-encode theo RFC 3986) khi ghép URI `--database.address`, nên mật khẩu chứa ký tự đặc biệt như `/`, `%`, `@` hoặc `:` vẫn hoạt động mà không cần tự mã hóa thủ công trong `.env`. Lưu ý riêng: Docker Compose nội suy
(interpolate) ký tự `$` trong giá trị `.env`, nên `$` phải viết thành `$$` hoặc bọc toàn bộ giá trị
trong dấu nháy đơn (ví dụ `POSTGRES_PASSWORD='pa$word'`).

Nếu chạy `docker compose` khi chưa tạo file `.env`, Docker Compose sẽ dừng ngay từ bước kiểm tra cấu hình kèm thông báo hướng dẫn sao chép `backend/nakama/.env.example` sang `backend/nakama/.env`. Biến `NAKAMA_BIND_IP` mặc định là `127.0.0.1` để chỉ mở các cổng phát triển trên máy cục bộ; khi cần thử kết nối từ thiết bị khác trong mạng LAN, thành viên chỉ cần đổi `NAKAMA_BIND_IP=0.0.0.0` trong file `.env` cá nhân mà không sửa file chung.

> **Cảnh báo LAN:** `NAKAMA_BIND_IP=0.0.0.0` mở Nakama API (`7349`/`7350`) và Admin Console (`7351`) cho toàn
> bộ mạng LAN; phải đổi mật khẩu admin/DB mặc định trong template trước khi dùng. PostgreSQL luôn bind
> `127.0.0.1` bất kể `NAKAMA_BIND_IP`.

### Follow-up

Unity mặc định `insecureHttpOption=0` chặn HTTP thuần tới Nakama (`http://`). Từ `BE-002`, `PlayerSettings` dùng `insecureHttpOption=1` (`DevelopmentOnly`): chỉ cho phép HTTP trong Editor và Development Build để thử với Docker cục bộ, còn Release Build vẫn bắt buộc HTTPS.

## Thứ tự khởi động, Migration và các Endpoint

Khi khởi chạy project Docker Compose `scrappy-goblins-backend`, các container tuân theo thứ tự phụ thuộc có kiểm tra sức khỏe (`healthcheck`):

1. **`postgres` (`scrappy-goblins-postgres`):** Khởi tạo hoặc gắn lại named volume `scrappy-goblins-backend_postgres_data` tại `/var/lib/postgresql/data`, sau đó chạy `pg_isready` mỗi `3s` cho tới khi đạt trạng thái `healthy`.
2. **Migration (`nakama migrate up`):** Chỉ sau khi `postgres` đạt `healthy`, container `scrappy-goblins-nakama` mới chạy `/nakama/nakama migrate up` để áp dụng schema database một cách idempotent (áp dụng `18` migration ở lần tạo mới, `0` thay đổi ở các lần khởi động lại tiếp theo).
3. **`nakama` (`scrappy-goblins-nakama`):** Chuyển sang tiến trình chính `exec /nakama/nakama --config /nakama/data/local.yml` và chạy `/nakama/nakama healthcheck` định kỳ cho đến khi đạt `healthy`.

| Dịch vụ / Endpoint | Địa chỉ mặc định | Mục đích sử dụng |
| --- | --- | --- |
| Nakama Client HTTP / WebSocket | `http://127.0.0.1:7350` | Endpoint cho `Nakama.Client` trong Unity (`scheme: http`, `host: 127.0.0.1`, `port: 7350`, `serverKey` khớp `NAKAMA_SOCKET_SERVER_KEY`) |
| Nakama Health Check | `http://127.0.0.1:7350/healthcheck` | Kiểm tra trạng thái sống của server (trả về HTTP `200 OK` khi sẵn sàng) |
| Nakama gRPC | `127.0.0.1:7349` | Cổng giao tiếp gRPC của Nakama |
| Nakama Admin Console | `http://127.0.0.1:7351` | Giao diện quản trị web (đăng nhập bằng `NAKAMA_CONSOLE_USER` / `NAKAMA_CONSOLE_PASSWORD` trong `.env`) |
| PostgreSQL | `127.0.0.1:5432` | Kết nối công cụ kiểm tra DB cục bộ (container nội bộ luôn giao tiếp qua `postgres:5432`) |

Các cổng TCP `7349`–`7351` và `5432` hoàn toàn tách biệt với cổng `UDP 7777` của Unity Match Server đã quy định ở bước `NET-001`. Trong Unity `PlayerSettings`, `insecureHttpOption` đặt ở mức `1` (`DevelopmentOnly`) để Editor và Development Build kết nối được Nakama cục bộ qua HTTP, còn môi trường triển khai và Release Build vẫn bắt buộc HTTPS.

## Hướng dẫn khởi chạy, dừng và kiểm tra lưu trữ bền vững

Chạy các lệnh sau từ thư mục gốc repository `scrappy-goblins/`:

### 1. Tạo file `.env` cục bộ (chỉ cần làm lần đầu)

Trên macOS / Linux (hoặc Git Bash):

```sh
cp backend/nakama/.env.example backend/nakama/.env
```

Trên Windows PowerShell:

```powershell
Copy-Item backend/nakama/.env.example backend/nakama/.env
```

Nên thay hai giá trị `POSTGRES_PASSWORD` và `NAKAMA_CONSOLE_PASSWORD` trong `backend/nakama/.env` bằng mật khẩu cục bộ của máy mình trước lần khởi chạy đầu tiên.

### 2. Khởi chạy và kiểm tra sức khỏe dịch vụ

```sh
docker compose --project-directory backend/nakama up -d --wait
docker compose --project-directory backend/nakama ps
curl -i http://127.0.0.1:7350/healthcheck
```

Khi cả `scrappy-goblins-postgres` và `scrappy-goblins-nakama` hiển thị trạng thái `healthy` và `/healthcheck` trả về `HTTP/1.1 200 OK`, có thể mở `http://127.0.0.1:7351` trên trình duyệt để vào Admin Console. Để theo dõi log thời gian thực:

```sh
docker compose --project-directory backend/nakama logs -f nakama
```

### 3. Khởi động lại, dừng dịch vụ và bảo toàn dữ liệu

Dữ liệu PostgreSQL nằm trong Docker named volume `scrappy-goblins-backend_postgres_data`, tách khỏi vòng đời container. Các thao tác khởi động lại hoặc dừng bình thường dưới đây giữ nguyên tài khoản, schema và dữ liệu phát triển:

```sh
# Khởi động lại tiến trình nhưng giữ nguyên dữ liệu
docker compose --project-directory backend/nakama restart

# Dừng và gỡ container nhưng vẫn giữ nguyên volume dữ liệu cho phiên làm việc sau
docker compose --project-directory backend/nakama down
```

Chỉ khi muốn xóa trắng toàn bộ cơ sở dữ liệu cục bộ để khởi tạo lại từ đầu mới thêm cờ `-v`:

```sh
docker compose --project-directory backend/nakama down -v
```

## Xử lý sự cố thường gặp

| Triệu chứng | Nguyên nhân phổ biến | Cách khắc phục |
| --- | --- | --- |
| `required variable ... is missing a value` | Chưa tạo file `backend/nakama/.env` từ `.env.example` | Sao chép `.env.example` sang `.env` trong `backend/nakama/` rồi chạy lại lệnh |
| `Cannot connect to the Docker daemon` hoặc lỗi named pipe `dockerDesktopLinuxEngine` | Docker Desktop / `dockerd` chưa chạy | Mở Docker Desktop (hoặc dịch vụ Docker trên Linux/macOS) và chờ engine sẵn sàng |
| `Bind for 127.0.0.1:5432 failed: port is already allocated` | Máy đã có dịch vụ PostgreSQL cài trực tiếp đang chiếm cổng `5432` | Đổi `POSTGRES_PORT=5433` trong `backend/nakama/.env`; Nakama vẫn kết nối nội bộ tới `postgres:5432` bình thường |
| `password authentication failed for user` khi khởi động lại | Đổi `POSTGRES_PASSWORD` trong `.env` sau khi volume `postgres_data` đã được khởi tạo với mật khẩu cũ | Đặt lại mật khẩu khớp volume cũ, hoặc chạy `docker compose --project-directory backend/nakama down -v` nếu muốn tạo lại DB sạch |
| `Name must be 1-16 characters` trong log Nakama | Trường `name` trong `local.yml` dài quá giới hạn `16` ký tự của Nakama | Giữ `name` ngắn gọn từ `1`–`16` ký tự (mặc định `scrappy-nakama`) |
