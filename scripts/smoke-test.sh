#!/usr/bin/env bash
# End-to-end check against a running `docker compose up` stack, through the gateway.
# Flow: Personnel creates and submits a 7,000 TRY expense -> HR approves -> Admin approves,
# then the Notification service log is searched for the correlation id of the submit call.
# Requires bash and curl only.
set -euo pipefail

GATEWAY="${GATEWAY:-http://localhost:${GATEWAY_PORT:-8080}}"
TENANT="${TENANT:-acme}"
PASSWORD="${DEMO_PASSWORD:-Demo123!}"
RUN_ID="smoke-$(date +%s)"

fail() { echo "FAIL: $*" >&2; exit 1; }
# First "name":"value" pair of a JSON body; top-level fields come before the nested history entries.
field() { grep -o "\"$1\":\"[^\"]*\"" <<<"$2" | head -n1 | cut -d'"' -f4; }

login() {
  local body
  body=$(curl -fsS -X POST "$GATEWAY/identity/api/v1/auth/login" \
    -H 'Content-Type: application/json' \
    -d "{\"tenantCode\":\"$TENANT\",\"email\":\"$1\",\"password\":\"$PASSWORD\"}") || fail "login failed for $1"
  field accessToken "$body"
}

call() { # method path token correlation-id [json]
  curl -fsS -X "$1" "$GATEWAY/expense$2" \
    -H "Authorization: Bearer $3" -H "X-Correlation-ID: $4" \
    -H 'Content-Type: application/json' ${5:+-d "$5"}
}

echo "Gateway: $GATEWAY  tenant: $TENANT  run: $RUN_ID"

personnel=$(login ayse@demo.com)
hr=$(login hr@demo.com)
admin=$(login admin@demo.com)
[[ -n "$personnel" && -n "$hr" && -n "$admin" ]] || fail "missing access token"
echo "OK   logged in as Personnel, HR and Admin"

created=$(call POST /api/v1/expenses "$personnel" "$RUN_ID-create" \
  '{"category":"Travel","amount":7000,"currency":"TRY","description":"Smoke test: two day customer visit in Ankara"}')
id=$(field id "$created")
[[ -n "$id" ]] || fail "expense was not created: $created"
echo "OK   created expense $id (Draft)"

submitted=$(call POST "/api/v1/expenses/$id/submit" "$personnel" "$RUN_ID-submit")
[[ "$(field status "$submitted")" == "Pending" ]] || fail "submit did not move to Pending: $submitted"
echo "OK   submitted, waiting for HR"

hr_result=$(call POST "/api/v1/expenses/$id/approve" "$hr" "$RUN_ID-hr")
[[ "$(field stage "$hr_result")" == "AwaitingAdmin" ]] || fail "amount above 5,000 TRY should need Admin: $hr_result"
echo "OK   HR approved, waiting for Admin (above 5,000 TRY)"

admin_result=$(call POST "/api/v1/expenses/$id/approve" "$admin" "$RUN_ID-admin")
[[ "$(field status "$admin_result")" == "Approved" ]] || fail "Admin approval failed: $admin_result"
echo "OK   Admin approved"

code=$(curl -s -o /dev/null -w '%{http_code}' "$GATEWAY/expense/internal/v1/expenses/$id" -H "Authorization: Bearer $admin")
[[ "$code" == "404" ]] || fail "internal endpoint must not be reachable through the gateway (got $code)"
echo "OK   internal endpoint is not exposed by the gateway"

if command -v docker >/dev/null 2>&1; then
  for _ in $(seq 1 30); do
    logs=$(docker compose logs notification --since 5m 2>/dev/null || true)
    if grep -q "$RUN_ID-submit" <<<"$logs" && grep -q "$RUN_ID-admin" <<<"$logs"; then
      echo "OK   notification service handled both events with the caller's correlation ids"
      echo "PASS"
      exit 0
    fi
    sleep 1
  done
  fail "no notification log line carries $RUN_ID-submit and $RUN_ID-admin"
fi

echo "PASS (notification log not checked: docker CLI not available)"
