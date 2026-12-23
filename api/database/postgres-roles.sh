#!/usr/bin/env bash
# Creates the database and its two roles. Runs when the PostgreSQL container creates its data
# directory, and before each deployment to Azure, so it must work a second time. The administrator
# need not be a superuser, because a managed server does not offer that.
#
#   policyhub_owner  owns the tables. Used only by the migrator, for a few seconds per release.
#   policyhub_app    used by the running API. Cannot create, change or drop tables, and can do
#                    to each table only what a migration grants.
set -euo pipefail

admin() { psql --no-psqlrc --set ON_ERROR_STOP=1 --set database="$POSTGRES_DB" --username "$POSTGRES_USER" "$@"; }

admin --dbname postgres <<'SQL'
SELECT format('CREATE DATABASE %I', :'database')
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'database') \gexec
SQL

admin --dbname "$POSTGRES_DB" \
  --set owner_password="$OWNER_DB_PASSWORD" --set app_password="$APP_DB_PASSWORD" <<'SQL'
SELECT format('CREATE ROLE %I LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS', name)
FROM unnest(ARRAY['policyhub_owner', 'policyhub_app']) AS name
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = name) \gexec

ALTER ROLE policyhub_owner PASSWORD :'owner_password';
ALTER ROLE policyhub_app PASSWORD :'app_password';

REVOKE ALL ON DATABASE :"database" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"database" TO policyhub_owner, policyhub_app;

REVOKE ALL ON SCHEMA public FROM PUBLIC;
GRANT USAGE, CREATE ON SCHEMA public TO policyhub_owner;
GRANT USAGE ON SCHEMA public TO policyhub_app;
SQL
