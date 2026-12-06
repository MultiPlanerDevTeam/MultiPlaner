#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

ENV_FILE="${ENV_FILE:-.env.api}"
COMPOSE_FILE="docker-compose.api.yml"
CERT_DIR="$SCRIPT_DIR/deploy/certs"
CERT_FILE="$CERT_DIR/dataprotection.pfx"

require_cmd() {
    if ! command -v "$1" >/dev/null 2>&1; then
        echo "Błąd: wymagane narzędzie '$1' nie jest zainstalowane." >&2
        exit 1
    fi
}

require_cmd docker

if ! docker compose version >/dev/null 2>&1; then
    echo "Błąd: wymagana jest wtyczka 'docker compose' (Docker Compose v2)." >&2
    exit 1
fi

if [[ ! -f "$ENV_FILE" ]]; then
    echo "Błąd: brak pliku konfiguracyjnego '$ENV_FILE'." >&2
    echo "Skopiuj szablon i uzupełnij dane:" >&2
    echo "  cp .env.api.example $ENV_FILE" >&2
    exit 1
fi

# Wczytaj zmienne z .env.api do walidacji i ewentualnego wygenerowania certyfikatu
set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

if [[ -z "${SA_PASSWORD:-}" || "$SA_PASSWORD" == CHANGE_ME_* ]]; then
    echo "Błąd: ustaw bezpieczne hasło SA_PASSWORD w pliku $ENV_FILE." >&2
    exit 1
fi

if [[ -z "${DATA_PROTECTION_CERT_PASSWORD:-}" || "$DATA_PROTECTION_CERT_PASSWORD" == CHANGE_ME_* ]]; then
    echo "Błąd: ustaw bezpieczne hasło DATA_PROTECTION_CERT_PASSWORD w pliku $ENV_FILE." >&2
    exit 1
fi

if [[ -z "${PUBLIC_WEB_BASE_URL:-}" || "$PUBLIC_WEB_BASE_URL" != https://* ]]; then
    echo "Błąd: PUBLIC_WEB_BASE_URL w $ENV_FILE musi zaczynać się od https://." >&2
    exit 1
fi

if [[ -z "${CORS_ALLOWED_ORIGIN:-}" || "$CORS_ALLOWED_ORIGIN" != https://* ]]; then
    echo "Błąd: CORS_ALLOWED_ORIGIN w $ENV_FILE musi zaczynać się od https://." >&2
    exit 1
fi

# Wygeneruj certyfikat PKCS#12 do szyfrowania kluczy Data Protection, jeśli jeszcze nie istnieje
if [[ ! -f "$CERT_FILE" ]]; then
    require_cmd openssl
    echo "Brak certyfikatu $CERT_FILE — generuję certyfikat PKCS#12 dla ASP.NET Core Data Protection..."
    mkdir -p "$CERT_DIR"
    chmod 755 "$CERT_DIR"

    TMP_DIR="$(mktemp -d)"
    trap 'rm -rf "$TMP_DIR"' EXIT

    openssl req -x509 -newkey rsa:4096 -sha256 -days 3650 -nodes \
        -keyout "$TMP_DIR/dp.key" \
        -out "$TMP_DIR/dp.crt" \
        -subj "/CN=MultiPlanerAPI-DataProtection"

    openssl pkcs12 -export \
        -out "$CERT_FILE" \
        -inkey "$TMP_DIR/dp.key" \
        -in "$TMP_DIR/dp.crt" \
        -passout "env:DATA_PROTECTION_CERT_PASSWORD"

    # Kontener API działa jako użytkownik non-root (UID 1654), plik jest zaszyfrowany hasłem i montowany :ro
    chmod 644 "$CERT_FILE"
    echo "Wygenerowano certyfikat: $CERT_FILE"
    echo "WAŻNE: wykonaj kopię zapasową tego pliku oraz hasła — jego utrata unieważni istniejące sesje użytkowników."
fi

echo "Budowanie i uruchamianie MultiPlanerAPI + SQL Server..."
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" up -d --build --remove-orphans

echo
echo "Status kontenerów:"
docker compose --env-file "$ENV_FILE" -f "$COMPOSE_FILE" ps
echo
echo "API nasłuchuje pod adresem: http://${API_BIND_HOST:-127.0.0.1}:${API_PORT:-8080} (healthcheck: /health)"
echo "Logi: docker compose --env-file $ENV_FILE -f $COMPOSE_FILE logs -f api"
