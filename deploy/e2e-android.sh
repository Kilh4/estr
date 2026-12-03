#!/usr/bin/env bash
# The Android app against the REAL stack on the emulator (P0-5 slice b). Git Bash on the development machine.
#   bash deploy/e2e-android.sh
# Compose stack (PostgreSQL 18, Migrator, API, Worker) on 127.0.0.1:18090, a tenant answering on host 10.0.2.2 (the emulator's
# alias of this machine; the debug APK's only cleartext host), the debug APK built from web/ and installed on the AVD estr_api36,
# then web/tests/android.device.mjs signs in, sends a ping and screenshots the phone, and the audit line is read from PostgreSQL.
# Secrets: files from make-secrets.sh; the admin password is generated here, goes to the Migrator by stdin and to the device script
# by its environment only, and is never printed. Everything is torn down at the end (emulator killed, down -v).
set -euo pipefail
export MSYS_NO_PATHCONV=1

root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root"
compose_file="deploy/compose/compose.yaml"
project="estr-e2e-android"
export ESTR_API_PORT=18090   # web/src/platform.ts: nativeApiBase
sdk="${ANDROID_HOME:?ANDROID_HOME not set}"
adb="$sdk/platform-tools/adb"
emulator="$sdk/emulator/emulator"
dc() { docker compose -f "$compose_file" -p "$project" "$@"; }
db() { dc exec -T postgres sh -c "psql -U \"\$POSTGRES_USER\" -d \"\$POSTGRES_DB\" -tA -c \"$1\""; }
step() { printf '\n== %s\n' "$*"; }
emu_pid=""

finish() {
  local code=$?
  step "tear down"
  "$adb" emu kill >/dev/null 2>&1 || true
  [ -n "$emu_pid" ] && kill "$emu_pid" >/dev/null 2>&1 || true
  [ "$code" -ne 0 ] && dc logs --tail 30 2>&1 | sed 's/^/  /' || true
  dc down -v --remove-orphans >/dev/null 2>&1 || true
  exit "$code"
}
trap finish EXIT

step "debug APK from the current web build"
npm run build --prefix web >/dev/null
(cd mobile && npx cap sync android >/dev/null)
(cd mobile/android && ./gradlew --no-daemon -q assembleDebug)
bash mobile/check-apk.sh mobile/android/app/build/outputs/apk/debug/app-debug.apk debug

step "secrets and stack (project $project, API on port $ESTR_API_PORT)"
for f in postgres-superuser.password estr-migrator.password estr-migrator.scram estr-app-db.password audit-anchor-key.pem audit-anchor-key.pub.pem; do
  [ -f "deploy/compose/secrets/$f" ] || { bash deploy/compose/make-secrets.sh; break; }
done
dc up -d --build --wait
dc run --rm migrator create-tenant --code mob --host 10.0.2.2 --name "Mobile Co" --app-role "${ESTR_APP_DB_ROLE:-estr_app}" | grep -E "^create-tenant"
admin_password="Estr-Mob-$(head -c 12 /dev/urandom | od -An -tx1 | tr -d ' \n')"
printf '%s' "$admin_password" | dc run --rm -T migrator create-user --code mob --username admin --name "مدير الجوال" --password-file - | grep -E "^create-user"
dc run --rm migrator grant-role --code mob --username admin --role system_administrator | grep -E "^grant-role"

step "emulator estr_api36 (headless)"
"$emulator" -avd estr_api36 -no-window -no-snapshot -no-audio -no-boot-anim -gpu swiftshader_indirect -memory 2048 >/dev/null 2>&1 &
emu_pid=$!
"$adb" wait-for-device
for _ in $(seq 1 120); do [ "$("$adb" shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 2; done
echo "emulator: $("$adb" shell getprop ro.product.model | tr -d '\r'), Android $("$adb" shell getprop ro.build.version.release | tr -d '\r') (API $("$adb" shell getprop ro.build.version.sdk | tr -d '\r'))"
"$adb" install -r mobile/android/app/build/outputs/apk/debug/app-debug.apk | tail -1

step "sign in and ping from the app"
mkdir -p artifacts/mobile
(cd web && ESTR_E2E_USER=admin ESTR_E2E_PASSWORD="$admin_password" ESTR_E2E_OUT=../artifacts/mobile node tests/android.device.mjs)

step "the ping is in the audit log, done by the device session"
ping_id="$(sed -n 's/.*"id":"\([^"]*\)".*/\1/p' artifacts/mobile/mobile-ping.json)"
db "select 'audit: seq ' || seq || ' ' || action || ' ' || entity || ' ' || entity_id || ' by ' || actor from t_mob.audit_log where entity_id = '$ping_id'"
db "select 'session: kind ' || kind || ', user agent ' || coalesce(user_agent, '-') from t_mob.sessions where revoked_at is null order by created_at desc limit 1"
# No raw logcat in the output: plugin arguments can hold credentials (Capacitor logging is off: capacitor.config.json loggingBehavior none).
echo "logcat lines naming the admin password: $("$adb" logcat -d 2>/dev/null | grep -cF -- "$admin_password" || true) (must be 0)"
