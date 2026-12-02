#!/bin/bash
# Runs once, when the postgres container initialises an empty data directory.
# The image's bootstrap account (POSTGRES_USER) is a superuser, so the application gets its own login instead:
# no superuser, no database or role creation, owner of the order_management database only (so its migrations
# and Wolverine can create their schemas there, and nothing else).
set -euo pipefail

: "${APP_DB_PASSWORD:?APP_DB_PASSWORD must be set}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres --set app_password="$APP_DB_PASSWORD" <<'SQL'
CREATE ROLE order_management_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT PASSWORD :'app_password';
CREATE DATABASE order_management OWNER order_management_app;
REVOKE ALL ON DATABASE order_management FROM PUBLIC;
SQL
