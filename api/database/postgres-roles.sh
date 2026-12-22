#!/usr/bin/env bash
# Runs once, when the PostgreSQL container creates its data directory.
#
#   policyhub_owner  owns the tables. Used only by the migrator, for a few seconds per release.
#   policyhub_app    used by the running API. Cannot create, change or drop tables, and can do
#                    to each table only what a migration grants.
set -euo pipefail

psql --set ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
  --set database="$POSTGRES_DB" \
  --set owner_password="$OWNER_DB_PASSWORD" --set app_password="$APP_DB_PASSWORD" <<'SQL'
CREATE ROLE policyhub_owner LOGIN PASSWORD :'owner_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
CREATE ROLE policyhub_app LOGIN PASSWORD :'app_password' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;

REVOKE ALL ON DATABASE :"database" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"database" TO policyhub_owner, policyhub_app;

REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO policyhub_owner;
GRANT USAGE ON SCHEMA public TO policyhub_app;
SQL
