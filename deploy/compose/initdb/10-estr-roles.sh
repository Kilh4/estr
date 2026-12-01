#!/bin/sh
# Official postgres init step (runs once, on an empty data directory, as the cluster superuser, over the local socket). It creates the
# database roles of deploy/compose/initdb/estr-roles.psql. The migrator's password never enters this container: only its SCRAM verifier
# (/run/secrets/estr_migrator_scram, made by make-secrets with `Estr.Migrator scram-verifier`). Works whether the entrypoint runs or sources it.
estr_init_roles() {
  verifier="$(cat /run/secrets/estr_migrator_scram)" || return 1
  if ! printf '%s' "$verifier" | grep -Eq '^SCRAM-SHA-256\$[0-9]+:[A-Za-z0-9+/=]+\$[A-Za-z0-9+/=]+:[A-Za-z0-9+/=]+$'; then
    echo "estr init: /run/secrets/estr_migrator_scram is not a SCRAM-SHA-256 verifier; run deploy/compose/make-secrets again" >&2
    return 1
  fi
  psql -v ON_ERROR_STOP=1 --no-psqlrc --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
    -v migrator_verifier="$verifier" -v db="$POSTGRES_DB" -f /docker-entrypoint-initdb.d/estr-roles.psql || return 1
  echo "estr init: roles estr_owner (NOLOGIN, owns $POSTGRES_DB), estr_migrator (LOGIN, SET estr_owner) created"
}
estr_init_roles || exit 1
