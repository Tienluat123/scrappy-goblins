# Gameplay & Terrain Synchronization (NET-005)

**Issue:** [#84](https://github.com/Tienluat123/scrappy-goblins/issues/84) · **Assembly:** `ScrappyGoblins.Online` (`Assets/_Game/Online/Networking/`)

## Overview

NET-005 synchronizes authoritative match, turn/round/phase, character, energy, weapon selection/charge, projectile, wind, match result, and destructible terrain state from the Dedicated Server to admitted clients without running gameplay rules on clients.

## Named Messages (`StateSyncCodec`)

| Message | Direction | Delivery | Purpose |
| --- | --- | --- | --- |
| `SG.StateBaseline` | S → C | `ReliableFragmentedSequenced` | Full recipient-scoped baseline on admission or `FullState` resync |
| `SG.StateDelta` | S → C | `ReliableFragmentedSequenced` | Recipient-scoped state update + committed `ConfirmedGameplayEvent` batch |
| `SG.MotionSnapshot` | S → C | `Unreliable` | 20 Hz movement and live projectile position/velocity samples |
| `SG.TerrainDelta` | S → C | `ReliableFragmentedSequenced` | Authoritative `TerrainCarve` with `BaseRevision` → `TerrainRevision` |
| `SG.TerrainBaseline` | S → C | `ReliableFragmentedSequenced` | Chunked 2-bit-packed `TerrainMask` baseline with FNV-1a checksum |
| `SG.BaselineRequest` | C → S | `ReliableSequenced` | Client resync request (`FullState` or `Terrain`), rate-limited on server |

## Key Behaviors

- **Recipient scoping (MOD-19):** `ServerStateSync` reads `IStateSyncSource.ReadHudFor(actorId)` per admitted recipient and filters `EnergyChangedEvent` so clients never receive another player's private Energy, weapon selection, or charge state.
- **D8 reconciliation:** Consecutive `EnergyChangedEvent`s for the same actor within a flush window coalesce into a single event (`earliest.Previous` → `latest.Current` at `latest.MatchRevision`) flushed at `DefaultStateSyncHz` (20 Hz). Discrete events (`TurnStarted`, `DamageApplied`, `ProjectileSpawned`, `ProjectileExploded`, `TerrainChanged`, `MatchEnded`, etc.) flush immediately.
- **No duplicate projectiles or match results:** `ClientStateReplica` reconciles live projectiles by `ProjectileId` and ignores stale `MatchRevision` / `ServerTick` packets. `ApplyMotionSnapshot` only updates already-live projectiles and never resurrects removed ones. `ConfirmedGameplayEvent`s are deduplicated by `EventId`, and `MatchEndedEvent` is suppressed after `Result` is set.
- **Terrain gap detection & resync:** `ClientTerrainReplica` applies sequential carves (`BaseRevision == Revision && TerrainRevision == Revision + 1`). Any gap transitions to `TerrainSyncStatus.Resyncing`, buffers newer deltas, pauses `ClientStateReplica.IsReady`, and requests a `Terrain` baseline. Chunked baselines are verified with FNV-1a before replacing the mask and replaying buffered deltas; local collider readiness (`Pending`/`Ready`/`Faulted`) is tracked separately from mask revision.

## Integration Hooks

- **Dedicated Server:** `DedicatedServerBootstrap.StateSync` (`ServerStateSyncRouter`, also exposed as `MatchSessionManager.ServerStateSync`) ticks in `FixedUpdate()` and binds/unbinds with the NGO server. Match composition attaches an `IStateSyncSource` via `AttachSource(source)`.
- **Online Client:** `MatchSessionManager.OnlineState` (`ClientStateReplica`) and `OnlineStateReceiver` (`ClientStateSyncReceiver`) are created when the seat assignment arrives and disposed on session stop/failure, providing `IGameStateReader` and `IGameplayEventSource` to `MatchComposition.CreateOnlineClient(...)`.
