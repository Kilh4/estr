-- The approval engine, batch 1 (delivery plan phase 1, slice 13; target-architecture §17.1; docs/business-rules/workflow.md):
-- a route per document type and unit, kept in dated versions; steps by role and amount; a request freezes the version in
-- force when it is sent; nobody approves their own request or two steps of one request (constitution 6).

-- What can be sent for approval. Each module registers its document types in its own migration.
CREATE TABLE workflow_document_types (
    tenant_id   uuid NOT NULL,
    code        text NOT NULL CHECK (code ~ '^[a-z]+\.[a-z_]+$'),
    name        text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    module      text NOT NULL CHECK (module ~ '^[a-z]+$'),
    created_at  timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, code)
);

-- A route applies to its scope unit and everything under it; the nearest route up the tree wins, so a department can have
-- a ladder of its own (requirements-v2 §16: the ladder differs by department). Routes are configuration every user may
-- read (the sender sees the path before sending), so the scope column is not a unit_id of a record.
CREATE TABLE approval_routes (
    tenant_id      uuid NOT NULL,
    id             uuid NOT NULL,
    document_type  text NOT NULL,
    scope_unit_id  uuid NOT NULL REFERENCES org_units (id),
    name           text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    created_at     timestamptz NOT NULL,
    created_by     text NOT NULL,
    PRIMARY KEY (tenant_id, id),
    UNIQUE (tenant_id, document_type, scope_unit_id),
    FOREIGN KEY (tenant_id, document_type) REFERENCES workflow_document_types (tenant_id, code)
);

-- A change to a route is a new version from a moment on; versions are never edited (target-architecture §17.1.8).
CREATE TABLE approval_route_versions (
    tenant_id       uuid NOT NULL,
    route_id        uuid NOT NULL,
    version         integer NOT NULL CHECK (version >= 1),
    effective_from  timestamptz NOT NULL,
    note            text NOT NULL DEFAULT '' CHECK (char_length(note) <= 500),
    created_at      timestamptz NOT NULL,
    created_by      text NOT NULL,
    PRIMARY KEY (tenant_id, route_id, version),
    FOREIGN KEY (tenant_id, route_id) REFERENCES approval_routes (tenant_id, id)
);

CREATE TABLE approval_route_steps (
    tenant_id   uuid NOT NULL,
    route_id    uuid NOT NULL,
    version     integer NOT NULL,
    step_no     integer NOT NULL CHECK (step_no BETWEEN 1 AND 10),
    name        text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 80),
    role_code   text NOT NULL,
    -- The step applies to amounts from min_amount up to max_amount, both included (SAR, constitution 2).
    min_amount  numeric(18, 2) NOT NULL DEFAULT 0 CHECK (min_amount >= 0),
    max_amount  numeric(18, 2) NULL,
    PRIMARY KEY (tenant_id, route_id, version, step_no),
    FOREIGN KEY (tenant_id, route_id, version) REFERENCES approval_route_versions (tenant_id, route_id, version),
    FOREIGN KEY (tenant_id, role_code) REFERENCES roles (tenant_id, code),
    CHECK (max_amount IS NULL OR max_amount >= min_amount)
);

-- A document sent for approval. The plan (approval_request_steps) is frozen from the version in force when it was sent.
CREATE TABLE approval_requests (
    tenant_id      uuid NOT NULL,
    id             uuid NOT NULL,
    document_type  text NOT NULL,
    document_id    uuid NOT NULL,
    document_ref   text NOT NULL CHECK (char_length(document_ref) BETWEEN 1 AND 120),
    unit_id        uuid NOT NULL REFERENCES org_units (id),
    amount         numeric(18, 2) NOT NULL CHECK (amount >= 0),
    requested_by   uuid NOT NULL,
    requested_at   timestamptz NOT NULL,
    route_id       uuid NOT NULL,
    route_version  integer NOT NULL,
    status         text NOT NULL CHECK (status IN ('pending', 'approved', 'rejected', 'cancelled')),
    decided_at     timestamptz NULL,
    PRIMARY KEY (tenant_id, id),
    FOREIGN KEY (tenant_id, document_type) REFERENCES workflow_document_types (tenant_id, code),
    FOREIGN KEY (tenant_id, route_id, route_version) REFERENCES approval_route_versions (tenant_id, route_id, version),
    CHECK ((status = 'pending') = (decided_at IS NULL))
);
-- One open request per document.
CREATE UNIQUE INDEX approval_requests_one_open ON approval_requests (tenant_id, document_type, document_id) WHERE status = 'pending';
CREATE INDEX approval_requests_by_requester ON approval_requests (tenant_id, requested_by, requested_at DESC);
CREATE INDEX approval_requests_pending ON approval_requests (tenant_id, unit_id) WHERE status = 'pending';

