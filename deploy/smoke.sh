#!/usr/bin/env bash
# Smoke test of the full Compose stack (PostgreSQL, Migrator, API, Worker). Linux and Git Bash; the Windows twin is deploy/smoke.ps1.
#   bash deploy/smoke.sh                 build, start, test, tear down (volumes included)
#   ESTR_SMOKE_KEEP=1 bash deploy/smoke.sh   leave the stack running afterwards (to look around); tear it down yourself with
#                                        docker compose -f deploy/compose/compose.yaml -p estr-smoke down -v
# It uses its own Compose project name (estr-smoke) and port (ESTR_SMOKE_PORT, default 18080), so it never touches a stack you run by hand.
# Steps: secrets are files (compose config and docker inspect carry no secret) -> the build context holds no secret -> up --wait
#   -> roles: estr_owner / estr_migrator / estr_app, none superuser, the tenant schema owned by estr_owner -> migrator exited 0 -> tenant + user + role through the Migrator -> sign in -> ping twice with one Idempotency-Key
#   -> one audit line -> the outbox row is dispatched BY THE WORKER (its log names the row; the API log has no outbox line)
#   -> audit integrity (API check, then the Worker's own scheduled run writes a signed anchor, then the Migrator verifies it)
#   -> restart without deleting the volume: the data is still there -> down -v.
set -euo pipefail
export MSYS_NO_PATHCONV=1   # Git Bash on Windows must not rewrite /var/lib/... arguments

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/.." && pwd)"
cd "$root"   # relative paths below: a native docker.exe on Windows does not understand Git Bash's /c/... paths
compose_file="deploy/compose/compose.yaml"
export ESTR_API_PORT="${ESTR_SMOKE_PORT:-18080}"
export ESTR_AUDIT_INTEGRITY_HOURS="${ESTR_AUDIT_INTEGRITY_HOURS:-0.02}"   # 72 s: the worker's scheduled check runs during the test
project="estr-smoke"
host="smoke.localhost"
base="http://$host:$ESTR_API_PORT"
dc() { docker compose -f "$compose_file" -p "$project" "$@"; }
step() { printf '\n== %s\n' "$*"; }
fail() { printf 'SMOKE FAILED: %s\n' "$*" >&2; exit 1; }
curl_api() { curl -sS --resolve "$host:$ESTR_API_PORT:127.0.0.1" "$@"; }
json_get() { sed -n "s/.*\"$1\":\"\\([^\"]*\\)\".*/\\1/p" | head -n1; }   # a string field of a flat JSON answer
db() { dc exec -T postgres sh -c "psql -U \"\$POSTGRES_USER\" -d \"\$POSTGRES_DB\" -tA -c \"$1\""; }

finish() {
  local code=$?
  if [ "$code" -ne 0 ]; then
    printf '\n== logs (last 60 lines per service)\n'
    dc logs --tail 60 2>&1 || true
  fi
  if [ "${ESTR_SMOKE_KEEP:-0}" = "1" ]; then
    printf '\nstack left running (ESTR_SMOKE_KEEP=1): %s\n' "$base"
  else
    step "tear down (down -v)"
    dc down -v --remove-orphans || true
  fi
  rm -rf "artifacts/smoke-$$"
  [ "$code" -eq 0 ] && printf '\nSMOKE OK\n'
  exit "$code"
}
trap finish EXIT

secret_files="postgres-superuser.password estr-migrator.password estr-migrator.scram estr-app-db.password"
step "secrets (files, never variables)"
for f in $secret_files audit-anchor-key.pem audit-anchor-key.pub.pem; do
  [ -f "deploy/compose/secrets/$f" ] || { bash deploy/compose/make-secrets.sh; break; }
done
# no_secret_in <what> <file>: none of the secret values (passwords, verifier, private key body) occurs in the file.
no_secret_in() {
  local f value
  for f in $secret_files; do
    value="$(cat "deploy/compose/secrets/$f")"
    if grep -qF -- "$value" "$2"; then fail "$1 contains the value of secrets/$f"; fi
  done
  value="$(sed -n 2p deploy/compose/secrets/audit-anchor-key.pem)"
  if grep -qF -- "$value" "$2"; then fail "$1 contains the audit anchor private key"; fi
}

