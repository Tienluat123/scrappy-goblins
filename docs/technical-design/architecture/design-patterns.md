# Các Design Patterns trong Scrappy Goblins

**DOC-001**, liên kết [task #67](https://github.com/Tienluat123/scrappy-goblins/issues/67). Tài liệu này liệt kê các design pattern thực tế đang chạy trong mã nguồn `ScrappyGoblins/Assets/_Game/`, kèm đường dẫn file chính xác để từng thành viên có thể chỉ ra và giải thích trực tiếp khi bảo vệ đồ án.

## Bản đồ pattern theo tầng module

```mermaid
flowchart LR
    subgraph Patterns["Design Patterns"]
        State["State"]
        Cmd["Command"]
        Strat["Strategy"]
        Obs["Observer"]
        Pool["Object Pool"]
        Mem["Memento / Snapshot"]
        Adapt["Adapter & Composition Root"]
    end

    subgraph Layers["Codebase Layers"]
        Core["Core<br/>(MOD-01–04)"]
        GP["Gameplay<br/>(MOD-05–16)"]
        Online["Online / Persistence<br/>(MOD-17–22)"]
        Pres["Presentation<br/>(MOD-23–28)"]
        Boot["Bootstrap"]
    end

    State --> Core
    State --> Online
    Cmd --> Core
    Cmd --> Online
    Strat --> Online
    Obs --> GP
    Obs --> Online
    Obs --> Pres
    Pool --> Pres
    Mem --> Online
    Mem --> Boot
    Adapt --> Online
    Adapt --> Boot
```

## 1. State

**Vấn đề giải quyết:** Kiểm soát chặt chẽ các pha kết nối mạng, vòng đời trận đấu và pha lượt chơi, đảm bảo hành động chỉ được phép thực thi khi ở đúng trạng thái.

- `MatchSessionStateMachine` (`ScrappyGoblins/Assets/_Game/Online/Networking/MatchSessionStateMachine.cs`): quản lý chuyển đổi trạng thái kết nối Client/Server và tạo `MatchSessionSnapshot`.
- `TurnService` (`ScrappyGoblins/Assets/_Game/Core/Turn/TurnService.cs`): sở hữu `TurnId`, `RoundNumber`, `ActiveTeam`, `TurnPhase` và trạng thái hành động của từng goblin; mọi service gameplay đều gọi `Check(...)` / `MayAct(...)` trước khi thực thi.
- `MatchService` (`ScrappyGoblins/Assets/_Game/Core/Match/MatchService.cs`): điều phối chuyển pha `ActTogether` → `Resolve` → kết thúc trận.

**Giải thích nhanh:** Thay vì dùng nhiều cờ boolean rời rạc dễ sai logic, trạng thái phiên mạng và lượt chơi được gom vào các state machine dựa trên enum (`MatchSessionStateMachine` dùng các hàm `Try...` có điều kiện bảo vệ, không phải GoF State mỗi trạng thái một class).

## 2. Command

**Vấn đề giải quyết:** Đóng gói mọi hành động người chơi/AI thành đối tượng dữ liệu để kiểm tra quyền, chống gửi trùng (idempotency), giới hạn tốc độ và gửi qua mạng bằng cùng một giao diện.

- `GameplayCommand` và các lớp con (`ScrappyGoblins/Assets/_Game/Shared/Commands.cs`): biểu diễn các hành động rời rạc như nhảy (`JumpCommand`), bắn, đào, chế tạo, kích hoạt kỹ năng. Đi bộ và ngắm dùng struct `MoveInput` và `ChargeAimInput` đi riêng qua `IActionDispatcher`.
- `IActionDispatcher` (`ScrappyGoblins/Assets/_Game/Shared/Contracts.cs`) và `ActionDispatcher` (`ScrappyGoblins/Assets/_Game/Core/ActionDispatcher.cs`): điểm vào duy nhất thực thi command sau khi kiểm tra luật.
- `IActionRequestSender` (`ScrappyGoblins/Assets/_Game/Shared/Contracts.cs`) với `LocalActionRequestSender` (`ScrappyGoblins/Assets/_Game/Online/Networking/LocalActionRequestSender.cs`) và `NetworkActionRequestSender` (`ScrappyGoblins/Assets/_Game/Online/Networking/NetworkActionRequestSender.cs`): cùng chữ ký gửi command cho Offline và Online.
- `CommandGateway` (`ScrappyGoblins/Assets/_Game/Online/Networking/CommandGateway.cs`): kiểm tra `ControlRevision`, chống lặp theo `RequestId` và rate limit trước khi chuyển command vào `IActionDispatcher`.

**Giải thích nhanh:** Mọi input của người chơi lẫn bot đều thành command đi qua `ActionDispatcher`, nên Online và Offline dùng chung một bộ luật duy nhất và server dễ kiểm tra gian lận.

## 3. Strategy

**Vấn đề giải quyết:** Hoán đổi hành vi vận chuyển command, backend dịch vụ và đầu ra âm thanh qua interface mà không sửa caller.

- Vận chuyển hành động: `IActionRequestSender` chọn giữa `LocalActionRequestSender` (Offline) và `NetworkActionRequestSender` (Online).
- Dịch vụ ngoài & chế độ demo: `IAuthService` (`NakamaAuthService` vs `DemoAuthService`), `ILobbyService` (`NakamaLobbyService` vs `DemoLobbyService`), `IShopService` (`NakamaShopService` vs `CachedShopService`).
- Đầu ra âm thanh: `IAudioOutput` (`ScrappyGoblins/Assets/_Game/Presentation/Audio/AudioManager.cs`) cho phép thay thế bằng test double trong EditMode test.

**Giải thích nhanh:** Lập trình theo interface giúp đổi giữa Offline/Online, Demo/Nakama hoặc bản thật/mock khi viết unit test mà không phải sửa code UI hay gameplay.

## 4. Observer

**Vấn đề giải quyết:** Tách biệt gameplay khỏi UI, Camera, VFX và Audio (`AP-05`); tầng hiển thị chỉ phản ứng sau khi state đã được xác nhận (`AP-09`).

- `IGameplayEventSource` (`ScrappyGoblins/Assets/_Game/Shared/Contracts.cs`) và `GameplayEventLog` (`ScrappyGoblins/Assets/_Game/Gameplay/GameplayEventLog.cs`): phát các `ConfirmedGameplayEvent` sau khi commit.
- `ViewerEventSource` (`ScrappyGoblins/Assets/_Game/Core/Match/ViewerEventSource.cs`): lọc event theo quyền nhìn của từng người nhận (ví dụ ẩn vị trí goblin đang tàng hình).
- `ClientStateReplica` (`ScrappyGoblins/Assets/_Game/Online/Networking/ClientStateReplica.cs`): phát `StateChanged` và `EventReceived` cho `OnlineClientViewSync` (`ScrappyGoblins/Assets/_Game/Bootstrap/OnlineClientViewSync.cs`), `GameplayFeedbackPresenter` (`ScrappyGoblins/Assets/_Game/Presentation/VFX/GameplayFeedbackPresenter.cs`), `MatchAudioPresenter` (`ScrappyGoblins/Assets/_Game/Presentation/Audio/MatchAudioPresenter.cs`), `GoblinViewPresenter` (`ScrappyGoblins/Assets/_Game/Presentation/Characters/GoblinViewPresenter.cs`) và `MatchHudPresenter` (`ScrappyGoblins/Assets/_Game/Presentation/UI/MatchHudPresenter.cs`).
- Cấu hình toàn cục: `GameSettings.Changed` (`ScrappyGoblins/Assets/_Game/Presentation/Settings/GameSettings.cs`) và `AudioVolumes.Changed` (`ScrappyGoblins/Assets/_Game/Presentation/Audio/AudioVolumes.cs`).

**Giải thích nhanh:** `Gameplay` không biết sự tồn tại của UI hay âm thanh; nó chỉ phát sự kiện đã commit, còn Presentation tự đăng ký lắng nghe để vẽ hiệu ứng và phát SFX.

## 5. Object Pool

**Vấn đề giải quyết:** Tránh cấp phát bộ nhớ liên tục (`Instantiate`/`Destroy`) và giật khung hình khi có nhiều vụ nổ, số damage, hiệu ứng bụi và âm thanh phát đồng thời.

- `GameplayFeedbackView` (`ScrappyGoblins/Assets/_Game/Presentation/VFX/GameplayFeedbackView.cs`): tạo sẵn cố định 48 `EffectSlot`, 12 `LabelSlot` (chữ damage/loot) và 4 `ParticleSystem` burst trong `Bind(...)`, tái sử dụng vòng tròn khi đầy slot mà không cấp phát mới lúc chạy.
- `AudioManager` (`ScrappyGoblins/Assets/_Game/Presentation/Audio/AudioManager.cs`): giữ sẵn pool 12 `AudioSource` cho SFX và phát quay vòng theo `_nextEffect`.

**Giải thích nhanh:** Hiệu ứng VFX, số damage và kênh SFX đều được tạo sẵn một lần rồi tái sử dụng vòng tròn nên không gây rác GC giữa pha giao tranh.

## 6. Memento / Snapshot

**Vấn đề giải quyết:** Lưu và khôi phục trạng thái trận đấu/profile mà không làm lộ cấu trúc nội bộ của các service.

- `MatchCheckpointData` và `GoblinCheckpointData` (`ScrappyGoblins/Assets/_Game/Shared/Persistence/PersistenceModels.cs`): ví dụ Memento rõ nhất trong dự án. `LocalHotseatMatch.CaptureCheckpoint()` (`ScrappyGoblins/Assets/_Game/Bootstrap/LocalHotseatMatch.cs`) chụp trạng thái trận Offline để `OfflineArenaInstaller` lưu qua `PersistentDataService` (`ScrappyGoblins/Assets/_Game/Online/Persistence/PersistentDataService.cs`) và `JsonFileStore` (`ScrappyGoblins/Assets/_Game/Online/Persistence/JsonFileStore.cs`), sau đó khôi phục bằng `LocalHotseatMatch.StartFromCheckpoint(...)` và `MatchService.StartFromCheckpoint(...)`.
- `GameStateSnapshot` (`ScrappyGoblins/Assets/_Game/Shared/MatchModels.cs`): ảnh chụp bất biến dùng để đồng bộ xuống Client và render UI.
- `ResolveMatchSnapshot` (`ScrappyGoblins/Assets/_Game/Bootstrap/DedicatedServerMatchAuthority.cs`): ảnh chụp bất biến cuối mỗi pha `Resolve` phục vụ kiểm chứng/test (NET-008); không dùng để khôi phục khi reconnect (Client kết nối lại nhận baseline terrain và state chuẩn từ `ServerStateSync`).

**Giải thích nhanh:** Các bản chụp bất biến vừa giúp save/load trận Offline vừa đảm bảo Client và hệ thống mạng chỉ đọc dữ liệu an toàn mà không sửa ngược state của server.

## 7. Adapter & Composition Root

**Vấn đề giải quyết:** Cô lập SDK bên thứ ba (Nakama) khỏi logic game (`AP-06`) và gom việc lắp ráp dependency theo vai trò chạy Offline/Online về một nơi.

- Adapter Nakama: `INakamaAuthBackend`/`NakamaAuthBackend` (`ScrappyGoblins/Assets/_Game/Online/Auth/`), `INakamaLobbyBackend`/`NakamaLobbyBackend` (`ScrappyGoblins/Assets/_Game/Online/Lobby/`), `INakamaEconomyBackend`/`NakamaEconomyBackend` (`ScrappyGoblins/Assets/_Game/Online/Economy/`).
- Composition Root: `MatchComposition` (`ScrappyGoblins/Assets/_Game/Bootstrap/MatchComposition.cs`) và `AuthorityServices` (`ScrappyGoblins/Assets/_Game/Core/AuthorityServices.cs`) lắp ghép bộ service phù hợp cho `Offline`, `DedicatedServer` hoặc `OnlineClient`.

**Giải thích nhanh:** Không một class `Core` hay `Gameplay` nào gọi trực tiếp Nakama SDK; mọi thứ đi qua Adapter và được `MatchComposition` nối dây tại tầng `Bootstrap`.
