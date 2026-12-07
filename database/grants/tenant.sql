-- Re-run on every `apply` for every tenant schema. The application role has no UPDATE or DELETE on append-only tables.
GRANT USAGE ON SCHEMA {{schema}} TO {{app_role}};
GRANT SELECT, INSERT ON ping, audit_log, idempotency_keys TO {{app_role}};
GRANT SELECT, INSERT ON outbox TO {{app_role}};
GRANT UPDATE (dispatched_at, attempts, last_error) ON outbox TO {{app_role}};
GRANT SELECT, INSERT, UPDATE ON audit_chain_head TO {{app_role}};
GRANT SELECT ON security_policy TO {{app_role}};
GRANT SELECT, INSERT ON users, password_history, sessions TO {{app_role}};
GRANT UPDATE (password_hash, password_changed_at, status, display_name) ON users TO {{app_role}};
GRANT UPDATE (last_seen_at, revoked_at, revoked_reason, csrf_hash) ON sessions TO {{app_role}};  -- csrf_hash: SEC-1 renewal
GRANT SELECT, INSERT, UPDATE ON login_throttle TO {{app_role}};
GRANT SELECT, INSERT ON legal_entities TO {{app_role}};
GRANT SELECT ON org_functions TO {{app_role}};
GRANT SELECT, INSERT ON org_units TO {{app_role}};
GRANT UPDATE (parent_id, legal_entity_id, status, closed_at) ON org_units TO {{app_role}};
-- The closure table is rewritten on a move; its rows are derived from org_units.parent_id and checked by verify.
GRANT SELECT, INSERT, DELETE ON org_unit_paths TO {{app_role}};
GRANT SELECT, INSERT ON org_unit_moves TO {{app_role}};
GRANT SELECT ON permissions TO {{app_role}};
GRANT SELECT, INSERT ON roles TO {{app_role}};
GRANT SELECT, INSERT ON role_permissions TO {{app_role}};
GRANT SELECT, INSERT ON role_assignments TO {{app_role}};
GRANT UPDATE (revoked_at, revoked_by) ON role_assignments TO {{app_role}};
GRANT EXECUTE ON FUNCTION unit_visible(text, uuid) TO {{app_role}};
GRANT SELECT, INSERT ON integrity_runs TO {{app_role}};
-- Lists (slice 12): nothing is deleted; an item's code, origin, start and behaviour never change (choice_item_identity); product rows only by migration (choice_product_guard).
GRANT SELECT, INSERT ON choice_lists TO {{app_role}};
GRANT SELECT, INSERT ON choice_items TO {{app_role}};
GRANT UPDATE (name, description, sort_order, valid_to, changed_at, changed_by) ON choice_items TO {{app_role}};
-- Workflow (slice 13): route versions and steps are written once; a request moves its status once; a step is decided once.
GRANT SELECT ON workflow_document_types TO {{app_role}};
GRANT SELECT, INSERT ON approval_routes, approval_route_versions, approval_route_steps, general_requests TO {{app_role}};
GRANT SELECT, INSERT ON approval_requests, approval_request_steps TO {{app_role}};
GRANT UPDATE (status, decided_at) ON approval_requests TO {{app_role}};
GRANT UPDATE (status, acted_by, acted_at, comment) ON approval_request_steps TO {{app_role}};
-- Exceptions (slice 14): raised once, closed once with a resolution, never deleted.
GRANT SELECT, INSERT ON exception_items TO {{app_role}};
GRANT UPDATE (status, resolved_at, resolved_by, resolution) ON exception_items TO {{app_role}};
-- Return and partial approval (slice 15).
GRANT UPDATE (approved_amount) ON approval_requests TO {{app_role}};
GRANT UPDATE (approved_amount) ON approval_request_steps TO {{app_role}};
GRANT SELECT, INSERT ON approval_request_notes TO {{app_role}};
-- Money at the database (0013): the amount domain and the currency-scale checks the CHECK constraints call as the writer.
GRANT USAGE ON TYPE money_amount TO {{app_role}};
GRANT EXECUTE ON FUNCTION currency_scale(char), amount_at_currency_scale(numeric, char) TO {{app_role}};