step "compose config: no secret value"
dc config -q && echo "compose config: ok"
mkdir -p artifacts; config_out="artifacts/smoke-config-$$.yaml"
dc config > "$config_out"
echo "lines mentioning 'password' in compose config: $(grep -ci password "$config_out") (each is a secret NAME or a file path):"
grep -i password "$config_out" | sed 's/^ */  /' | sort -u
no_secret_in "docker compose config" "$config_out"
if grep -Eq '^ +[A-Z_]*PASSWORD: ' "$config_out"; then fail "a *PASSWORD environment variable is set in compose config"; fi
rm -f "$config_out"
echo "compose config: no secret value, no PASSWORD variable"

step "build context: the deny list keeps secrets out even inside allowed folders"
bash deploy/check-build-context.sh

step "up --build --wait"
dc up -d --build --wait --wait-timeout 300
dc ps -a

step "container states"
migrator_exit="$(docker inspect -f '{{.State.ExitCode}}' "$(dc ps -aq migrator)")"
echo "migrator exit code: $migrator_exit"
[ "$migrator_exit" = "0" ] || fail "migrator did not finish with exit 0"
for service in postgres api worker; do
  health="$(docker inspect -f '{{.State.Health.Status}}' "$(dc ps -q "$service")")"
  echo "$service health: $health"
  [ "$health" = "healthy" ] || fail "$service is not healthy"
done
dc logs migrator 2>&1 | grep -E "^migrator-1  \| (apply: done|verify: ok)" | sed 's/^migrator-1  | //'

step "images: no secret-like file inside"
bash deploy/check-build-context.sh images

step "docker inspect: no password in any container's environment"
for cid in $(dc ps -aq); do
  name="$(docker inspect -f '{{.Name}}' "$cid")"
  env_out="artifacts/smoke-env-$$"
  docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' "$cid" > "$env_out"
  no_secret_in "the environment of $name" "$env_out"
  if grep -Eiq '^[A-Za-z_]*PASSWORD=' "$env_out"; then fail "$name has a *PASSWORD= variable: $(grep -Ei '^[A-Za-z_]*PASSWORD=' "$env_out" | cut -d= -f1)"; fi
  echo "$name: no secret in env; secret-related variables: $(grep -Ei 'password|secret|key' "$env_out" | cut -d= -f1 | tr '\n' ' ')"
  rm -f "$env_out"
done

step "database roles (TD-040): no superuser outside the one-time init"
db "select rolname, rolsuper, rolcreaterole, rolbypassrls, rolcreatedb, rolcanlogin, rolinherit from pg_roles where rolname like 'estr%' order by rolname" | sed 's/^/  /'
[ "$(db "select count(*) from pg_roles where rolname in ('estr_owner','estr_migrator','estr_app') and not rolsuper and not rolbypassrls and not rolcreatedb and not rolreplication")" = "3" ] \
  || fail "estr_owner, estr_migrator and estr_app must all exist without SUPERUSER, BYPASSRLS, CREATEDB, REPLICATION"
