# AGENTS.md — Syncro (Core Multiplayer Engine & SDK)

> **Role:** Base reusable framework for lobby-based realtime multiplayer web games (.NET 10 + SignalR + Redis + TypeScript/React/Tailwind SDK).
> **Position in stack:** `syncro` (this repo) ← consumed as git submodule by `syncro-platform` (`lib/syncro`) ← consumed transitively by `syncro-games`.

---

## 1. Architecture Map (Table of Contents)

| Area | Path | Purpose |
| :--- | :--- | :--- |
| Core contracts & base game | `src/Syncro.Abstractions/` | DTOs, `SyncroReasonCode`, `IGameLifecycle`, `ITimedGame`, `SyncroGame<TState, TConfig, TPublic, TPrivate>` (**zero NuGet deps**). |
| Server runtime | `src/Syncro.Server/` | Action pipeline, InMemory stores, Directory HTTP API (`/api/*`), SignalR Hub (`/syncro`), isolated `SyncroJwt` auth, timers. |
| Redis persistence | `src/Syncro.Persistence.Redis/` | Cluster-safe Redis stores, Lua CAS/locking scripts, shard heartbeat & failover registry. |
| JS/TS client SDK | `packages/client/` (`@syncro/client`) | Directory HTTP + SignalR client, Zod schemas, `defineGame()`, `GameRegistry`. |
| React bindings | `packages/react/` (`@syncro/react`) | `SyncroProvider`, Zustand session store, JWT auto-refresh, reconnect/failover resync, `useSyncroGame()`. |
| UI kit | `packages/ui/` (`@syncro/ui`) | Lobby/Countdown/Leaderboard components, Tailwind preset, `en`/`pl` translations. |
| Samples & demo | `samples/`, `apps/demo/` | `ArithmeticGame`, standalone Directory/GameServer hosts, Vite demo app. |
| Tests | `tests/Syncro.Tests/` | Unit & real-Kestrel integration/failover tests (`128+` tests). |
| Detailed docs | `README.md`, `packages/README.md` | Full protocol, configuration, submodule linking & Docker guide. |
| Agent handoff log | `docs/SESSION_LOG.md` | Chronological log of notable sessions (newest on top — read first ~40 lines). |
| Major specs / ADRs | `docs/specs/` | Design specs written only for large architectural/protocol changes. |

---

## 2. Layer Boundaries & Hard Invariants

1. **Keep `syncro` strictly game-agnostic and portal-agnostic.** No portal cosmetics/chat (belongs in `syncro-platform`) and no proprietary game logic (belongs in `syncro-games`).
2. **`Syncro.Abstractions` must remain dependency-free** (no third-party NuGet packages).
3. **Wire contract stability:** `SyncroReasonCode` serializes as `SCREAMING_SNAKE_CASE`; `SyncroGame` JSON uses `camelCase`; revisions are strictly monotonic.
4. **Timer security:** Timer expirations invoke `ITimedGame.OnTimerExpiredAsync`, never client `ApplyActionAsync`.
5. **Submodule compatibility:** Preserve `Syncro.Submodule.props` and workspace-exported TypeScript entrypoints (`packages/*`) so downstream repos build without publishing packages.

---

## 3. Verification Commands

Run from repo root (`d:\GitHub\syncro`):

```powershell
# Backend unit & integration tests
dotnet test Syncro.slnx --nologo

# Frontend packages only / full build including demo
pnpm build:packages
pnpm build
```

---

## 4. Documentation & Session Spec Protocol

Follow this 3-tier rule after finishing work so docs stay accurate without creating clutter:

1. **Small fix** (bugfix, typo, minor test/style tweak without contract change):
   - No new file in `docs/`. A clear commit/summary is enough.
2. **Medium change** (new option, API/SDK extension, behavior change):
   - Update the living doc (`README.md` / `packages/README.md` / `AGENTS.md` if structure changed).
   - Prepend a **5–10 line entry at the top** of `docs/SESSION_LOG.md` (date, goal, touched areas, decisions/gotchas, open TODOs).
3. **Large architectural / multi-session change** (protocol change, persistence redesign, breaking SDK change):
   - Update living docs + `docs/SESSION_LOG.md`.
   - Create a spec in `docs/specs/YYYY-MM-DD-<short-slug>.md` documenting **Context & Why**, **Changed Contracts**, **Verification**, and **Follow-ups**.
