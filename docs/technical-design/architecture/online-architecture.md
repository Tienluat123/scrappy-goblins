# Kiến trúc hệ thống Online

**DOC-001**, liên kết [task #67](https://github.com/Tienluat123/scrappy-goblins/issues/67). Tài liệu này mô tả chi tiết luồng chạy thực tế của chế độ Online (Client, Nakama Backend và Dedicated Match Server), bổ sung cho tổng quan tại [architecture.md](architecture.md).

## Tổng quan tiến trình và ranh giới thẩm quyền

Scrappy Goblins tách rõ ba tiến trình khi chơi online: **Unity Client** chỉ gửi yêu cầu và hiển thị trạng thái; **Nakama Backend** quản lý tài khoản, phòng lobby, sở hữu tướng/cosmetic và ví tiền; **Dedicated Match Server** chạy cùng logic `Core` và `Gameplay` để quyết định duy nhất trạng thái trận đấu. Nakama không mô phỏng physics hay luật trong trận.

```mermaid
flowchart LR
    subgraph Client["Unity Client"]
        AuthC["NakamaAuthService<br/>NakamaLobbyService<br/>NakamaShopService"]
        SessionC["MatchSessionManager<br/>NetworkActionRequestSender"]
        ReplicaC["ClientStateReplica<br/>ClientTerrainReplica<br/>OnlineClientViewSync"]
    end

    subgraph Backend["Nakama Backend (Lua + PostgreSQL)"]
        LobbyB["lobby.lua<br/>lobby_room.lua"]
        EconB["economy.lua"]
        DB["PostgreSQL<br/>(economy / profile)"]
    end

    subgraph Server["Dedicated Match Server (NGO + Unity Transport)"]
        BootS["DedicatedServerBootstrap<br/>MatchAdmissionService<br/>MatchRoster"]
        AuthS["CommandGateway<br/>DedicatedServerMatchAuthority"]
        SyncS["ServerStateSync<br/>ServerDisconnectController<br/>ServerMatchResultSubmitter"]
    end

    AuthC <-->|"HTTP/gRPC + Socket<br/>(Auth, Lobby, Shop)"| LobbyB
    AuthC <-->|"RPC"| EconB
    LobbyB --> DB
    EconB --> DB
    SessionC -->|"UDP / NGO<br/>Admission Ticket + Commands"| BootS
    BootS --> AuthS
    AuthS --> SyncS
    SyncS -->|"UDP / NGO<br/>Terrain & State Sync (Wire v13)"| ReplicaC
    SyncS -.->|"HTTP Runtime Key<br/>(Post-Match Rewards)"| EconB
```

| Tiến trình | Thành phần chính | Quyền quyết định |
| --- | --- | --- |
| Unity Client | `NakamaAuthService`, `NakamaLobbyService`, `NakamaShopService`, `MatchSessionManager`, `ClientStateReplica`, `ClientTerrainReplica`, `OnlineClientViewSync` | Input cục bộ, camera, UI, VFX/SFX; không sửa Health, Energy, terrain hay tài nguyên |
| Nakama Backend | `backend/modules/lobby.lua`, `backend/modules/lobby_room.lua`, `backend/modules/economy.lua`, PostgreSQL `16.8-alpine` | Tài khoản, phòng lobby, kiểm tra sở hữu tướng/cosmetic, cấp admission ticket ký HMAC-SHA256, cộng Coins sau trận |
| Dedicated Match Server | `DedicatedServerBootstrap`, `MatchAdmissionService`, `MatchRoster`, `CommandGateway`, `DedicatedServerMatchAuthority`, `ServerStateSync`, `ServerDisconnectController`, `ServerMatchResultSubmitter` | Xác thực ticket, kiểm tra command, mô phỏng vật lý 2D, đồng bộ state/terrain, xử lý disconnect/bot takeover và gửi kết quả trận |

Khi biến môi trường `SG_SERVER_ADMISSION_KEY` chưa được đặt (chỉ dùng cho môi trường dev nội bộ theo giới hạn BE-003), ticket không có chữ ký vẫn được chấp nhận; trong môi trường triển khai phải cấu hình khóa bí mật khớp giữa Nakama và Dedicated Server để chống giả mạo ghế hoặc cosmetic.

## Luồng vòng đời trận Online

Trận online đi qua bốn chặng: đăng nhập và vào phòng qua Nakama, xác thực admission ticket và khởi tạo trận trên Dedicated Server, đồng bộ baseline kèm cosmetic một lần, sau đó lặp Act/Resolve và chốt thưởng khi kết thúc.

```mermaid
sequenceDiagram
    participant C as Unity Client
    participant N as Nakama (lobby_room.lua / economy.lua)
    participant S as Dedicated Match Server

    C->>N: Sign in (NakamaAuthService)
    C->>N: Join lobby, pick hero, Ready (lobby_room.lua)
    N->>N: Check hero ownership & read economy/profile
    C->>N: Host fills empty slots with AI (set_bot, optional)
    C->>N: Host calls start_match
    N->>N: Re-read equipped cosmetics, mint HMAC-SHA256 ticket (AdmissionTicketCodec)
    N-->>C: Allocation DTO (address, port, arenaId, ticket)

    C->>S: Connect via NGO with admission ticket
    S->>S: MatchAdmissionService verifies ticket & MatchRoster assigns seat + actorCosmetics
    S->>S: DedicatedServerMatchAuthority.Start()
    S-->>C: SG.TerrainBaseline (chunked, FNV-1a checksum)
    S-->>C: SG.StateBaseline (WireVersion 16, includes ActorCosmetics)
    C->>C: OnlineClientViewSync calls ShowGoblins(views, cosmetics)

    loop Act / Resolve Turns
        C->>S: Action command (NetworkActionRequestSender)
        S->>S: CommandGateway checks seat, revision, idempotency, rate limit
        S->>S: ActionDispatcher executes & MatchService ticks
        S-->>C: StateDelta / TerrainDelta
    end

    S->>N: ServerMatchResultSubmitter posts match result (economy.lua)
```

Ticket của mọi người chơi trong trận mang cùng danh sách AI (`bots`: đội, tướng, độ khó). `MatchRoster` giữ các ghế đó cho AI nên trận bắt đầu khi đủ người chơi còn lại, và `ServerDisconnectController` chạy `BotController` cho chúng từ đầu trận. Nakama và Dedicated Server phải được triển khai cùng phiên bản: server cũ bỏ qua `bots` và chờ mãi các ghế AI.

`ActorCosmetics` chỉ được gửi một lần trong `StateBaselineMessage` (layout `StateSyncCodec.WireVersion = 16`) để tránh lặp dữ liệu trong từng `StateDeltaMessage`. Phía Client, `OnlineClientViewSync` dựng bản đồ `GoblinCosmetics` theo `ActorId` và chuyển vào `ClientPresentationRoot.ShowGoblins(views, cosmetics)`. Các ID không hợp lệ hoặc không sở hữu sẽ được vẽ trống thay vì chặn vào trận.

## Ngắt kết nối, Bot tiếp quản và Kết nối lại

Trong trận đang chạy, `MatchRoster.LockSeatsForMatch()` giữ lại ghế của người chơi mất kết nối và không cho người lạ chiếm ghế. `ServerDisconnectController` quản lý cửa sổ chờ trước khi chuyển giao cho `BotController` và nâng `ControlRevision` thông qua `SessionAssignment.WithRevision(controlRevision, lastRequestId)` để bảo toàn `Cosmetics` và chặn mọi command cũ.

```mermaid
stateDiagram-v2
    [*] --> Connected: Ticket admitted (MatchRoster)
    Connected --> Disconnected: Connection lost (LockSeatsForMatch)
    Connected --> Abandoned: Forfeit message
    Disconnected --> Connected: Reconnect within window
    Disconnected --> BotTakeover: Grace window expired
    BotTakeover --> Connected: Reconnect (resume at next team turn)
    BotTakeover --> Abandoned: Match forfeited
    Abandoned --> [*]
```

Khi người chơi quay lại, `MatchAdmissionService` khôi phục ghế đã đặt, cập nhật `LastRequestId` để `ClientInputIdentity.AdvanceLastRequestId(...)` không xung đột với bộ đệm chống lặp trên `CommandGateway`, và trả quyền điều khiển ở lượt tiếp theo của đội (hoặc ngay lập tức nếu kịp trước timeout). Client kết nối lại nhận baseline terrain và state chuẩn từ `ServerStateSync` (`ResolveMatchSnapshot` cuối mỗi pha `Resolve` chỉ phục vụ kiểm chứng/test). Khi ghế chuyển sang `Abandoned`, người chơi không thể vào lại nhưng bot vẫn tiếp tục điều khiển goblin đó cho tới hết trận. Ngoài ra, `MatchRoster.GetCosmeticAssignments()` tự động fallback về `_reservedSeats` nếu người chơi đang mất kết nối đúng lúc authority được khởi tạo.

## Đối xứng Offline và Online

Cả chế độ Offline và Online đều dùng chung `Core`, `Gameplay` và `Presentation`; `MatchComposition` (`ScrappyGoblins/Assets/_Game/Bootstrap/MatchComposition.cs`) chỉ thay đổi adapter kết nối và nguồn đọc state.

| Vai trò | Offline / Hot-seat | Online |
| --- | --- | --- |
| Authority & mô phỏng | `LocalHotseatMatch` | `DedicatedServerMatchAuthority` |
| Cài đặt scene | `OfflineArenaInstaller` | `OnlineArenaInstaller` |
| Gửi command | `LocalActionRequestSender` | `NetworkActionRequestSender` → `CommandGateway` |
| Đọc state trên Client | Trực tiếp từ `GameStateReader` cục bộ | `ClientStateReplica` + `ClientTerrainReplica` |
| Đồng bộ hình ảnh Client | Spawn trực tiếp trong `LocalHotseatMatch` | `OnlineClientViewSync` → `ClientPresentationRoot.ShowGoblins` |

## Tài liệu kỹ thuật liên quan

| Chủ đề | Tài liệu |
| --- | --- |
| Kiến trúc tổng thể & nguyên tắc | [architecture.md](architecture.md) |
| Các Design Patterns trong code | [design-patterns.md](design-patterns.md) |
| Hợp đồng networking & backend | [networking-backend-contracts.md](../contracts/networking-backend-contracts.md) |
| Vòng đời phiên trận & kết nối | [match-session.md](../unity/match-session.md) |
| Định tuyến command & gateway | [command-routing.md](../unity/command-routing.md) |
| Đồng bộ state, terrain & WireVersion | [state-sync.md](../unity/state-sync.md) |
| Cài đặt Nakama Backend | [backend-nakama-setup.md](../unity/backend-nakama-setup.md) |
| Cài đặt & triển khai Dedicated Server | [dedicated-server-setup.md](../unity/dedicated-server-setup.md), [azure-deployment.md](../unity/azure-deployment.md) |