[ "$(db "select count(*) from pg_roles where rolname in ('estr_migrator','estr_app') and rolcreaterole")" = "0" ] || fail "only estr_owner may have CREATEROLE"
[ "$(db "select rolcanlogin from pg_roles where rolname = 'estr_owner'")" = "f" ] || fail "estr_owner must be NOLOGIN"
db "select 'membership: ' || m.member::regrole || ' -> ' || m.roleid::regrole || ' (inherit ' || m.inherit_option || ', set ' || m.set_option || ', admin ' || m.admin_option || ')' from pg_auth_members m where m.member = 'estr_migrator'::regrole" | sed 's/^/  /'
db "select 'estr_migrator setting: ' || array_to_string(s.setconfig, ',') from pg_db_role_setting s join pg_roles r on r.oid = s.setrole where r.rolname = 'estr_migrator'" | sed 's/^/  /'
echo "  database owner: $(db "select datdba::regrole from pg_database where datname = current_database()")"
platform_owner="$(db "select nspowner::regrole::text from pg_namespace where nspname = 'platform'")"
echo "  platform schema owner: $platform_owner"
[ "$platform_owner" = "estr_owner" ] || fail "platform schema is not owned by estr_owner"
[ "$(db "select count(*) from pg_authid where rolname in ('estr_migrator','estr_app') and rolpassword like 'SCRAM-SHA-256_4096:%'")" = "2" ] || fail "role passwords are not SCRAM-SHA-256 verifiers"
echo "  estr_migrator and estr_app passwords: SCRAM-SHA-256 verifiers (4096 iterations)"

step "tenant, user and role through the Migrator"
admin_password="Estr-Smoke-$(head -c 12 /dev/urandom | od -An -tx1 | tr -d ' \n')"
dc run --rm migrator create-tenant --code smoke --host "$host" --name "Smoke Co" --app-role "${ESTR_APP_DB_ROLE:-estr_app}" | grep -E "^create-tenant"
tenant_owner="$(db "select nspowner::regrole::text from pg_namespace where nspname = 't_smoke'")"
echo "  tenant schema owner: $tenant_owner"
[ "$tenant_owner" = "estr_owner" ] || fail "t_smoke is not owned by estr_owner"
# The admin password goes through stdin (never an argument nor a variable of any process): printf is a shell builtin.
printf '%s' "$admin_password" | dc run --rm -T migrator create-user --code smoke --username admin --name "Smoke Admin" --password-file - | grep -E "^create-user"
dc run --rm migrator grant-role --code smoke --username admin --role system_administrator | grep -E "^grant-role"

step "sign in through the API"
tmp="artifacts/smoke-$$"; mkdir -p "$tmp"   # response files, relative: a native curl.exe on Windows can write neither /dev/null nor MSYS /tmp paths
# The sign-in body is a 0600 file read by curl (@file), so the password is not on curl's command line.
(umask 077; printf '{"username":"admin","password":"%s","client":"device"}' "$admin_password" > "$tmp/login.json")
login="$(curl_api -X POST "$base/v1/identity/sessions" -H 'Content-Type: application/json' --data-binary "@$tmp/login.json")"
rm -f "$tmp/login.json"
token="$(printf '%s' "$login" | json_get deviceToken)"
[ -n "$token" ] || fail "sign-in returned no device token: $login"
echo "sign-in: ok (device session)"
me_status="$(curl_api -o "$tmp/me" -w '%{http_code}' "$base/v1/identity/me" -H "Authorization: Bearer $token")"
echo "me: $me_status"
[ "$me_status" = "200" ] || fail "/v1/identity/me answered $me_status"

step "ping twice with one Idempotency-Key"
key="smoke-$(date +%s)-$RANDOM"
ping() { curl_api -D "$1" -o "$2" -w '%{http_code}' -X POST "$base/v1/diagnostics/pings" -H "Authorization: Bearer $token" -H "Idempotency-Key: $key" -H 'Content-Type: application/json' -d '{"message":"smoke ping"}'; }
first_status="$(ping "$tmp/h1" "$tmp/b1")"
second_status="$(ping "$tmp/h2" "$tmp/b2")"
echo "http ping: $first_status"
[ "$first_status" = "201" ] || fail "first ping answered $first_status: $(cat "$tmp/b1")"
ping_id="$(json_get id < "$tmp/b1")"
[ -n "$ping_id" ] || fail "no ping id in $(cat "$tmp/b1")"
[ "$(json_get id < "$tmp/b2")" = "$ping_id" ] && grep -qi '^idempotent-replayed: true' "$tmp/h2" || fail "replay did not return the same ping ($(cat "$tmp/b2"))"
echo "replay: same id ($second_status, Idempotent-Replayed: true)"
audit_lines="$(db "select count(*) from t_smoke.audit_log where entity = 'ping' and entity_id = '$ping_id'")"
echo "audit lines: $audit_lines"
[ "$audit_lines" = "1" ] || fail "expected exactly one audit line for the ping, found $audit_lines"
ping_rows="$(db "select count(*) from t_smoke.ping where id = '$ping_id'")"
[ "$ping_rows" = "1" ] || fail "expected one ping row, found $ping_rows"

