# The API image. Build context is the repository root: docker compose build api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/Contracts/DockerFactory.Contracts.csproj src/Contracts/
COPY src/Accessors/DockerFactory.Accessors.csproj src/Accessors/
COPY src/Managers/DockerFactory.Managers.csproj src/Managers/
COPY src/Clients/DockerFactory.API/DockerFactory.API.csproj src/Clients/DockerFactory.API/
RUN dotnet restore src/Clients/DockerFactory.API/DockerFactory.API.csproj
COPY src/ src/
RUN dotnet publish src/Clients/DockerFactory.API/DockerFactory.API.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "DockerFactory.API.dll"]
