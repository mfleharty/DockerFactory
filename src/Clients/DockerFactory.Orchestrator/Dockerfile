# The orchestrator image. Build context is the repository root (it needs
# global.json and every layer): docker compose build orchestrator
#
# Restore uses nuget.org (the default inside the container). Everything this
# solution references is public.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/Contracts/DockerFactory.Contracts.csproj src/Contracts/
COPY src/Accessors/DockerFactory.Accessors.csproj src/Accessors/
COPY src/Managers/DockerFactory.Managers.csproj src/Managers/
COPY src/Clients/DockerFactory.Orchestrator/DockerFactory.Orchestrator.csproj src/Clients/DockerFactory.Orchestrator/
RUN dotnet restore src/Clients/DockerFactory.Orchestrator/DockerFactory.Orchestrator.csproj
COPY src/ src/
RUN dotnet publish src/Clients/DockerFactory.Orchestrator/DockerFactory.Orchestrator.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
# Root, deliberately: it talks to the Docker socket, which root owns.
ENTRYPOINT ["dotnet", "DockerFactory.Orchestrator.dll"]
