#!/usr/bin/env bash
# Creates the development/staging secrets of the Compose stack as FILES in deploy/compose/secrets/ (never env vars, never committed).
# Safe to run twice: an existing file is kept. To change the database passwords, delete the files AND the volume (`down -v`): PostgreSQL
# keeps the roles it created on the first start.
#   postgres-superuser.password  cluster superuser (used once, by the init step)          read by postgres  (group 999,  0640)
#   estr-migrator.scram          SCRAM-SHA-256 verifier of the migrator's password         read by postgres  (group 999,  0640)
#   estr-migrator.password       the migrator's password (role estr_migrator)              read by migrator  (group 1654, 0640)
#   estr-app-db.password         the application role's password (estr_app)                read by migrator, api, worker (group 1654, 0640)
#   audit-anchor-key.pem         audit anchor signing key (ADR-020), NEVER replaced         read by worker    (group 1654, 0640)
#   audit-anchor-key.pub.pem     its public half                                           read by api, migrator (0644)
# Linux: the directory is 0700 and each file 0640 with the group of the container user that reads it (needs chgrp; falls back to sudo -n).
# Windows (Git Bash) / Docker Desktop: file modes do not reach the containers (they see 0777 root); dev only, see deploy/README.md.
# Needs the .NET SDK (the key and the verifier are made by the Migrator itself) and /dev/urandom.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(cd "$here/../.." && pwd)"
secrets="$here/secrets"
migrator=(dotnet run --project "$root/src/Hosts/Estr.Migrator" --)
case "$(uname -s)" in MINGW*|MSYS*|CYGWIN*) posix=0 ;; *) posix=1 ;; esac
app_gid=1654      # user `app` of mcr.microsoft.com/dotnet/aspnet
postgres_gid=999  # user `postgres` of the postgres image

if [ -f "$here/.env" ] && grep -Eq '^(POSTGRES_PASSWORD|ESTR_APP_DB_PASSWORD)=' "$here/.env"; then
  echo "$here/.env still holds passwords from the old layout. Delete it (secrets are files now; .env.example lists the settings)." >&2
  exit 1
fi

umask 077
mkdir -p "$secrets"
[ "$posix" -eq 1 ] && chmod 0700 "$secrets"

secret() { head -c "$1" /dev/urandom | od -An -tx1 | tr -d ' \n'; }
new_password() {   # new_password <file>: 48 hex characters, no newline
  if [ -f "$1" ]; then echo "kept $(basename "$1")"; else secret 24 > "$1"; echo "wrote $(basename "$1")"; fi
}
own() {            # own <gid> <mode> <file>
  [ "$posix" -eq 1 ] || return 0
  chmod "$2" "$3"
  chgrp "$1" "$3" 2>/dev/null || sudo -n chgrp "$1" "$3" 2>/dev/null || {
    echo "cannot give $(basename "$3") to group $1 (the container user). Run once: sudo chgrp $1 '$3'" >&2; exit 1; }
}

new_password "$secrets/postgres-superuser.password"
new_password "$secrets/estr-migrator.password"
new_password "$secrets/estr-app-db.password"
if [ ! -f "$secrets/estr-migrator.scram" ] || [ "$secrets/estr-migrator.password" -nt "$secrets/estr-migrator.scram" ]; then
  rm -f "$secrets/estr-migrator.scram"
  "${migrator[@]}" scram-verifier --password-file "$secrets/estr-migrator.password" --out "$secrets/estr-migrator.scram"
fi

key="$secrets/audit-anchor-key.pem"
pub="$secrets/audit-anchor-key.pub.pem"
if [ -f "$key" ] && [ -f "$pub" ]; then
  echo "audit anchor key exists; keeping it."
elif [ -f "$key" ] || [ -f "$pub" ]; then
  echo "Only one half of the audit anchor key pair exists in $secrets. Restore the missing half from your backup; do not create a new key." >&2
  exit 1
else
  "${migrator[@]}" audit-key-new --out "$key" --public-out "$pub"
fi

own "$postgres_gid" 0640 "$secrets/postgres-superuser.password"
own "$postgres_gid" 0640 "$secrets/estr-migrator.scram"
own "$app_gid" 0640 "$secrets/estr-migrator.password"
own "$app_gid" 0640 "$secrets/estr-app-db.password"
own "$app_gid" 0640 "$key"
[ "$posix" -eq 1 ] && chmod 0644 "$pub"
if [ "$posix" -eq 1 ]; then ls -ln "$secrets" | sed 1d | awk '{print $1, "gid=" $4, $9}'; fi
