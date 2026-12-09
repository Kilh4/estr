#!/bin/sh
# Entry point of the Migrator image.
#   no arguments  apply the migrations, then verify (migrations, RLS, audit chains, invariants and, when a key is mounted, the anchors)
#   arguments     passed to the Migrator unchanged (`create-tenant ...`, `grant-role ...`); `verify` also gets the anchor options
# Connection: ESTR_MIGRATOR_CONNECTION (no password) + the password FILE in ESTR_MIGRATOR_PASSWORD_FILE (read by the Migrator itself).
# Application role: ESTR_APP_DB_ROLE + the password FILE in ESTR_APP_DB_PASSWORD_FILE. No password is ever an argument or a variable.
set -eu

migrator() { dotnet /app/Estr.Migrator.dll "$@"; }

verify() {
  if [ -n "${Estr__Audit__AnchorDirectory:-}" ] && [ -n "${Estr__Audit__AnchorKeyFile:-}" ]; then
    migrator verify --anchors "$Estr__Audit__AnchorDirectory" --anchor-key "$Estr__Audit__AnchorKeyFile" "$@"
  else
    migrator verify "$@"
  fi
}

if [ "$#" -eq 0 ]; then
  migrator apply --app-role "${ESTR_APP_DB_ROLE:-estr_app}" --app-password-file "${ESTR_APP_DB_PASSWORD_FILE:?ESTR_APP_DB_PASSWORD_FILE is not set}"
  verify
elif [ "$1" = "verify" ]; then
  shift
  verify "$@"
else
  migrator "$@"
fi
