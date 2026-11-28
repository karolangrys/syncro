# Syncro — Local Integration via Git Submodule

Syncro is designed to be linked into your game repositories as a **Git Submodule** (`lib/syncro`) — giving you synchronized C# + TypeScript contracts, live Vite Hot Module Replacement (HMR) straight from TypeScript sources, zero duplicate React/Zod singletons, and out-of-the-box `docker build` compatibility without publishing NuGet or npm packages.

---

## 1. Recommended Game Repository Layout

```text
my-game/
├── lib/
│   └── syncro/                        # git submodule add <syncro-repo-url> lib/syncro
├── server/
│   ├── MyGame.Logic/                  # Pure C# game logic (references Syncro.Abstractions)
│   │   └── MyGame.Logic.csproj
│   └── MyGame.Host/                   # ASP.NET Core host (references Syncro.Server + optional Redis)
│       ├── Program.cs
│       ├── MyGame.Host.csproj
│       └── Dockerfile
├── web/                               # Vite + React + Tailwind frontend
│   ├── Dockerfile
│   ├── package.json
│   ├── vite.config.ts
│   ├── tailwind.config.js
│   └── src/
│       └── index.css
├── Directory.Build.props              # Imports Syncro.Submodule.props once
├── pnpm-workspace.yaml                # Includes "web" and "lib/syncro/packages/*"
└── MyGame.slnx
```

---

## 2. Step-by-Step Setup in a New Game Project

### Step 1 — Add the Git Submodule

```bash
git submodule add https://github.com/karolangrys/syncro.git lib/syncro
```

When cloning your game repository on another machine or in CI/CD:

```bash
git clone --recurse-submodules <your-game-repo-url>
```

*(In GitHub Actions, pass `submodules: recursive` to `actions/checkout@v4`).*

### Step 2 — Link .NET Projects (`Directory.Build.props`)

In your game repo root `Directory.Build.props`, import `Syncro.Submodule.props`:

```xml
<Project>
  <Import Project="$(MSBuildThisFileDirectory)lib/syncro/Syncro.Submodule.props" />

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
```

`Syncro.Submodule.props` automatically defines three MSBuild path variables:
- `$(SyncroAbstractionsProject)` — contracts & `SyncroGame<...>` base class (zero external dependencies)
- `$(SyncroServerProject)` — server core, `InMemory` stores, Directory HTTP API, SignalR Hub & JWT auth
- `$(SyncroRedisProject)` — Redis persistence & multi-shard health/failover

Reference only what each `.csproj` needs:

```xml
<!-- server/MyGame.Logic/MyGame.Logic.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="$(SyncroAbstractionsProject)" />
  </ItemGroup>
</Project>
```

```xml
<!-- server/MyGame.Host/MyGame.Host.csproj -->
<Project Sdk="Microsoft.NET.Sdk.Web">
  <ItemGroup>
    <ProjectReference Include="$(SyncroServerProject)" />
    <!-- Optional: include Redis for persistence & horizontal multi-shard scaling -->
    <ProjectReference Include="$(SyncroRedisProject)" />
    <ProjectReference Include="..\MyGame.Logic\MyGame.Logic.csproj" />
  </ItemGroup>
</Project>
```

### Step 3 — Link TypeScript / React Packages (`pnpm-workspace.yaml`)

Create `pnpm-workspace.yaml` in your game repo root:

```yaml
packages:
  - "web"
  - "lib/syncro/packages/*"
```

In `web/package.json`, reference the workspace packages and peer dependencies:

```json
{
  "name": "my-game-web",
  "private": true,
  "type": "module",
  "scripts": {
    "dev": "vite",
    "build": "tsc && vite build"
  },
  "dependencies": {
    "@syncro/client": "workspace:*",
    "@syncro/react": "workspace:*",
    "@syncro/ui": "workspace:*",
    "react": "^18.3.1",
    "react-dom": "^18.3.1",
    "zod": "^3.23.8",
    "zustand": "^4.5.2"
  }
}
```

