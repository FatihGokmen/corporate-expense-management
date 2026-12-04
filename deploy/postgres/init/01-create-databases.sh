#!/bin/sh
# Creates one database and one login role per service (database per service).
# Each role owns only its database; nobody else can connect to it.
set -eu

create_service_database() {
    db_name="$1"
    db_user="$2"
    db_password="$3"

    psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
        -v db_name="$db_name" -v db_user="$db_user" -v db_password="$db_password" <<'SQL'
CREATE ROLE :"db_user" LOGIN PASSWORD :'db_password';
CREATE DATABASE :"db_name" OWNER :"db_user";
REVOKE ALL ON DATABASE :"db_name" FROM PUBLIC;
GRANT CONNECT, TEMPORARY ON DATABASE :"db_name" TO :"db_user";
SQL

    # The default public schema is owned by pg_database_owner, so the service role can run migrations.
    echo "Created database '$db_name' for role '$db_user'."
}

# Service roles must not be able to open the maintenance database either.
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
    -c "REVOKE CONNECT ON DATABASE postgres FROM PUBLIC;"

create_service_database identity_db     identity_service     "$IDENTITY_DB_PASSWORD"
create_service_database expense_db      expense_service      "$EXPENSE_DB_PASSWORD"
create_service_database notification_db notification_service "$NOTIFICATION_DB_PASSWORD"