CREATE TABLE approval_request_steps (
    tenant_id   uuid NOT NULL,
    request_id  uuid NOT NULL,
    step_no     integer NOT NULL,
    name        text NOT NULL,
    role_code   text NOT NULL,
    min_amount  numeric(18, 2) NOT NULL,
    max_amount  numeric(18, 2) NULL,
    -- skipped: the amount is outside the step's range. waiting: not reached yet. pending: the step to decide now.
    -- not_reached: the request ended before it.
    status      text NOT NULL CHECK (status IN ('skipped', 'waiting', 'pending', 'approved', 'rejected', 'not_reached')),
    acted_by    uuid NULL,
    acted_at    timestamptz NULL,
    comment     text NOT NULL DEFAULT '' CHECK (char_length(comment) <= 1000),
    PRIMARY KEY (tenant_id, request_id, step_no),
    FOREIGN KEY (tenant_id, request_id) REFERENCES approval_requests (tenant_id, id),
    CHECK ((status IN ('approved', 'rejected')) = (acted_by IS NOT NULL AND acted_at IS NOT NULL))
);

-- The first document type: a general approval request, usable now (a memo, an advance, an exception) before the modules
-- that bring their own documents.
CREATE TABLE general_requests (
    tenant_id   uuid NOT NULL,
    id          uuid NOT NULL,
    unit_id     uuid NOT NULL REFERENCES org_units (id),
    subject     text NOT NULL CHECK (char_length(subject) BETWEEN 1 AND 120),
    details     text NOT NULL DEFAULT '' CHECK (char_length(details) <= 2000),
    amount      numeric(18, 2) NOT NULL CHECK (amount >= 0),
    created_by  uuid NOT NULL,
    created_at  timestamptz NOT NULL,
    PRIMARY KEY (tenant_id, id)
);

-- Nothing here is deleted; route versions, their steps and general requests never change.
CREATE TRIGGER workflow_document_types_no_delete BEFORE DELETE OR UPDATE ON workflow_document_types FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_routes_no_delete BEFORE DELETE ON approval_routes FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_route_versions_fixed BEFORE DELETE OR UPDATE ON approval_route_versions FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_route_steps_fixed BEFORE DELETE OR UPDATE ON approval_route_steps FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_requests_no_delete BEFORE DELETE ON approval_requests FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_request_steps_no_delete BEFORE DELETE ON approval_request_steps FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER general_requests_fixed BEFORE DELETE OR UPDATE ON general_requests FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER workflow_no_truncate_1 BEFORE TRUNCATE ON approval_requests FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
CREATE TRIGGER workflow_no_truncate_2 BEFORE TRUNCATE ON approval_request_steps FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

-- A request's identity and a decided step never change; status only moves forward.
CREATE FUNCTION approval_request_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id OR NEW.document_type <> OLD.document_type OR NEW.document_id <> OLD.document_id
       OR NEW.unit_id <> OLD.unit_id OR NEW.amount <> OLD.amount OR NEW.requested_by <> OLD.requested_by
       OR NEW.requested_at <> OLD.requested_at OR NEW.route_id <> OLD.route_id OR NEW.route_version <> OLD.route_version
       OR OLD.status <> 'pending' THEN
        RAISE EXCEPTION 'approval request % changes only its status, once, from pending', OLD.id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER approval_requests_guard BEFORE UPDATE ON approval_requests FOR EACH ROW EXECUTE FUNCTION approval_request_guard();

