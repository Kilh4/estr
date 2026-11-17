-- Independent review of slices 9–11 (2026-11-17), findings 11 and 15.

-- New audit lines are version 2 unless a writer says otherwise; the verifier also refuses a version 1 line after a version 2.
ALTER TABLE audit_log ALTER COLUMN hash_version SET DEFAULT 2;

-- The scope function resolves names in its own schema only, with pg_temp last, so a temporary table cannot stand in for
-- role_assignments or org_unit_paths.
DO $$
BEGIN
    EXECUTE format('ALTER FUNCTION %I.unit_visible(text, uuid) SET search_path = %I, pg_temp', current_schema(), current_schema());
END
$$;
