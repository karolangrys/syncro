# Build stage — needs repo root as context for src/ project references
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Cache NuGet restore separately from source changes
COPY Directory.Build.props global.json ./
COPY src/Syncro.Abstractions/Syncro.Abstractions.csproj src/Syncro.Abstractions/
COPY src/Syncro.Server/Syncro.Server.csproj src/Syncro.Server/
COPY src/Syncro.Persistence.Redis/Syncro.Persistence.Redis.csproj src/Syncro.Persistence.Redis/
COPY samples/Syncro.Example.DirectoryHost/Syncro.Example.DirectoryHost.csproj samples/Syncro.Example.DirectoryHost/
RUN dotnet restore samples/Syncro.Example.DirectoryHost/Syncro.Example.DirectoryHost.csproj

COPY src/ src/
COPY samples/Syncro.Example.DirectoryHost/ samples/Syncro.Example.DirectoryHost/
RUN dotnet publish samples/Syncro.Example.DirectoryHost/Syncro.Example.DirectoryHost.csproj \
    -c Release -o /out --no-restore --no-self-contained

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Syncro.Example.DirectoryHost.dll"]
