-- Re-run on every `apply` for every tenant schema. The application role has no UPDATE or DELETE on append-only tables.
GRANT USAGE ON SCHEMA {{schema}} TO {{app_role}};
GRANT SELECT, INSERT ON ping, audit_log, idempotency_keys TO {{app_role}};
GRANT SELECT, INSERT ON outbox TO {{app_role}};
GRANT UPDATE (dispatched_at, attempts, last_error) ON outbox TO {{app_role}};
GRANT SELECT, INSERT, UPDATE ON audit_chain_head TO {{app_role}};
GRANT SELECT ON security_policy TO {{app_role}};
GRANT SELECT, INSERT ON users, password_history, sessions TO {{app_role}};
GRANT UPDATE (password_hash, password_changed_at, status, display_name) ON users TO {{app_role}};
GRANT UPDATE (last_seen_at, revoked_at, revoked_reason) ON sessions TO {{app_role}};
GRANT SELECT, INSERT, UPDATE ON login_throttle TO {{app_role}};
GRANT UPDATE (is_system_admin) ON users TO {{app_role}};
GRANT SELECT, INSERT ON legal_entities TO {{app_role}};
GRANT SELECT ON org_functions TO {{app_role}};
GRANT SELECT, INSERT ON org_units TO {{app_role}};
GRANT UPDATE (parent_id, legal_entity_id, status, closed_at) ON org_units TO {{app_role}};
-- The closure table is rewritten on a move; its rows are derived from org_units.parent_id and checked by verify.
GRANT SELECT, INSERT, DELETE ON org_unit_paths TO {{app_role}};
GRANT SELECT, INSERT ON org_unit_moves TO {{app_role}};
