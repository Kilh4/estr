-- Audit made answerable and anchored (delivery plan phase 1, slice 11; ADR-020; docs/business-rules/audit.md).

-- Hash version 2 also covers the session a line was written in (from which device and address). Older lines keep version 1.
ALTER TABLE audit_log ADD COLUMN hash_version smallint NOT NULL DEFAULT 1 CHECK (hash_version IN (1, 2));
ALTER TABLE audit_log ADD COLUMN session_id uuid NULL;
ALTER TABLE audit_log ADD CONSTRAINT audit_log_session_only_in_v2 CHECK (hash_version = 2 OR session_id IS NULL);
CREATE INDEX audit_log_actor ON audit_log (tenant_id, actor, occurred_at);
CREATE INDEX audit_log_on_behalf_of ON audit_log (tenant_id, on_behalf_of, occurred_at) WHERE on_behalf_of IS NOT NULL;
CREATE INDEX audit_log_entity ON audit_log (tenant_id, entity, entity_id, seq);
CREATE INDEX audit_log_time ON audit_log (tenant_id, occurred_at);

-- Every integrity check, whoever ran it (the daily worker or a person), with what it found. Never changed.
CREATE TABLE integrity_runs (
    id             uuid PRIMARY KEY,
    tenant_id      uuid NOT NULL,
    ran_at         timestamptz NOT NULL,
    ran_by         text NOT NULL,
    ok             boolean NOT NULL,
    lines_checked  bigint NOT NULL CHECK (lines_checked >= 0),
    head_seq       bigint NOT NULL CHECK (head_seq >= 0),
    anchoring      boolean NOT NULL,
    anchors_checked integer NOT NULL CHECK (anchors_checked >= 0),
    anchored_seq   bigint NULL,
    findings       jsonb NOT NULL,
    CHECK (ok = (jsonb_array_length(findings) = 0))
);
CREATE INDEX integrity_runs_recent ON integrity_runs (tenant_id, ran_at DESC);
CREATE TRIGGER integrity_runs_append_only BEFORE UPDATE OR DELETE ON integrity_runs FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER integrity_runs_no_truncate BEFORE TRUNCATE ON integrity_runs FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

ALTER TABLE integrity_runs ENABLE ROW LEVEL SECURITY;
ALTER TABLE integrity_runs FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON integrity_runs
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

INSERT INTO permissions (tenant_id, code, module, name, scope)
SELECT t.id, p.code, 'audit', p.name, 'company'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('audit.log.view',         'الاطلاع على سجل التدقيق للمنشأة كلها'),
    ('audit.integrity.verify', 'فحص سلامة سجل التدقيق ومراجعة نتائج الفحوص')
) AS p (code, name)
WHERE t.schema_name = current_schema();

INSERT INTO roles (tenant_id, code, name, description, is_system, created_at, created_by)
SELECT t.id, 'auditor', 'مراجع', 'يقرأ سجل التدقيق ويفحص سلامته ويرى من يملك أي دور، ولا يغيّر شيئًا. يُسند في المركز الرئيسي.', true, now(), 'system:migration'
FROM platform.tenants t WHERE t.schema_name = current_schema();

-- System roles grow with the product (BR-ACC08: rows are only ever added).
INSERT INTO role_permissions (tenant_id, role_code, permission)
SELECT r.tenant_id, r.code, p.code
FROM roles r JOIN permissions p ON p.tenant_id = r.tenant_id
WHERE (r.code = 'system_administrator' AND p.code IN ('audit.log.view', 'audit.integrity.verify'))
   OR (r.code = 'auditor' AND p.code IN ('audit.log.view', 'audit.integrity.verify', 'access.grants.view'));