CREATE FUNCTION approval_step_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NEW.request_id <> OLD.request_id OR NEW.step_no <> OLD.step_no OR NEW.role_code <> OLD.role_code
       OR NEW.min_amount <> OLD.min_amount OR NEW.max_amount IS DISTINCT FROM OLD.max_amount OR NEW.name <> OLD.name
       OR OLD.status IN ('skipped', 'approved', 'rejected', 'not_reached') THEN
        RAISE EXCEPTION 'approval step %/% is frozen once decided', OLD.request_id, OLD.step_no USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER approval_request_steps_guard BEFORE UPDATE ON approval_request_steps FOR EACH ROW EXECUTE FUNCTION approval_step_guard();

-- Tenant isolation everywhere; records of a place also get the unit scope (the second wall, BR-ACC05).
DO $$
DECLARE t text;
BEGIN
    FOREACH t IN ARRAY ARRAY['workflow_document_types', 'approval_routes', 'approval_route_versions', 'approval_route_steps',
                             'approval_requests', 'approval_request_steps', 'general_requests'] LOOP
        EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY', t);
        EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY', t);
        EXECUTE format($p$CREATE POLICY tenant_isolation ON %I
            USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
            WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)$p$, t);
    END LOOP;
END
$$;

-- A request is seen by whoever sent it and by whoever decides or views requests over its unit.
CREATE POLICY unit_scope ON approval_requests AS RESTRICTIVE FOR ALL
    USING (requested_by = nullif(nullif(current_setting('app.user_id', true), ''), 'system')::uuid
           OR unit_visible('workflow.tasks.decide', unit_id) OR unit_visible('workflow.requests.view', unit_id))
    WITH CHECK (requested_by = nullif(nullif(current_setting('app.user_id', true), ''), 'system')::uuid
           OR unit_visible('workflow.tasks.decide', unit_id) OR unit_visible('workflow.requests.view', unit_id));

CREATE POLICY unit_scope ON general_requests AS RESTRICTIVE FOR ALL
    USING (created_by = nullif(nullif(current_setting('app.user_id', true), ''), 'system')::uuid
           OR unit_visible('workflow.tasks.decide', unit_id) OR unit_visible('workflow.requests.view', unit_id))
    WITH CHECK (unit_visible('workflow.requests.create', unit_id));

INSERT INTO workflow_document_types (tenant_id, code, name, module, created_at)
SELECT t.id, 'workflow.general_request', 'طلب اعتماد عام', 'workflow', now()
FROM platform.tenants t WHERE t.schema_name = current_schema();

INSERT INTO permissions (tenant_id, code, module, name, scope)
SELECT t.id, p.code, 'workflow', p.name, p.scope
FROM platform.tenants t
CROSS JOIN (VALUES
    ('workflow.routes.manage',   'تعريف مسارات الاعتماد وتعديلها',            'company'),
    ('workflow.requests.create', 'تقديم طلب اعتماد عام في الوحدة',            'unit'),
    ('workflow.requests.view',   'الاطلاع على طلبات الاعتماد في الوحدة',      'unit'),
    ('workflow.tasks.decide',    'اتخاذ قرار في خطوة اعتماد بالوحدة',          'unit')
) AS p (code, name, scope)
WHERE t.schema_name = current_schema();

INSERT INTO roles (tenant_id, code, name, description, is_system, created_at, created_by)
SELECT t.id, r.code, r.name, r.description, true, now(), 'system:migration'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('approver', 'معتمِد', 'يتخذ القرار في خطوات الاعتماد التي تسمّي هذا الدور، في الوحدة وما تحتها.'),
    ('requester', 'مقدّم طلبات', 'يقدّم طلبات الاعتماد العامة في الوحدة وما تحتها.'),
    ('workflow_administrator', 'مسؤول مسارات الاعتماد', 'يعرّف مسارات الاعتماد ونسخها. يُسند في المركز الرئيسي.')
) AS r (code, name, description)
WHERE t.schema_name = current_schema();

INSERT INTO role_permissions (tenant_id, role_code, permission)
SELECT r.tenant_id, r.code, p.code
FROM roles r JOIN permissions p ON p.tenant_id = r.tenant_id
WHERE (r.code = 'system_administrator' AND p.code LIKE 'workflow.%')
   OR (r.code = 'approver' AND p.code IN ('workflow.tasks.decide', 'workflow.requests.view'))
   OR (r.code = 'requester' AND p.code = 'workflow.requests.create')
   OR (r.code = 'workflow_administrator' AND p.code = 'workflow.routes.manage');
