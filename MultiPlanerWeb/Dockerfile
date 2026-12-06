# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json ./
COPY MultiPlanerWeb/MultiPlanerWeb.csproj MultiPlanerWeb/
COPY MultiPlanerSharedUI/MultiPlanerSharedUI.csproj MultiPlanerSharedUI/
COPY MultiPlanerSharedModels/MultiPlanerSharedModels.csproj MultiPlanerSharedModels/
RUN dotnet restore MultiPlanerWeb/MultiPlanerWeb.csproj

COPY MultiPlanerWeb/ MultiPlanerWeb/
COPY MultiPlanerSharedUI/ MultiPlanerSharedUI/
COPY MultiPlanerSharedModels/ MultiPlanerSharedModels/

RUN dotnet publish MultiPlanerWeb/MultiPlanerWeb.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM nginx:1.27-alpine AS runtime

RUN rm -f /etc/nginx/conf.d/default.conf

COPY docker/web/nginx.conf /etc/nginx/conf.d/default.conf
COPY docker/web/entrypoint.sh /usr/local/bin/entrypoint.sh
RUN chmod +x /usr/local/bin/entrypoint.sh

COPY --from=build /app/publish/wwwroot /usr/share/nginx/html

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD wget -qO- http://127.0.0.1:8080/healthz >/dev/null 2>&1 || exit 1

ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
