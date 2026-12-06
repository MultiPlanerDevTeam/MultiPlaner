#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

ENV_FILE="${ENV_FILE:-.env.web}"
COMPOSE_FILE="docker-compose.web.yml"

if ! command -v docker >/dev/null 2>&1; then
    echo "Błąd: wymagane narzędzie 'docker' nie jest zainstalowane." >&2
    exit 1
fi

if ! docker compose version >/dev/null 2>&1; then
    echo "Błąd: wymagana jest wtyczka 'docker compose' (Docker Compose v2)." >&2
    exit 1
fi

if [[ ! -f "$ENV_FILE" ]]; then
    echo "Błąd: brak pliku konfiguracyjnego '$ENV_FILE'." >&2
    echo "Skopiuj szablon i uzupełnij dane:" >&2
    echo "  cp .env.web.example $ENV_FILE" >&2
    exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

if [[ -z "${API_BASE_URL:-}" || "$API_BASE_URL" != https://* ]]; then
    echo "Błąd: API_BASE_URL w $ENV_FILE musi zaczynać się od https://." >&2
    exit 1
fi

echo "Budowanie i uruchamianie MultiPlanerWeb..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" up -d --build --remove-orphans

echo
echo "Status kontenera:"
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" ps
echo
echo "Aplikacja webowa nasłuchuje pod adresem: http://${WEB_BIND_HOST:-127.0.0.1}:${WEB_PORT:-8081} (healthcheck: /healthz)"
echo "Logi: docker compose --env-file $ENV_FILE -f $COMPOSE_FILE logs -f web"
