#!/usr/bin/env sh
# One command to get the marketplace running on a new machine. Needs only Docker.
#   ./setup.sh
# Run it again any time to update: your data is kept.
set -eu
cd "$(dirname "$0")"

if ! docker compose version >/dev/null 2>&1; then
  echo "Docker with the compose plugin is needed: https://docs.docker.com/get-docker/" >&2
  exit 1
fi

if [ ! -f .env ]; then
  cp .env.example .env
  echo "Created .env from .env.example (edit it to change ports, passwords or the AI model)."
fi

echo "Building and starting. The first run downloads images and demo photos: a few minutes."
docker compose up -d --build --wait

# A setting from the environment (it wins, like in docker compose), otherwise from .env, read the way
# docker compose reads it: quotes around the value are removed, and in a value without quotes " #"
# starts a comment ("DEMO_DATA=false   # no test accounts" is false).
setting() {
  printenv "$1" && return
  value=$(grep -E "^[[:space:]]*$1=" .env | tail -n 1 | cut -d= -f2- | tr -d '\r') || true
  case "$value" in
    \"*) value=${value#\"}; value=${value%%\"*} ;;
    \'*) value=${value#\'}; value=${value%%\'*} ;;
    *) value=$(printf '%s' "$value" | sed -e 's/[[:space:]]#.*$//' -e 's/[[:space:]]*$//') ;;
  esac
  printf '%s\n' "$value"
}

site=$(setting SITE_ADDRESS)
case "${site:-:80}" in
  :*) url="http://localhost:$(setting HTTP_PORT | grep . || echo 8080)" ;;
  *) url="https://$site" ;;
esac

echo
echo "Marketplace is running: $url"
if [ "$(setting DEMO_DATA)" != "false" ]; then
  echo "Test accounts (password $(setting DEMO_PASSWORD | grep . || echo 'Passw0rd!')): seller, premium, admin"
fi
echo "Stop it with: docker compose down"