step "outbox row is dispatched by the worker"
outbox_id="$(db "select id from t_smoke.outbox where event_type = 'diagnostics.ping.created' and payload->>'pingId' = '$ping_id'" | head -n1)"
[ -n "$outbox_id" ] || fail "no outbox row for the ping"
for _ in $(seq 1 30); do
  dispatched="$(db "select dispatched_at is not null from t_smoke.outbox where id = '$outbox_id'")"
  [ "$dispatched" = "t" ] && break
  sleep 1
done
[ "$dispatched" = "t" ] || fail "outbox row $outbox_id was not dispatched within 30 s"
if dc logs worker 2>&1 | grep -q "Outbox diagnostics.ping.created v1 $outbox_id"; then
  echo "outbox dispatched by worker: 1 (worker log: Outbox diagnostics.ping.created v1 $outbox_id)"
else
  fail "the worker log has no delivery line for outbox row $outbox_id"
fi
api_outbox_lines="$(dc logs api 2>&1 | grep -c "Outbox diagnostics" || true)"
echo "outbox lines in the API log: $api_outbox_lines"
[ "$api_outbox_lines" = "0" ] || fail "the API delivered outbox events; it must not"
echo "$(db "select attempts from t_smoke.outbox where id = '$outbox_id'") attempt(s), dispatched_at set"

step "audit integrity: a person's check through the API"
check="$(curl_api -X POST "$base/v1/audit/integrity/checks" -H "Authorization: Bearer $token")"
echo "$check"
printf '%s' "$check" | grep -q '"ok":true' || fail "integrity check failed: $check"
printf '%s' "$check" | grep -q '"anchoring":true' || fail "integrity check ran without anchoring: $check"
echo "audit integrity (api check): ok, anchoring on"

step "audit integrity: the worker's scheduled run anchors the head (every 72 s in this test)"
anchored=""
for _ in $(seq 1 40); do
  anchored="$(db "select count(*) from t_smoke.integrity_runs where ran_by like '%audit-integrity%' and ok and anchored_seq is not null")"
  [ "${anchored:-0}" -ge 1 ] && break
  sleep 5
done
[ "${anchored:-0}" -ge 1 ] || fail "the worker did not write a clean anchored run within 200 s"
echo "audit integrity (worker run): $anchored clean anchored run(s)"
anchor_files="$(dc run --rm --no-deps --entrypoint ls migrator /var/lib/estr/anchors | wc -l | tr -d ' ')"
echo "anchor files on the volume: $anchor_files"
[ "$anchor_files" -ge 1 ] || fail "no anchor file on the anchors volume"
dc run --rm migrator verify | tail -n 1

step "worker health covers both loops (docker inspect .State.Health, last probe)"
docker inspect -f '{{range .State.Health.Log}}{{.Output}}{{end}}' "$(dc ps -q worker)" | tail -n 2 | sed 's/^/  /'
dc exec -T worker /app/worker-health.sh | tee "$tmp/health"
grep -q '^outbox: alive' "$tmp/health" && grep -q '^audit-integrity: alive' "$tmp/health" || fail "worker health does not report both loops alive"

step "restart without deleting the volume: data survives"
dc down
dc up -d --wait --wait-timeout 300
after="$(db "select count(*) from t_smoke.audit_log where entity = 'ping' and entity_id = '$ping_id'")"
echo "audit lines after restart: $after"
[ "$after" = "1" ] || fail "the ping audit line is gone after restart"
dc run --rm migrator verify | tail -n 1
dc ps
