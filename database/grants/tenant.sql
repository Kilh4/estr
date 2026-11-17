-- Re-run on every `apply` for every tenant schema. The application role has no UPDATE or DELETE on append-only tables.
GRANT USAGE ON SCHEMA {{schema}} TO {{app_role}};
GRANT SELECT, INSERT ON ping, audit_log, idempotency_keys TO {{app_role}};
GRANT SELECT, INSERT ON outbox TO {{app_role}};
GRANT UPDATE (dispatched_at, attempts, last_error) ON outbox TO {{app_role}};
GRANT SELECT, INSERT, UPDATE ON audit_chain_head TO {{app_role}};
