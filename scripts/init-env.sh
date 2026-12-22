#!/usr/bin/env bash
# Creates .env with random secrets. Leaves an existing .env alone.
set -euo pipefail
cd "$(dirname "$0")/.."

if [[ -f .env ]]; then
  echo ".env already exists, nothing to do."
  exit 0
fi

umask 077
echo "POSTGRES_PASSWORD=$(openssl rand -hex 24)" > .env
echo "Created .env with random secrets."
