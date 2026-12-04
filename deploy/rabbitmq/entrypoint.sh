#!/bin/sh
# Renders definitions.json with password hashes taken from environment variables,
# so passwords live only in .env and never in the repository.
set -eu

hash_password() {
    rabbitmqctl hash_password "$1" | tail -n 1
}

RABBITMQ_ADMIN_PASSWORD_HASH="$(hash_password "$RABBITMQ_ADMIN_PASSWORD")"
RABBITMQ_EXPENSE_PASSWORD_HASH="$(hash_password "$RABBITMQ_EXPENSE_PASSWORD")"
RABBITMQ_NOTIFICATION_PASSWORD_HASH="$(hash_password "$RABBITMQ_NOTIFICATION_PASSWORD")"

sed \
    -e "s|\${RABBITMQ_ADMIN_USER}|$RABBITMQ_ADMIN_USER|g" \
    -e "s|\${RABBITMQ_ADMIN_PASSWORD_HASH}|$RABBITMQ_ADMIN_PASSWORD_HASH|g" \
    -e "s|\${RABBITMQ_EXPENSE_PASSWORD_HASH}|$RABBITMQ_EXPENSE_PASSWORD_HASH|g" \
    -e "s|\${RABBITMQ_NOTIFICATION_PASSWORD_HASH}|$RABBITMQ_NOTIFICATION_PASSWORD_HASH|g" \
    /etc/rabbitmq/definitions.template.json > /etc/rabbitmq/definitions.json

chown rabbitmq:rabbitmq /etc/rabbitmq/definitions.json
chmod 600 /etc/rabbitmq/definitions.json

exec docker-entrypoint.sh rabbitmq-server
