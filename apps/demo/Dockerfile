# Build stage — pnpm monorepo, Vite + React
FROM node:22-alpine AS build
WORKDIR /repo
RUN corepack enable

# Copy only workspace manifests first for Docker layer caching
COPY package.json pnpm-workspace.yaml pnpm-lock.yaml tsconfig.base.json ./
COPY packages/client/package.json packages/client/
COPY packages/react/package.json packages/react/
COPY packages/ui/package.json packages/ui/
COPY apps/demo/package.json apps/demo/

RUN pnpm install --frozen-lockfile

COPY packages/ packages/
COPY apps/demo/ apps/demo/

# Build workspace packages in topological dependency order: client -> react -> ui
RUN pnpm --filter @syncro/client build \
 && pnpm --filter @syncro/react build \
 && pnpm --filter @syncro/ui build

# VITE_SYNCRO_DIRECTORY_BASE_URL is baked into the bundle at build time.
ARG VITE_SYNCRO_DIRECTORY_BASE_URL=http://localhost:5000
ENV VITE_SYNCRO_DIRECTORY_BASE_URL=$VITE_SYNCRO_DIRECTORY_BASE_URL

RUN pnpm --filter @syncro/demo build

# Runtime stage — serve static files with nginx
FROM nginx:alpine
COPY --from=build /repo/apps/demo/dist /usr/share/nginx/html
COPY apps/demo/nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 80
