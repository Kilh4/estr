-- Access by job and by place (delivery plan phase 1, slice 10; docs/business-rules/access.md, BR-ACC01 … BR-ACC09).
-- A role is a job described as permissions. An assignment gives a user a role over an organization unit, and covers that
-- unit and everything under it (org_unit_paths, the closure table that Organization publishes for this purpose).

-- The permission catalog. Each module adds its own rows in its migrations; scope says where a grant may sit:
-- 'unit' anywhere in the tree, 'company' only at the head office.
CREATE TABLE permissions (
    tenant_id  uuid NOT NULL,
    code       text NOT NULL CHECK (code ~ '^[a-z]+(\.[a-z_]+){2}$'),
    module     text NOT NULL,
    name       text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 200),
    scope      text NOT NULL CHECK (scope IN ('unit', 'company')),
    PRIMARY KEY (tenant_id, code)
);

CREATE TABLE roles (
    tenant_id    uuid NOT NULL,
    code         text NOT NULL CHECK (code ~ '^[a-z][a-z0-9_]{1,49}$'),
    name         text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    description  text NOT NULL DEFAULT '' CHECK (char_length(description) <= 500),
    is_system    boolean NOT NULL DEFAULT false,
    created_at   timestamptz NOT NULL,
    created_by   text NOT NULL,
    PRIMARY KEY (tenant_id, code)
);

-- A role's permissions never change after it is created (BR-ACC08): to change a job, create a new role and reassign.
CREATE TABLE role_permissions (
    tenant_id   uuid NOT NULL,
    role_code   text NOT NULL,
    permission  text NOT NULL,
    PRIMARY KEY (tenant_id, role_code, permission),
    FOREIGN KEY (tenant_id, role_code) REFERENCES roles (tenant_id, code),
    FOREIGN KEY (tenant_id, permission) REFERENCES permissions (tenant_id, code)
);
CREATE TRIGGER role_permissions_append_only BEFORE UPDATE OR DELETE ON role_permissions FOR EACH ROW EXECUTE FUNCTION reject_change();

-- An assignment is never deleted: revoking stamps it, so "who could do what, when" stays answerable.
CREATE TABLE role_assignments (
    id          uuid PRIMARY KEY,
    tenant_id   uuid NOT NULL,
    user_id     uuid NOT NULL REFERENCES users (id),
    role_code   text NOT NULL,
    unit_id     uuid NOT NULL REFERENCES org_units (id),
    valid_from  timestamptz NOT NULL,
    valid_to    timestamptz NULL,
    granted_at  timestamptz NOT NULL,
    granted_by  text NOT NULL,
    revoked_at  timestamptz NULL,
    revoked_by  text NULL,
    FOREIGN KEY (tenant_id, role_code) REFERENCES roles (tenant_id, code),
    CHECK (valid_to IS NULL OR valid_to > valid_from),
    CHECK ((revoked_at IS NULL) = (revoked_by IS NULL))
);
-- One live grant of a role per user and unit is kept by the module under the tenant's access lock (an index cannot see
-- "not yet ended", which depends on the clock).
CREATE INDEX role_assignments_live ON role_assignments (tenant_id, user_id, role_code, unit_id) WHERE revoked_at IS NULL;
CREATE INDEX role_assignments_user ON role_assignments (tenant_id, user_id) WHERE revoked_at IS NULL;
CREATE INDEX role_assignments_unit ON role_assignments (tenant_id, unit_id) WHERE revoked_at IS NULL;

