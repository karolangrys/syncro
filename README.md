# Syncro

Syncro is a modular, full-stack framework for building lobby-based realtime multiplayer web games on **ASP.NET Core (.NET 10) + SignalR + Redis**, paired with a **TypeScript / React / Tailwind SDK (`@syncro/client`, `@syncro/react`, `@syncro/ui`)**.

Syncro is built around two core principles:
1. **Zero-Publish Local Linking via Git Submodule (`lib/syncro`):** Drop Syncro into any game repository as a submodule — no NuGet feeds, no npm publishing, no manual `pnpm build` step during development (Vite compiles TypeScript sources directly with live HMR), and zero duplicate React/Zod singletons.
2. **Progressive Scaling (Single-Host to Multi-Shard Cluster):** Start locally or on a small VPS in **10 lines of code** (`AddSyncroServer()` + `MapSyncro()`) using built-in `InMemory` stores (no Docker/Redis needed for local dev), and scale the **exact same game assembly** horizontally across multiple stateful SignalR shards backed by Redis with automatic dead-shard failover and timer recovery.

---

## Table of Contents

1. [Architecture & Progressive Scaling](#1-architecture--progressive-scaling)
2. [Project Layout](#2-project-layout)
3. [Linking Syncro into Your Game Repo (Git Submodule)](#3-linking-syncro-into-your-game-repo-git-submodule)
4. [Quick Start (.NET Backend)](#4-quick-start-net-backend)
5. [Implementing a Game](#5-implementing-a-game)
6. [Configuration Reference](#6-configuration-reference)
7. [SignalR Hub & Directory HTTP Protocol Reference](#7-signalr-hub--directory-http-protocol-reference)
8. [TypeScript, React & UI SDK](#8-typescript-react--ui-sdk)
9. [Persistence (In-Memory & Redis)](#9-persistence-in-memory--redis)
10. [Advanced Extensibility](#10-advanced-extensibility)
11. [Running the Samples & Tests](#11-running-the-samples--tests)

---

## 1. Architecture & Progressive Scaling

### Mode A — Single-Host (`AllInOne`)
Ideal for local development, game jams, prototypes, and single-VPS deployments. Both the Directory HTTP API (`/api/*`) and the SignalR Hub (`/syncro`) run inside **one ASP.NET Core process**:

```text
┌───────────────────────────────────────────────┐
│  Browser (React + @syncro/react + @syncro/ui) │
└───────────────────────┬───────────────────────┘
                        │ HTTP (/api) + WebSocket (/syncro)
                        ▼
        ┌───────────────────────────────┐
        │   Single ASP.NET Core Host    │
        │ AddSyncroServer + MapSyncro() │
        │  InMemory (default) or Redis  │
        └───────────────────────────────┘
```

- Uses an isolated `SyncroJwt` authentication scheme so lobby handshake JWTs never collide with your own Cookie / OIDC user authentication.
- Auto-generates an ephemeral signing key and routes SignalR connections to the incoming host URL automatically when `Directory:ShardServers` is empty.

### Mode B — Horizontally Scaled Sharded Cluster
Ideal for production deployments scaling across multiple game-server instances. Uses **Direct-to-Shard Room Routing** — all players in the same lobby connect directly over WebSocket to the owning shard (zero cross-server pub/sub overhead during active play, no SignalR backplane required):

```text
┌─────────────────────────────────────────────────────────────┐
│  Browser Client                                             │
│   1. HTTP POST → Directory API   2. WebSocket → Shard Hub   │
└──────────────┬──────────────────────────────┬───────────────┘
               ▼                              ▼
      ┌─────────────────┐            ┌────────────────────┐
      │  Directory Host │            │  Game Server Host  │
      │  (Stateless API)│            │  (Shard N of M)    │
      └────────┬────────┘            └────────┬───────────┘
               └──────────────┬───────────────┘
                              ▼
                         ┌─────────┐
                         │  Redis  │
                         └─────────┘
```

#### Automatic Shard Failover & Recovery
1. **Shard Heartbeats:** Every GameServer shard runs `ShardHeartbeatService`, periodically refreshing `syncro:shard:{InstanceId}:heartbeat` in Redis (default: every `5s` with `15s` TTL) and extending `OwnershipTtl` leases for lobbies with active connections or running server-side timers. On graceful shutdown (`SIGTERM`), the shard removes its heartbeat immediately.
2. **Health-Aware Routing & Re-Routing:** `POST /api/lobbies` only assigns new lobbies to healthy shards. If `shard-1` crashes, reconnecting clients call `POST /api/server { lobbyId }` — `Directory` detects that `shard-1`'s heartbeat expired, selects a healthy `shard-2`, updates `ILobbyRoutingStore`, atomically releases `shard-1`'s stale ownership lock, and returns `shard-2`'s `serverBaseUrl` + a fresh JWT with `aud = shard-2`.
3. **Mid-Game Role & Timer Recovery:** When players reconnect to `shard-2` and invoke `JoinLobby`, Syncro restores `LobbyPlayerRole.Playing` for all original match participants (via `ActiveLobbyGame.PlayerIds`), pushes the latest public & private game views, and reschedules active server timers from `GetGameTimers(state)`.

---

## 2. Project Layout

```text
Syncro.Submodule.props            — MSBuild properties for Git Submodule consumers
src/
  Syncro.Abstractions             — DTOs, enums, IGameLifecycle, ITimedGame, SyncroGame<...> (zero NuGet deps)
  Syncro.Server                   — Core pipeline, InMemory stores, Directory API, SignalR Hub, JWT auth
  Syncro.Persistence.Redis        — Redis store implementations, Lua CAS/locking scripts, shard health registry
samples/
  Syncro.Example.Games            — ArithmeticGame sample built on SyncroGame<...>
  Syncro.Example.DirectoryHost    — Runnable standalone Directory HTTP host
  Syncro.Example.GameServerHost   — Runnable standalone GameServer SignalR shard
packages/
  client (@syncro/client)         — Core Directory HTTP + SignalR client, Zod schemas, defineGame()
  react  (@syncro/react)          — SyncroProvider, Zustand session store, useSyncro() & useSyncroGame()
  ui     (@syncro/ui)             — Lobby, Countdown & Leaderboard UI + Tailwind preset + en/pl locales
apps/
  demo                            — Vite + React demo application
tests/
  Syncro.Tests                    — 128 unit & real-Kestrel integration tests
```

---

## 3. Linking Syncro into Your Game Repo (Git Submodule)

Add Syncro once as a submodule inside your game repository:

```bash
git submodule add https://github.com/karolangrys/syncro.git lib/syncro
```

1. **Backend (.NET):** Import `lib/syncro/Syncro.Submodule.props` in your root `Directory.Build.props`, then reference `$(SyncroAbstractionsProject)` in your game-logic project and `$(SyncroServerProject)` (+ optional `$(SyncroRedisProject)`) in your web host.
2. **Frontend (TS/React):** Add `"lib/syncro/packages/*"` to your `pnpm-workspace.yaml`, add `"@syncro/client": "workspace:*"`, `"@syncro/react": "workspace:*"`, `"@syncro/ui": "workspace:*"` to `package.json`, and import `@syncro/ui/tailwind-preset` + `@syncro/ui/styles.css`.

See **[packages/README.md](packages/README.md)** for the complete step-by-step guide, including ready-to-copy `Directory.Build.props`, `vite.config.ts`, `tailwind.config.js`, and multi-stage **Dockerfiles** for deploying your game.

---

## 4. Quick Start (.NET Backend)

### Option A: Single-Process `AllInOne` (`Program.cs`)

```csharp
using Syncro.Server;
using Syncro.Server.Core;

var builder = WebApplication.CreateBuilder(args);

// Optional: builder.Services.AddSyncroRedis(); // switches from InMemory to Redis
builder.Services.AddSyncroServer();
builder.Services.AddSyncroGamesFromAssembly(typeof(MyGame).Assembly);

var app = builder.Build();
app.UseWebSockets();
app.UseAuthentication();
app.UseAuthorization();
app.MapSyncro(); // maps /api/lobbies, /api/server, and /syncro
app.Run();
```

### Option B: Separate `Directory` + `GameServer` Shards

#### Directory Host (`Program.cs`)

```csharp
using Syncro.AspNetCore.Directory;
using Syncro.Persistence.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSyncroRedis();
builder.Services.AddSyncroDirectory();
builder.Services.AddSyncroDirectoryRateLimiting(); // optional per-IP rate limiting
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseRateLimiter();
app.UseAuthorization();
app.MapSyncroDirectoryApi(); // default prefix: /api
app.Run();
```

`DirectoryHost/appsettings.json`:

```json
{
  "Redis": { "ConnectionString": "localhost:6379" },
  "Jwt": {
    "Key": "<>=32 char HMAC-SHA256 secret shared with shards>",
    "Issuer": "syncro",
    "TokenTtlSeconds": 900
  },
  "Directory": {
    "LobbyTtl": "24:00:00",
    "ShardServers": [
      { "Id": "shard-1", "BaseUrl": "https://shard1.example.com" },
      { "Id": "shard-2", "BaseUrl": "https://shard2.example.com" }
    ]
  }
}
```

#### Game Server Shard (`Program.cs`)

```csharp
using Syncro.AspNetCore.SignalR;
using Syncro.Persistence.Redis;
using Syncro.Server;
using Syncro.Server.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSyncroRedis();
builder.Services.AddSyncroSignalR();
builder.Services.AddSyncroJwtAuthentication(); // validates SyncroJwt tokens for Shard:InstanceId
builder.Services.AddSyncroGamesFromAssembly(typeof(MyGame).Assembly);

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapSyncroHub(); // default path: /syncro
app.Run();
```

`GameServerHost/appsettings.json`:

```json
{
  "Redis": { "ConnectionString": "localhost:6379" },
  "Jwt": {
    "Key": "<same >=32 char secret as Directory>",
    "Issuer": "syncro"
  },
  "Shard": {
    "InstanceId": "shard-1",
    "LobbyTtl": "24:00:00"
  }
}
```

---

## 5. Implementing a Game

### Recommended: Strongly-Typed `SyncroGame<TState, TConfig, TPublicView, TPrivateView>`

`SyncroGame<...>` handles JSON serialization (`camelCase`), caches deserialized `TState` in memory so `ApplyMove` → `GetTimers` → `CreatePublicView` → `CreatePrivateView` never re-parses JSON per player, increments `Revision` automatically, passes all `Playing` `LobbyPlayer`s (including `UserName`) at start, and isolates server timers in `OnTimer`:

```csharp
using Syncro.Contracts;
using Syncro.Runtime.Abstractions;

public sealed record QuizConfig(int TargetScore = 5, int TurnSeconds = 20);
public sealed record QuizState(int TurnIndex, List<string> TurnOrder, Dictionary<string, int> Scores);
public sealed record QuizPublicView(string ActivePlayerId, Dictionary<string, int> Scores);
public sealed record QuizPrivateView(bool IsMyTurn, int MyScore);

[SyncroGame("quiz")]
public sealed class QuizGame : SyncroGame<QuizState, QuizConfig, QuizPublicView, QuizPrivateView>
{
    public override string GameType => "quiz";
    public override int MinPlayers => 2;
    public override int MaxPlayers => 8;
    public override bool SpectatingAllowed => true;

    protected override QuizState CreateInitialData(
        Guid gameId,
        Guid lobbyId,
        string hostPlayerId,
        IReadOnlyList<LobbyPlayer> players,
        QuizConfig config)
    {
        var order = players.Select(p => p.PlayerId).ToList();
        var scores = players.ToDictionary(p => p.PlayerId, _ => 0);
        return new QuizState(0, order, scores);
    }

    protected override SyncroMoveResult ApplyMove(
        GameState envelope,
        QuizState state,
        string actionType,
        string? payload,
        string playerId)
    {
        var currentPlayer = state.TurnOrder[state.TurnIndex];
        if (playerId != currentPlayer)
            return Reject("NOT_YOUR_TURN", "Please wait for your turn.");

        if (actionType == "ANSWER_CORRECT")
        {
            var scores = new Dictionary<string, int>(state.Scores)
            {
                [playerId] = state.Scores[playerId] + 1,
            };
            var nextTurn = (state.TurnIndex + 1) % state.TurnOrder.Count;
            var nextState = state with { TurnIndex = nextTurn, Scores = scores };

            return scores[playerId] >= 5
                ? Finish(nextState)
                : Accept(nextState, affectedPlayers: [playerId, state.TurnOrder[nextTurn]]);
        }

        return Reject("INVALID_ACTION", $"Unknown action '{actionType}'.");
    }

    protected override IReadOnlyDictionary<string, TimeSpan?> GetTimers(GameState envelope, QuizState state) =>
        new Dictionary<string, TimeSpan?>
        {
            ["turn_timeout"] = TimeSpan.FromSeconds(20),
        };

    protected override SyncroMoveResult OnTimer(GameState envelope, QuizState state, string timerName)
    {
        if (timerName == "turn_timeout")
        {
            var nextTurn = (state.TurnIndex + 1) % state.TurnOrder.Count;
            return Accept(state with { TurnIndex = nextTurn });
        }
        return Reject("UNKNOWN_TIMER");
    }

    protected override QuizPublicView CreatePublicView(GameState envelope, QuizState state) =>
        new(state.TurnOrder[state.TurnIndex], state.Scores);

    protected override QuizPrivateView CreatePrivateView(GameState envelope, QuizState state, string playerId) =>
        new(
            IsMyTurn: state.TurnOrder[state.TurnIndex] == playerId,
            MyScore: state.Scores.GetValueOrDefault(playerId));
}
```

#### Built-in `SyncroGame<...>` Helper Methods

| Helper | Effect |
|--------|--------|
| `Accept(newState, events?, affectedPlayers?)` | Saves `newState` at `Revision + 1` with `Status = Running`. Optional `affectedPlayers` restricts `PrivateStateUpdated` sends to only those player IDs. |
| `Finish(finalState, events?)` | Saves `finalState` at `Revision + 1` with `Status = Finished`, broadcasts final state + `GameFinished`, and resets lobby player roles & ready flags. |
| `Abort(finalState, events?)` | Ends the game immediately with `Status = Aborted` and broadcasts `GameAborted`. |
| `Reject(errorCode, message?, reason?)` | Discards state changes and returns `ActionAck { accepted: false, errorCode, message, reasonCode }` to the caller. |
| `DeserializePayload<TPayload>(payload)` | Safely parses JSON action payloads using `camelCase` / case-insensitive `JsonOptions`. |

### Low-Level Interfaces (`IGameLifecycle`, `ITimedGame`, Renderers)
If you prefer working directly with `GameState` (`JsonElement`), implement `IGameLifecycle` (and optionally `ITimedGame`, `IPublicViewRenderer`, `IPrivateViewRenderer`):
- `CreateInitialStateAsync` must return `Status = SyncroGameStatus.Running` and `Revision >= 0` (typically `0`).
- If `IPublicViewRenderer` is **not** implemented, Syncro broadcasts raw `GameState.Data` as `PublicStateUpdated` automatically. Returning `null` from `RenderPublicView` or `RenderPrivateView` suppresses that broadcast.
- `ITimedGame.GetGameTimers(state)` returns active timer delays; returning `null` for a timer **or omitting a previously scheduled timer key** cancels it automatically. Expirations invoke `ITimedGame.OnTimerExpiredAsync` (never `ApplyActionAsync`, preventing client spoofing).

---

## 6. Configuration Reference

### `SyncroOptions` (section `Shard`)

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `InstanceId` | `string` | `Environment.MachineName` | Unique shard ID and expected JWT `aud` claim (falls back to `Syncro:ServerId` if set). |
| `LobbyTtl` | `TimeSpan` | `24:00:00` | Lobby lifetime in persistence (keep aligned with `Directory:LobbyTtl`). |
| `OwnershipTtl` | `TimeSpan` | `00:01:00` | Distributed shard ownership lock TTL (`>= 3 × GameRuntimeTimeout`). |
| `GameStateTtl` | `TimeSpan` | `24:00:00` | Active game state TTL in storage. |
| `GameRuntimeTimeout` | `TimeSpan` | `00:00:05` | Execution timeout for `CreateInitialStateAsync`, `ApplyActionAsync`, and `OnTimerExpiredAsync`. |
| `ActionRateLimitPerSecond` | `int` | `5` | Max actions per player per second (`0` disables rate limiting). |
| `MaxActionPayloadBytes` | `int` | `1024` | Max UTF-8 byte length of `SendActionRequest.Payload`. |
| `TtlRefreshInterval` | `TimeSpan` | `00:00:30` | Throttle interval for refreshing lobby TTLs during active play. |
| `LobbyLockTimeout` | `TimeSpan` | `00:00:30` | Max wait time for the local per-lobby `SemaphoreSlim`. |
| `DefaultRetryAfterMs` | `int` | `1000` | `retryAfterMs` hint returned on rate-limit or concurrency contention. |
| `StaleEntryCleanupInterval` | `TimeSpan` | `00:05:00` | Sweep interval for evicting expired in-memory entries. |
| `ShardHeartbeatInterval` | `TimeSpan` | `00:00:05` | Interval at which this shard publishes liveness heartbeats and renews active lobby leases. |
| `ShardHeartbeatTtl` | `TimeSpan` | `00:00:15` | Liveness TTL before Directory considers the shard offline (`>= 2 × ShardHeartbeatInterval`). |

### `DirectoryOptions` (section `Directory`)

| Key | Type | Default | Description |
|-----|------|---------|-------------|
| `LobbyTtl` | `TimeSpan` | `24:00:00` | Initial lobby TTL and refresh TTL on join/rejoin. |
| `ShardServers` | `ShardServerConfig[]` | `[]` | List of `{ Id, BaseUrl }` shards (hot-reloadable). Required unless `AllowSelfHostedShard` is `true`. |
| `AllowSelfHostedShard` | `bool` | `false` (`true` in `AddSyncroServer()`) | Routes lobbies to the current host URL when `ShardServers` is empty. |
| `GuestCookieSameSite` | `SameSiteMode` | `Lax` | Cookie `SameSite` policy (`Lax`, `Strict`, or `None` for cross-domain deployments). |
| `GuestCookieSecurePolicy` | `CookieSecurePolicy` | `SameAsRequest` | Sets `Secure` automatically on HTTPS while allowing HTTP LAN testing in dev. |

### `JwtOptions` (section `Jwt`) & `RedisOptions` (section `Redis`)

| Section & Key | Type | Default | Description |
|---------------|------|---------|-------------|
| `Jwt:Key` | `string` | *(auto-generated in `AddSyncroServer()` dev)* | HMAC-SHA256 secret (`>= 32` characters). Must match between Directory and Shards. |
| `Jwt:Issuer` | `string` | `"syncro"` | JWT `iss` claim validated by `AddSyncroJwtAuthentication()`. |
| `Jwt:TokenTtlSeconds` | `int` | `900` | Handshake JWT lifetime in seconds (automatically refreshed by `@syncro/react`). |
| `Redis:ConnectionString` | `string` | `"localhost:6379"` | StackExchange.Redis connection string. |

---

## 7. SignalR Hub & Directory HTTP Protocol Reference

### Directory HTTP API (default prefix `/api`)

| Endpoint | Request Body | Response | Notes |
|----------|--------------|----------|-------|
| `POST /api/lobbies` | `{ userName?: string \| null }` | `CreateLobbyResponse { connection, inviteCode }` | Creates lobby, sets `syncro_guest_id` / `syncro_guest_name` cookies (if guest), assigns a healthy shard. Blank `userName` defaults to remembered cookie name or `Guest-XXXX`. |
| `POST /api/server` | `{ lobbyId?: string, inviteCode?: string, userName?: string \| null }` | `DirectoryServerResponse { connection, inviteCode }` | Issues a fresh token for joining/reconnecting, returns `403` (`BANNED`) if kicked, and fails over to a live shard if the previous shard died. |

### SignalR Hub (`/syncro`, `?access_token=<JWT>`)

#### Client → Server Methods

| Hub Method | Parameters | Return Type | Notes |
|------------|------------|-------------|-------|
| `JoinLobby` | `{ lobbyId }` | `CommandResult` | Adds socket to lobby group, assigns/restores role (`Playing`, `Spectating`, `Waiting`), pushes players/games/state snapshots. |
| `LeaveLobby` | `{ lobbyId }` | `CommandResult` | Removes player from lobby and auto-transfers host if caller was host. |
| `ToggleReady` | `(lobbyId, isReady)` | `CommandResult` | Updates ready state and broadcasts `LobbyPlayersUpdated`. |
| `KickPlayer` | `(lobbyId, targetPlayerId)` | `CommandResult` | Host only. Bans target for `LobbyTtl`, sends `PlayerKicked`, and evicts target's sockets from the lobby group. |
| `TransferOwnership` | `(lobbyId, targetPlayerId)` | `CommandResult` | Host only. Transfers host privileges to another lobby member. |
| `StartGame` | `{ lobbyId, gameType, config? }` | `CommandResult` | Host only. Returns `payload: { gameId }` and broadcasts initial views. |
| `SendAction` | `{ lobbyId, gameId, actionType, payload?, expectedRevision? }` | `ActionAck` | Applies player move. Returns `{ accepted, reasonCode, revision, retryAfterMs?, errorCode?, message? }`. |
| `AbortGame` | `(lobbyId, gameId)` | `CommandResult` | Host only. Cancels timers, finalizes game, broadcasts `GameAborted`. |
| `RequestFullState` | `{ lobbyId, gameId }` | `CommandResult` | Returns `payload: { gameId, revision, publicState, privateState }` (works for active and finished games in the lobby). |
| `GetLobbyGamesSnapshot` | `(lobbyId)` | `CommandResult` | Returns `payload: { lobbyId, activeGame, games }`. |
| `GetGameEvents` | `{ lobbyId, gameId, fromRevision }` | `CommandResult` | Returns `payload: { gameId, records: [{ revision, events }] }`. |

#### Server → Client Events

| Event | Target | Payload |
|-------|--------|---------|
| `PublicStateUpdated` | Lobby | `{ lobbyId, gameId, gameType, revision, state }` |
| `PrivateStateUpdated` | Player | `{ lobbyId, gameId, gameType, revision, state }` |
| `PublicStatePending` | Player | `{ lobbyId, gameId }` (triggers automatic `RequestFullState` for spectators) |
| `GameInProgress` | Player | `{ lobbyId, gameId, gameType }` |
| `GameEventsEmitted` | Lobby | `{ lobbyId, gameId, revision, events: [{ eventType, payload }] }` |
| `LobbyPlayersUpdated` | Lobby | `{ lobbyId, players: LobbyPlayer[] }` |
| `LobbyGamesUpdated` | Lobby / Player | `{ snapshot: { lobbyId, activeGame, games } }` |
| `PlayerLeft` | Lobby | `{ lobbyId, playerId }` |
| `PlayerKicked` | Player | `{ lobbyId, kickedBy, kickedPlayerId }` |
| `GameFinished` | Lobby | `{ lobbyId, gameId }` |
| `GameAborted` | Lobby | `{ lobbyId, gameId, abortedByPlayerId }` |

#### Reason Codes (`SyncroReasonCode` — serialized as `SCREAMING_SNAKE_CASE`)

| Wire String | C# Member | Meaning |
|-------------|-----------|---------|
| `"OK"` | `SyncroReasonCode.Ok` | Operation succeeded |
| `"NOT_OWNER"` | `SyncroReasonCode.NotOwner` | Lobby ownership lock is held by another shard instance (`retryAfterMs` included) |
| `"CONFLICT"` | `SyncroReasonCode.Conflict` | Optimistic concurrency (`expectedRevision`) or CAS mismatch |
| `"NOT_FOUND"` | `SyncroReasonCode.NotFound` | Lobby or game does not exist or expired |
| `"UNAUTHORIZED"` | `SyncroReasonCode.Unauthorized` | Token mismatch, caller not in lobby, or caller is not host |
| `"INVALID_REQUEST"` | `SyncroReasonCode.InvalidRequest` | Validation failure or game rejected the move (check `errorCode` / `message` on `ActionAck`) |
| `"RATE_LIMITED"` | `SyncroReasonCode.RateLimited` | Exceeded `ActionRateLimitPerSecond` (`retryAfterMs` included) |
| `"GAME_ERROR"` | `SyncroReasonCode.GameError` | Unhandled exception or timeout inside game runtime |
| `"SERVICE_UNAVAILABLE"` | `SyncroReasonCode.ServiceUnavailable` | Local lobby lock timeout (`retryAfterMs` included) |
| `"BANNED"` | `SyncroReasonCode.Banned` | Caller was kicked and banned from the lobby |

---

## 8. TypeScript, React & UI SDK

### 1. Define Typed Game Schemas (`@syncro/client`)

```ts
import { z } from "zod";
import { defineGame, GameRegistry } from "@syncro/client";

export const quizGame = defineGame("quiz", {
  publicState: z.object({
    activePlayerId: z.string(),
    scores: z.record(z.string(), z.number()),
  }),
  privateState: z.object({
    isMyTurn: z.boolean(),
    myScore: z.number(),
  }),
});

export const registry = new GameRegistry();
registry.registerGame(quizGame);
```

### 2. Provide Context & Consume Typed State (`@syncro/react`)

```tsx
import { SyncroProvider, useSyncroGame } from "@syncro/react";
import { registry, quizGame } from "./registry";

export function Root() {
  return (
    <SyncroProvider registry={registry} directoryBaseUrl="http://localhost:5000">
      <GameScreen />
    </SyncroProvider>
  );
}

function GameScreen() {
  const {
    publicState,              // inferred QuizPublicState | null
    privateState,             // inferred QuizPrivateState | null
    lastFinishedPublicState,  // preserved final state for end-screen results!
    players,
    inviteCode,
    sendAction,
    leaveLobby,
    abortGame,
    lastError,
  } = useSyncroGame(quizGame);
  // ...
}
```

Built-in `@syncro/react` guarantees:
- **Automatic JWT Refresh:** Tracks `expiresUtc` and refreshes tokens via `POST /api/server` 30s before expiry.
- **Automatic Shard Failover & Reconnect Resync:** On network drop or shard crash, reconnects to the (potentially re-routed) `serverBaseUrl`, re-joins the lobby group, and fetches `FullStateResponse`.
- **Clean Intentional Disconnects:** Leaving a lobby or getting kicked cleanly terminates the socket without triggering zombie reconnect loops.
- **Page-Reload (`F5`) Resume:** Persists session metadata in `localStorage` (`syncro-session`) and automatically resumes the lobby connection on reload (or resets cleanly if the lobby expired).
- **Monotonic Revision Guard:** Drops out-of-order stale state frames automatically.

### 3. Ready-Made Components & Styling (`@syncro/ui`)

- **Tailwind Preset & CSS Variables:** Import `@syncro/ui/tailwind-preset` in `tailwind.config.js` and `@import "@syncro/ui/styles.css";` in your CSS file.
- **Components:** `CreateLobbyCard`, `JoinByInviteCard`, `LobbyView` (with invite code copy, ready toggle, host kick, host transfer, game selector, and leave button), `CountdownScreen`, `EndScreenLayout`, `LeaderboardTable`, `ConnectionStatusBadge`, `GameDebugPanel`, plus shadcn primitives (`Button`, `Card`, `Badge`, `Input`, `Label`, `Select`, `Table`, `Progress`, `Separator`, `Spinner`).
- **Built-in i18n (`en` / `pl`):** Works out-of-the-box with built-in English/Polish fallback strings even if your app does not configure `react-i18next`, or integrates with your `i18next` instance under the `syncro` namespace (`enTranslations`, `plTranslations`).

---

## 9. Persistence (In-Memory & Redis)

- **In-Memory (Default):** Registered automatically by `AddSyncroCore()`, `AddSyncroDirectory()`, and `AddSyncroServer()`. All 10 persistence interfaces (`ILobbyDirectory`, `ILobbyHostStore`, `ILobbyRoutingStore`, `IInviteCodeStore`, `ILobbyPlayerDirectory`, `ILobbyGameDirectory`, `ILobbyBanStore`, `IGameStateStore`, `IGameEventStore`, `IOwnershipStore`) plus `IShardHealthRegistry` work out-of-the-box with TTL expiration and periodic `StaleEntryCleanupService` sweeps.
- **Redis (`AddSyncroRedis()`):** Replaces all in-memory stores with Cluster-safe Redis implementations (`{lobbyId}` hash tags, atomic Lua CAS/locking scripts, sorted-set event logs, and shard heartbeat keys). `AddSyncroRedis()` can be called either before or after `AddSyncroServer()` / `AddSyncroSignalR()` / `AddSyncroDirectory()`.

---

## 10. Advanced Extensibility

All extensibility interfaces are `public` and respect prior DI registrations (`TryAddSingleton`):

- **Lifecycle Callbacks (`IGameLifecycleHandler`):**
  ```csharp
  services.AddSingleton<IGameLifecycleHandler, MatchHistorySaver>();
  ```
- **Custom Player Authentication (`IPlayerIdentityResolver`):**
  ```csharp
  public sealed class CustomIdentityResolver : IPlayerIdentityResolver
  {
      public (string PlayerId, bool IsGuest, string? UserName, IResult? ValidationError) Resolve(
          HttpContext http, string? requestUserName) { /* ... */ }
  }
  services.AddSingleton<IPlayerIdentityResolver, CustomIdentityResolver>();
  ```
- **Custom Shard Routing (`IShardSelector`):**
  ```csharp
  public sealed class RegionShardSelector : IShardSelector
  {
      public Task<ShardServerConfig?> SelectShardAsync(
          HttpContext? httpContext = null, string? excludeShardId = null, CancellationToken ct = default) { /* ... */ }
  }
  services.AddSingleton<IShardSelector, RegionShardSelector>();
  ```
- **Custom Action Pipeline Steps (`IPostApplyStep`):** Register additional `IPostApplyStep` singletons (ordered by `int Order`) to run inside the lobby lock after every accepted move.
- **Custom Rate Limiting (`IActionRateLimiter`):** Register your own `IActionRateLimiter` before `AddSyncroSignalR()` / `AddSyncroServer()`.

---

## 11. Running the Samples & Tests

### Full Stack with Docker Compose

```bash
docker compose up --build
# Frontend Demo:  http://localhost:5002
# Directory API:  http://localhost:5000/swagger
# GameServer Hub: ws://localhost:5001/syncro
```

### LAN Stack (Reverse Proxy on Port 80 for Mobile / Local Network Testing)

```bash
cp .env.lan.example .env.lan   # set LAN_ORIGIN=http://<your-lan-ip>
docker compose -f docker-compose.lan.yml --env-file .env.lan up --build
```

### Running Tests & Builds Locally

```bash
# Run all 128 .NET unit & integration tests
dotnet test Syncro.slnx

# Install JS workspace dependencies & build all packages + demo
pnpm install
pnpm build
```

---

## License

Released under the [MIT License](LICENSE).
