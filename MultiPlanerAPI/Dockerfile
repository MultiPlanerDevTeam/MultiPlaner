# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY MultiPlanerAPI/MultiPlanerAPI.csproj MultiPlanerAPI/
COPY MultiPlanerSharedModels/MultiPlanerSharedModels.csproj MultiPlanerSharedModels/
RUN dotnet restore MultiPlanerAPI/MultiPlanerAPI.csproj

COPY MultiPlanerAPI/ MultiPlanerAPI/
COPY MultiPlanerSharedModels/ MultiPlanerSharedModels/

RUN dotnet publish MultiPlanerAPI/MultiPlanerAPI.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /app/data/avatars /app/data/room-covers /app/keys /app/certs \
    && chown -R "$APP_UID:$APP_UID" /app/data /app/keys /app/certs

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

USER $APP_UID

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "MultiPlanerAPI.dll"]