INSERT INTO permissions (tenant_id, code, module, name, scope)
SELECT t.id, p.code, p.module, p.name, p.scope
FROM platform.tenants t
CROSS JOIN (VALUES
    ('organization.structure.manage',    'organization', 'إنشاء الوحدات ونقلها وإغلاقها وربطها بكيان قانوني', 'unit'),
    ('organization.legal_entity.manage', 'organization', 'تسجيل الكيانات القانونية',                          'company'),
    ('access.grants.view',               'access',       'الاطلاع على من يملك أي دور في الوحدة',               'unit'),
    ('access.grants.manage',             'access',       'منح الأدوار وسحبها في الوحدة، في حدود ما تملكه',     'unit'),
    ('access.roles.manage',              'access',       'إنشاء أدوار جديدة من الصلاحيات',                     'company')
) AS p (code, module, name, scope)
WHERE t.schema_name = current_schema();

INSERT INTO roles (tenant_id, code, name, description, is_system, created_at, created_by)
SELECT t.id, r.code, r.name, r.description, true, now(), 'system:migration'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('system_administrator', 'مسؤول النظام',   'كل صلاحيات الإدارة على المنشأة. يُسند في المركز الرئيسي.'),
    ('access_manager',       'مسؤول الصلاحيات', 'يمنح الأدوار ويسحبها في وحدته وما تحتها، ولا يمنح أكثر مما يملك.'),
    ('structure_manager',    'مسؤول الهيكل',    'ينشئ الوحدات تحت وحدته وينقلها ويغلقها.')
) AS r (code, name, description)
WHERE t.schema_name = current_schema();

INSERT INTO role_permissions (tenant_id, role_code, permission)
SELECT r.tenant_id, r.code, p.code
FROM roles r JOIN permissions p ON p.tenant_id = r.tenant_id
WHERE r.code = 'system_administrator'
   OR (r.code = 'access_manager' AND p.code IN ('access.grants.view', 'access.grants.manage'))
   OR (r.code = 'structure_manager' AND p.code = 'organization.structure.manage');

-- The slice 9 stand-in becomes a real assignment at the head office, then goes.
INSERT INTO role_assignments (id, tenant_id, user_id, role_code, unit_id, valid_from, granted_at, granted_by)
SELECT gen_random_uuid(), u.tenant_id, u.id, 'system_administrator', hq.id, now(), now(), 'system:migration'
FROM users u JOIN org_units hq ON hq.tenant_id = u.tenant_id AND hq.parent_id IS NULL
WHERE u.is_system_admin;
ALTER TABLE users DROP COLUMN is_system_admin;

-- The second wall (target-architecture §11): a table that holds records of a place has a unit_id column and a RESTRICTIVE
-- policy named unit_scope that calls this function with its view permission. A row is visible only to a server process
-- ('system') or to a user holding the permission over the row's unit. No user set means nothing visible (fail closed).
-- `verify` reports any tenant table with a unit_id column and no unit_scope policy (database/invariants/tenant/access.sql).
CREATE FUNCTION unit_visible(permission text, unit uuid) RETURNS boolean
LANGUAGE sql STABLE
SET search_path FROM CURRENT
AS $$
    SELECT current_setting('app.user_id', true) = 'system'
        OR EXISTS (
            SELECT 1
            FROM role_assignments a
            JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code AND rp.permission = unit_visible.permission
            JOIN org_unit_paths p ON p.tenant_id = a.tenant_id AND p.ancestor_id = a.unit_id AND p.descendant_id = unit_visible.unit
            WHERE a.tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid
              AND a.user_id = nullif(nullif(current_setting('app.user_id', true), ''), 'system')::uuid
              AND a.revoked_at IS NULL
              AND a.valid_from <= now()
              AND (a.valid_to IS NULL OR a.valid_to > now()));
$$;

ALTER TABLE permissions ENABLE ROW LEVEL SECURITY;
ALTER TABLE permissions FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON permissions
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE roles ENABLE ROW LEVEL SECURITY;
ALTER TABLE roles FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON roles
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE role_permissions ENABLE ROW LEVEL SECURITY;
ALTER TABLE role_permissions FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON role_permissions
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE role_assignments ENABLE ROW LEVEL SECURITY;
ALTER TABLE role_assignments FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON role_assignments
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
