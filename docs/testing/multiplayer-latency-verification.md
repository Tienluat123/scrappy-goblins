# TEST-001 & INT-001 Multiplayer & Latency Verification

## Environment & Commit
- **Base commit (`develop`):** `0cdb66e` (PR #115 merged)
- **Branch:** `feat/TEST-001-multiplayer-latency`
- **OS / Editor:** Windows 11, Unity `6000.3.6f1` (`-batchmode`)
- **Networking packages:** Netcode for GameObjects `2.14.0`, Unity Transport `2.6.0`, Multiplayer Tools `2.2.13` (`NetworkSimulator`)

## Test Results Summary

| Suite / Scope | Result | Notes |
| --- | --- | --- |
| **EditMode** (`-testPlatform EditMode`) | **325 / 325 PASS** | 0 failed, 0 skipped; includes `Test001_DroppedTerrainDelta_TriggersBaselineResyncAndConverges_AndRejectsWrongOwnerAndDuplicateCommands` |
| **PlayMode — Online NGO Loopback** (`-testFilter OnlineMultiplayerPlayModeTests`) | **3 / 3 PASS** | 0 failed, 0 skipped; real NGO `NetworkManager` + `UnityTransport` loopback (`127.0.0.1`) |
| **PlayMode — Full Suite** (`-testPlatform PlayMode`, `-batchmode`) | **13 / 20 PASS** | All 13 non-`InputTestFixture` tests passed (including all 3 NGO tests, `MenuHudPlayModeTests`, `OfflineHotseat2v2PlayModeTests`, `InputCameraPlayModeTests`). The 7 failures are pre-existing `InputTestFixture` tests (`Control 'Key:/Keyboard/...' does not have an associated state` under `-batchmode` on `6000.3.6f1`). |

## TEST-001 (#89) & INT-001 (#88) Acceptance Matrix

| Check | Test | Outcome | Verified Behaviour |
| --- | --- | --- | --- |
| **1v1 NGO commands, Energy, terrain, turn progression** | `Online1v1_RealNgo_CommandsEnergyTerrainWrongOwnerDuplicateAndTurnProgression` | **PASS** | 2 real NGO clients admitted; `ClientStateReplica.IsReady == true`; 2 `GoblinView`s spawned; `DigCommand` spends active actor's Energy and advances terrain to rev 1 across both clients; `EndTurnCommand` advances turn and flips `ActiveTeam` on both clients. |
| **2v2 NGO ActTogether, per-goblin Energy, turn progression** | `Online2v2_FourRealNgoClients_ActTogetherPerGoblinEnergyAndTurnProgression` | **PASS** | 4 real NGO clients admitted (2 TeamA, 2 TeamB); 4 `GoblinView`s spawned per client; teammate 1 `Dig` + `EndTurn` spends only teammate 1's Energy while keeping `TurnPhase.ActTogether`; teammate 2 `Dig` + `EndTurn` advances turn and converges across all 4 clients. |
| **Wrong-owner & off-turn command rejection** | `Online1v1_RealNgo_...` (PlayMode) & `Test001_DroppedTerrainDelta_...` (EditMode) | **PASS** | Client `NetworkActionRequestSender` blocks actor spoofing (`SubmissionStatus.NotSent`); `CommandGateway` rejects mismatched `CommandContext.ActorId` (`ActionError.Unauthorized`) and off-turn commands (`ActionStatus.Rejected`) with zero Energy or terrain mutation. |
| **Duplicate command idempotency & conflict rejection** | `Online1v1_RealNgo_...` (PlayMode) & `Test001_DroppedTerrainDelta_...` (EditMode) | **PASS** | Re-sending identical `RequestId` returns the cached `CommandResult` without re-mutating Energy or terrain; re-sending the same `RequestId` with a modified payload is rejected with `ActionError.RequestConflict` and zero mutation. |
| **Terrain resynchronization convergence** | `Test001_DroppedTerrainDelta_TriggersBaselineResyncAndConverges_AndRejectsWrongOwnerAndDuplicateCommands` | **PASS** | Dropping rev 1 `TerrainDeltaMessage` for client 2 triggers `BaselineRequested` via `EnsureTerrainExpected`, preserves the bound `TerrainMask` instance, and converges both clients to identical cells at rev 2. |
| **~150 ms simulated RTT (75 ms client-only one-way delay)** | `Online1v1_Simulated150MsRtt_ClientOnly75MsOneWayDelay_ConvergesCleanly` | **PASS** | `NetworkSimulator` (`packetDelayMs = 75`, `jitter = 0`, `loss = 0`) applied **only** on client endpoints (0 ms on server); measured `DigCommand` round-trip >= 100 ms; `EndTurnCommand` + terrain rev 1 converge cleanly across both clients. |

## Non-blocking Observations / Follow-ups
- **Mid-session control-revision reassignment:** `MatchSessionManager.HandleAssignmentMessage` intentionally defers mid-session seat reassignment to **NET-008**.
- **Client visual smoothing:** `OnlineClientViewSync` applies authoritative positions directly from snapshots without interpolation (acceptable for M-02; can be smoothed later if needed).
