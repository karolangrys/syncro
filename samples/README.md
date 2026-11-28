# Syncro – Samples

Runnable example projects demonstrating Syncro in horizontally scalable sharded mode (and adaptable to single-host `AllInOne` mode).

## Projects

| Project | Description |
|---------|-------------|
| `Syncro.Example.DirectoryHost` | Stateless ASP.NET Core HTTP service — lobby creation, invite codes, JWT minting, health-aware shard routing & failover |
| `Syncro.Example.GameServerHost` | Stateful ASP.NET Core SignalR shard — runs game instances, timers, and broadcasts state diffs |
| `Syncro.Example.Games` | Class library — `ArithmeticGame` built on `SyncroGame<TState, TConfig, TPublicView, TPrivateView>` |

## Running Locally (Full Sharded Stack)

### Option A — Docker Compose (Redis + Directory + GameServer + React Demo)

```bash
docker compose up --build
```

Open `http://localhost:5002`.

### Option B — Native CLI

1. **Start Redis:**
   ```bash
   docker run -d -p 6379:6379 redis:8.4.2-alpine
   ```
2. **Terminal 1 — DirectoryHost (`http://localhost:5000`):**
   ```bash
   dotnet run --project samples/Syncro.Example.DirectoryHost
   ```
3. **Terminal 2 — GameServerHost (`http://localhost:5001`):**
   ```bash
   dotnet run --project samples/Syncro.Example.GameServerHost
   ```
4. **Terminal 3 — React Demo (`http://localhost:5002`):**
   ```bash
   pnpm install
   pnpm dev
   ```

## Redis Key Layout

All per-lobby keys use `{lobbyId}` hash tags for Redis Cluster compatibility:

| Key pattern | Purpose |
|-------------|---------|
| `syncro:{lobbyId}:server` | Base URL of the shard assigned to this lobby |
| `syncro:{lobbyId}:serverid` | Shard instance ID (`aud` claim for JWTs) |
| `syncro:{lobbyId}:host` | Current host `playerId` |
| `syncro:{lobbyId}:invite` | Lobby invite code |
| `syncro:{lobbyId}:players` | Hash of `LobbyPlayer` records |
| `syncro:{lobbyId}:players:order` | Sorted set preserving join order |
| `syncro:{lobbyId}:bans` | Set of banned `playerId`s |
| `syncro:{lobbyId}:games` | Hash of `LobbyGameInfo` history |
| `syncro:{lobbyId}:active` | Active `ActiveLobbyGame` pointer + participant IDs |
| `syncro:{lobbyId}:owner` | Distributed shard ownership lease (`OwnershipTtl`) |
| `syncro:invite:{code}` | Reverse lookup: invite code → `lobbyId` |
| `syncro:{gameId}:state` | CAS-protected `GameState` JSON |
| `syncro:{gameId}:events` | Append-only sorted set of `GameEventRecord`s |
| `syncro:shard:{shardId}:heartbeat` | Shard liveness heartbeat for automatic failover |