*(Optional: add `"@tanstack/react-query"` if using `useCreateLobby()` / `useJoinByInviteCode()`, and `"i18next"` + `"react-i18next"` if you want runtime language switching beyond `@syncro/ui`'s built-in `en`/`pl` fallback).*

In `web/vite.config.ts`, exclude `@syncro/*` from `optimizeDeps` so Vite compiles TypeScript sources directly with instant HMR:

```ts
import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  optimizeDeps: {
    exclude: ["@syncro/client", "@syncro/react", "@syncro/ui"],
  },
});
```

### Step 4 — Wire Tailwind Preset & Base Styles (`@syncro/ui`)

In `web/tailwind.config.js`:

```js
import syncroPreset from "@syncro/ui/tailwind-preset";

/** @type {import('tailwindcss').Config} */
export default {
  presets: [syncroPreset],
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
    "../lib/syncro/packages/ui/src/**/*.{js,ts,jsx,tsx}",
  ],
};
```

In `web/src/index.css`:

```css
@import "@syncro/ui/styles.css";
```

Now run `pnpm install` once from the root of `my-game/` and start coding — edits inside either `my-game` or `lib/syncro` hot-reload immediately!

---

## 3. Production Dockerfiles for Your Game Repo

Because `lib/syncro` lives inside your game repository's build context, Docker builds work cleanly without external feeds. Run `docker build` with the root of `my-game/` as context:

### Backend Dockerfile (`server/MyGame.Host/Dockerfile`)

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

COPY Directory.Build.props ./
COPY lib/syncro/Syncro.Submodule.props lib/syncro/
COPY lib/syncro/src/Syncro.Abstractions/Syncro.Abstractions.csproj lib/syncro/src/Syncro.Abstractions/
COPY lib/syncro/src/Syncro.Server/Syncro.Server.csproj lib/syncro/src/Syncro.Server/
COPY lib/syncro/src/Syncro.Persistence.Redis/Syncro.Persistence.Redis.csproj lib/syncro/src/Syncro.Persistence.Redis/
COPY server/MyGame.Logic/MyGame.Logic.csproj server/MyGame.Logic/
COPY server/MyGame.Host/MyGame.Host.csproj server/MyGame.Host/
RUN dotnet restore server/MyGame.Host/MyGame.Host.csproj

COPY lib/syncro/src/ lib/syncro/src/
COPY server/ server/
RUN dotnet publish server/MyGame.Host/MyGame.Host.csproj -c Release -o /out --no-restore --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MyGame.Host.dll"]
```

### Frontend Dockerfile (`web/Dockerfile`)

```dockerfile
FROM node:22-alpine AS build
WORKDIR /repo
RUN corepack enable

COPY package.json pnpm-workspace.yaml pnpm-lock.yaml ./
COPY lib/syncro/packages/client/package.json lib/syncro/packages/client/
COPY lib/syncro/packages/react/package.json lib/syncro/packages/react/
COPY lib/syncro/packages/ui/package.json lib/syncro/packages/ui/
COPY web/package.json web/
RUN pnpm install --frozen-lockfile

COPY lib/syncro/tsconfig.base.json lib/syncro/
COPY lib/syncro/packages/ lib/syncro/packages/
COPY web/ web/

ARG VITE_SYNCRO_DIRECTORY_BASE_URL=http://localhost:5000
ENV VITE_SYNCRO_DIRECTORY_BASE_URL=$VITE_SYNCRO_DIRECTORY_BASE_URL
RUN pnpm --filter my-game-web build

FROM nginx:alpine
COPY --from=build /repo/web/dist /usr/share/nginx/html
EXPOSE 80
```

---

## 4. Updating Syncro in Your Game Repo

Whenever you push improvements to Syncro and want to pull them into a game repository:

```bash
git submodule update --remote lib/syncro
pnpm install
git add lib/syncro
git commit -m "chore: update syncro submodule"
```
