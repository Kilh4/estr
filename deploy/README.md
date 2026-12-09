# ESTR deployment: Docker Compose (development and staging only)

`deploy/compose/compose.yaml` runs the full stack (PostgreSQL 18, Migrator, API, Worker) on one machine. Use it **for development, CI and
staging**. It is **not** a production deployment. The sections below say what is hardened here and what production must add.

```
sh deploy/compose/make-secrets.sh              # or: pwsh deploy/compose/make-secrets.ps1   (once; keeps existing files)
docker compose -f deploy/compose/compose.yaml up -d --build --wait
bash deploy/smoke.sh                           # or: pwsh deploy/smoke.ps1   (own project "estr-smoke", torn down at the end)
bash deploy/check-build-context.sh context     # proves no secret file can enter an image
```

## Secrets

Every secret is a **file** in `deploy/compose/secrets/` (git-ignored), mounted through the top-level Compose `secrets:` at
`/run/secrets/<name>` only in the services that read it. None is an environment variable, so none appears in `docker compose config` or
`docker inspect` (the smoke test checks both against the actual values).

| File | Read by | Linux mode / group |
| --- | --- | --- |
| `postgres-superuser.password` | postgres (`POSTGRES_PASSWORD_FILE`, init only) | 0640, gid 999 (postgres) |
| `estr-migrator.scram` | postgres init step (a SCRAM-SHA-256 verifier, not a password) | 0640, gid 999 |
| `estr-migrator.password` | migrator (`ESTR_MIGRATOR_PASSWORD_FILE`) | 0640, gid 1654 (`app` of the .NET images) |
| `estr-app-db.password` | migrator (`ESTR_APP_DB_PASSWORD_FILE`), api and worker (`Estr:Database:PasswordFile`) | 0640, gid 1654 |
| `audit-anchor-key.pem` | worker only (signs audit anchors, ADR-020) | 0640, gid 1654 |
| `audit-anchor-key.pub.pem` | api, migrator | 0644 |

The folder is 0700 on Linux. On Windows `make-secrets.ps1` removes inherited ACLs and leaves the current user and SYSTEM; Docker Desktop
nevertheless shows bind-mounted files to every container as `0777 root`, so file modes protect nothing there. That is one reason this
layout is for development.

Role passwords never reach PostgreSQL in clear text: the migrator sends a SCRAM-SHA-256 verifier computed on the client
(`Estr.Persistence.ScramVerifier`, RFC 5802/7677; closes TD-010), and the migrator's own role is created from a verifier file made by
`Estr.Migrator scram-verifier`. The smoke admin password goes through stdin and a 0600 request file, never a command line.

## Database roles (TD-040)

| Role | Attributes | Used by |
| --- | --- | --- |
| `postgres` | the cluster superuser | the official init mechanism, **once**, on an empty volume (`compose/initdb/10-estr-roles.sh` runs `estr-roles.psql`) |
| `estr_owner` | NOLOGIN, CREATEROLE; no SUPERUSER, BYPASSRLS, CREATEDB, REPLICATION | owns the database and every schema and table |
| `estr_migrator` | LOGIN, no attribute; member of `estr_owner` with SET only; sessions start as `estr_owner` | the Migrator |
| `estr_app` | LOGIN, NOINHERIT, nothing else; RLS applies | API and Worker |

No migration needs a superuser (no extension, no untrusted language); if one ever does (for example `CREATE EXTENSION btree_gist`), it
goes into the init step, run by `postgres`, and is listed here. `Estr.IntegrationTests/DeploymentRolesTests` runs `estr-roles.psql` on a
fresh database and migrates, creates a tenant and verifies as `estr_migrator`.

## Container hardening

All four services: `cap_drop: ALL` with no `cap_add` (PostgreSQL runs as uid 999 from the start, so it needs none), `no-new-privileges`,
read-only root filesystem with small tmpfs mounts, `pids_limit`, memory and CPU limits, an internal network with no route out; only the API
port is published, on 127.0.0.1 by default. Images: pinned base digests, non-root user, an allow-list `.dockerignore` plus a deny list for
key, certificate, `.env`, password and `secrets/` files (`deploy/check-build-context.sh` plants decoys and proves none arrives).

## Health and restarts

* API: `/health/ready` (process and PostgreSQL).
* Worker: `deploy/docker/worker-health.sh` checks **each loop** (outbox every 2 s, audit integrity daily) has had a successful cycle within
  its period plus grace (outbox 1 min; audit period + 30 min). A cycle where every tenant failed is not a success; the failing tenants are
  printed and appear in `docker inspect --format '{{json .State.Health}}'`. A failed audit run is retried after 5 minutes, not a day later.
* `restart: unless-stopped` (postgres, api, worker) restarts a container that **exits**. **Docker Compose does not restart a container that
  is running but unhealthy**: health only gates `up --wait`, `ps` and monitoring. The migrator is a one-shot job (`restart: "no"`).

## What production needs (not provided here)

1. **A secret store** (Vault, a cloud KMS/secret manager, or Kubernetes secrets with encryption at rest) instead of files on the host;
   rotation of the database passwords and of the audit anchor key's custody without downtime.
2. **Key custody for the audit anchor key**: the private key in an HSM or KMS (signing as a service), never on the application host; the
   public key and the anchors in WORM storage outside the database host (ADR-020, P1 hardening). Backup of the key under dual control.
3. **An orchestrator that acts on health** (Kubernetes liveness/readiness, Nomad, systemd with watchdog) so an unhealthy worker is replaced.
4. **TLS** to PostgreSQL and in front of the API; `AllowedHosts` from the tenant registry (TD-008).
5. Managed PostgreSQL or a replicated cluster with tested backup and restore, and monitoring and alerting on the health outputs above.
