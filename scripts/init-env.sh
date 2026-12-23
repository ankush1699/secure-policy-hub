#!/usr/bin/env bash
# Creates .env with random secrets. Values that are already there are kept, so it is safe to run
# again after an update that needs a new one.
set -euo pipefail
cd "$(dirname "$0")/.."

umask 077
touch .env

add() {
  if ! grep -q "^$1=." .env; then
    echo "$1=$2" >> .env
    echo "Added $1"
  fi
}

add POSTGRES_PASSWORD "$(openssl rand -hex 24)"
add OWNER_DB_PASSWORD "$(openssl rand -hex 24)"
add APP_DB_PASSWORD "$(openssl rand -hex 24)"
add SQLSERVER_SA_PASSWORD "Aa1-$(openssl rand -hex 24)"

# The private key that signs access tokens: P-256, PKCS#8, base64 on one line.
add JWT_SIGNING_KEY "$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 \
  | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 | tr -d '\n')"

# Encrypts the authenticator secrets in the database.
add MFA_ENCRYPTION_KEY "$(openssl rand -base64 32)"

add FIRST_ADMIN_EMAIL "admin@example.test"
add FIRST_ADMIN_PASSWORD "$(openssl rand -hex 12)"
add DEMO_PASSWORD "$(openssl rand -hex 12)"

# In GitHub Codespaces the browser uses a forwarded address, which the API has to trust.
if [[ -n "${CODESPACE_NAME:-}" ]]; then
  add CODESPACE_ORIGIN "https://${CODESPACE_NAME}-8081.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-app.github.dev}"
fi

echo ".env is ready."
