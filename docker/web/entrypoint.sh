#!/bin/sh
set -eu

if [ -z "${API_BASE_URL:-}" ]; then
    echo "Błąd: zmienna środowiskowa API_BASE_URL musi być ustawiona (np. https://api.example.com/)." >&2
    exit 1
fi

# Usuń ewentualny końcowy ukośnik i dodaj dokładnie jeden, escapuj znaki JSON
clean_url="${API_BASE_URL%/}/"
escaped_url="$(printf '%s' "$clean_url" | sed 's/\\/\\\\/g; s/"/\\"/g')"

cat > /usr/share/nginx/html/appsettings.json <<EOF
{
  "Api": {
    "BaseUrl": "${escaped_url}"
  }
}
EOF

exec nginx -g 'daemon off;'
