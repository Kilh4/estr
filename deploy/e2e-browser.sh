#!/usr/bin/env bash
# Browser end-to-end tests against the REAL stack (P0-4): PostgreSQL 18, Migrator, API and Worker in Docker Compose, the Angular app
# served by `ng serve` through web/proxy.conf.cjs, and Playwright driving Chromium. No mocks.
#   bash deploy/e2e-browser.sh                 start the stack, run `npm run test:browser`, tear the stack down (volumes included)
#   ESTR_E2E_KEEP=1 bash deploy/e2e-browser.sh leave the stack running afterwards (the Android emulator run in P0-5 uses it)
# Same rules as deploy/smoke.sh: secrets are files made by make-secrets.sh (git-ignored); the admin password is generated here,
# reaches the Migrator through stdin and the browser tests through an environment variable of that one process, and is never printed.
set -euo pipefail
export MSYS_NO_PATHCONV=1

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
compose_file="deploy/compose/compose.yaml"
project="estr-e2e"
export ESTR_API_PORT="${ESTR_E2E_API_PORT:-18090}"
# The Angular dev proxy sends every /v1 call with Host: shabeel.localhost, so the e2e tenant answers on that host.
host="shabeel.localhost"
dc() { docker compose -f "$compose_file" -p "$project" "$@"; }
step() { printf '\n== %s\n' "$*"; }

finish() {
  local code=$?
  if [ "$code" -ne 0 ]; then dc logs --tail 40 2>&1 | sed 's/^/  /' || true; fi
  if [ "${ESTR_E2E_KEEP:-0}" = "1" ]; then
    printf '\nstack left running (ESTR_E2E_KEEP=1): API on 127.0.0.1:%s; tear down: docker compose -f %s -p %s down -v\n' "$ESTR_API_PORT" "$compose_file" "$project"
  else
    step "tear down (down -v)"
    dc down -v --remove-orphans >/dev/null 2>&1 || true
  fi
  exit "$code"
}
trap finish EXIT

step "secrets (files, never variables)"
for f in postgres-superuser.password estr-migrator.password estr-migrator.scram estr-app-db.password audit-anchor-key.pem audit-anchor-key.pub.pem; do
  [ -f "deploy/compose/secrets/$f" ] || { bash deploy/compose/make-secrets.sh; break; }
done

step "build and start the stack (project $project, API on 127.0.0.1:$ESTR_API_PORT)"
dc up -d --build --wait

step "tenant on $host, admin user and role through the Migrator"
dc run --rm migrator create-tenant --code e2e --host "$host" --name "E2E Co" --app-role "${ESTR_APP_DB_ROLE:-estr_app}" | grep -E "^create-tenant"
admin_password="Estr-E2e-$(head -c 12 /dev/urandom | od -An -tx1 | tr -d ' \n')"
printf '%s' "$admin_password" | dc run --rm -T migrator create-user --code e2e --username admin --name "مدير الاختبار" --password-file - | grep -E "^create-user"
dc run --rm migrator grant-role --code e2e --username admin --role system_administrator | grep -E "^grant-role"

step "browser tests (Playwright)"
ESTR_WEB_API_PORT="$ESTR_API_PORT" ESTR_E2E_BASE_URL="http://127.0.0.1:4416" ESTR_E2E_USER=admin ESTR_E2E_PASSWORD="$admin_password" \
  npm run test:browser --prefix web
