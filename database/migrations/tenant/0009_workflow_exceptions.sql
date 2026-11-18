-- The approval engine, batch 2 (slice 14; target-architecture §17.1.6–7; constitution 17): a route has an owner, and a step
-- nobody may decide becomes an exception item with an owner and a due time, never a request left waiting in silence.

ALTER TABLE approval_routes ADD COLUMN owner_user_id uuid NULL;
UPDATE approval_routes r SET owner_user_id = u.id
FROM users u
WHERE u.tenant_id = r.tenant_id AND r.created_by = 'user:' || u.id::text AND r.owner_user_id IS NULL;

-- The exceptions list: work that cannot finish on its own. Raised by the engine (and later by the daily monitor), closed
-- by a person with a stated resolution; never deleted.
CREATE TABLE exception_items (
    tenant_id      uuid NOT NULL,
    id             uuid NOT NULL,
    kind           text NOT NULL CHECK (kind ~ '^[a-z]+\.[a-z_]+$'),
    subject_type   text NOT NULL,
    subject_id     uuid NOT NULL,
    step_no        integer NULL,
    title          text NOT NULL CHECK (char_length(title) BETWEEN 1 AND 200),
    detail         text NOT NULL DEFAULT '' CHECK (char_length(detail) <= 2000),
    owner_user_id  uuid NULL,
    due_at         timestamptz NOT NULL,
    status         text NOT NULL CHECK (status IN ('open', 'resolved')),
    raised_at      timestamptz NOT NULL,
    resolved_at    timestamptz NULL,
    resolved_by    text NULL,
    resolution     text NULL CHECK (resolution IS NULL OR char_length(resolution) BETWEEN 1 AND 1000),
    PRIMARY KEY (tenant_id, id),
    CHECK ((status = 'resolved') = (resolved_at IS NOT NULL AND resolved_by IS NOT NULL AND resolution IS NOT NULL)),
    CHECK (due_at > raised_at)
);
-- One open item per cause.
CREATE UNIQUE INDEX exception_items_one_open ON exception_items (tenant_id, kind, subject_id, coalesce(step_no, 0)) WHERE status = 'open';
CREATE INDEX exception_items_by_owner ON exception_items (tenant_id, owner_user_id, status, due_at);

CREATE TRIGGER exception_items_no_delete BEFORE DELETE ON exception_items FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER exception_items_no_truncate BEFORE TRUNCATE ON exception_items FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

CREATE FUNCTION exception_item_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF OLD.status <> 'open' OR NEW.id <> OLD.id OR NEW.kind <> OLD.kind OR NEW.subject_id <> OLD.subject_id
       OR NEW.step_no IS DISTINCT FROM OLD.step_no OR NEW.raised_at <> OLD.raised_at OR NEW.title <> OLD.title THEN
        RAISE EXCEPTION 'exception item % is closed once, and keeps its cause', OLD.id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER exception_items_guard BEFORE UPDATE ON exception_items FOR EACH ROW EXECUTE FUNCTION exception_item_guard();

ALTER TABLE exception_items ENABLE ROW LEVEL SECURITY;
ALTER TABLE exception_items FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON exception_items
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

-- Whoever looks after routes settles their exceptions, so sees the requests (BR-ACC08: system roles only grow).
INSERT INTO role_permissions (tenant_id, role_code, permission)
SELECT r.tenant_id, r.code, 'workflow.requests.view'
FROM roles r WHERE r.code = 'workflow_administrator';
