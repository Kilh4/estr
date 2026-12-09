-- Company structure (delivery plan phase 1, slice 9; target-architecture §17.2.1). BR-ORG01 … BR-ORG07.
-- Three axes, not one tree: legal (legal_entities), administrative (org_units), functional (org_functions on departments).
-- Runs with search_path = the tenant schema. Every table carries tenant_id and an RLS policy.

-- Who may change the structure until permissions arrive (slice 10): a system administrator.
ALTER TABLE users ADD COLUMN is_system_admin boolean NOT NULL DEFAULT false;

-- Legal axis: the entity that issues tax invoices and owns the books. BR-KSA-40: a VAT number is 15 digits, first and last 3.
-- BR-KSA-09/64: a VAT-registered seller needs a full national address (building and additional numbers are 4 digits).
CREATE TABLE legal_entities (
    id                 uuid PRIMARY KEY,
    tenant_id          uuid NOT NULL,
    code               text NOT NULL CHECK (code ~ '^[A-Z0-9][A-Z0-9-]{0,29}$'),
    name               text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 200),
    name_en            text NULL CHECK (char_length(name_en) BETWEEN 1 AND 200),
    vat_number         text NULL CHECK (vat_number ~ '^3[0-9]{13}3$'),
    cr_number          text NULL CHECK (cr_number ~ '^[0-9]{10}$'),
    street             text NULL CHECK (char_length(street) BETWEEN 1 AND 200),
    building_number    text NULL CHECK (building_number ~ '^[0-9]{4}$'),
    additional_number  text NULL CHECK (additional_number ~ '^[0-9]{4}$'),
    district           text NULL CHECK (char_length(district) BETWEEN 1 AND 100),
    city               text NULL CHECK (char_length(city) BETWEEN 1 AND 100),
    postal_code        text NULL CHECK (postal_code ~ '^[0-9]{5}$'),
    country            char(2) NOT NULL DEFAULT 'SA' CHECK (country = 'SA'),
    status             text NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'inactive')),
    created_at         timestamptz NOT NULL,
    created_by         text NOT NULL,
    UNIQUE (tenant_id, code),
    CHECK (vat_number IS NULL OR (street IS NOT NULL AND building_number IS NOT NULL AND additional_number IS NOT NULL
                                  AND district IS NOT NULL AND city IS NOT NULL AND postal_code IS NOT NULL))
);

-- Functional axis: what a department does. System functions are seeded; a tenant may add its own (slice 12, lookups).
CREATE TABLE org_functions (
    tenant_id  uuid NOT NULL,
    code       text NOT NULL CHECK (code ~ '^[a-z][a-z_]{1,39}$'),
    name       text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    is_system  boolean NOT NULL DEFAULT false,
    sort_order integer NOT NULL DEFAULT 0,
    PRIMARY KEY (tenant_id, code)
);
INSERT INTO org_functions (tenant_id, code, name, is_system, sort_order)
SELECT t.id, f.code, f.name, true, f.sort_order
FROM platform.tenants t
CROSS JOIN (VALUES
    ('procurement',            'المشتريات',               10),
    ('equipment_maintenance',  'المعدات والصيانة',        20),
    ('quantity_surveying',     'حصر الكميات والمستخلصات', 30),
    ('site_supervision_safety','الإشراف الميداني والسلامة', 40),
    ('human_resources',        'الموارد البشرية',          50),
    ('finance',                'المالية',                  60),
    ('administration',         'الشؤون الإدارية',          70)
) AS f (code, name, sort_order)
WHERE t.schema_name = current_schema();

-- Administrative axis: head office → (directorate) → project → department. One head office per tenant, the root.
-- legal_entity_id NULL means "inherit from the nearest ancestor that has one" (BR-ORG03).
CREATE TABLE org_units (
    id               uuid PRIMARY KEY,
    tenant_id        uuid NOT NULL,
    code             text NOT NULL CHECK (code ~ '^[A-Z0-9][A-Z0-9-]{0,29}$'),
    name             text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 200),
    kind             text NOT NULL CHECK (kind IN ('head_office', 'directorate', 'project', 'department')),
    parent_id        uuid NULL REFERENCES org_units (id),
    legal_entity_id  uuid NULL REFERENCES legal_entities (id),
    function_code    text NULL,
    status           text NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'closed')),
    created_at       timestamptz NOT NULL,
    created_by       text NOT NULL,
    closed_at        timestamptz NULL,
    UNIQUE (tenant_id, code),
    FOREIGN KEY (tenant_id, function_code) REFERENCES org_functions (tenant_id, code),
    CHECK ((kind = 'head_office') = (parent_id IS NULL)),
    CHECK ((kind = 'department') = (function_code IS NOT NULL)),
    CHECK ((status = 'closed') = (closed_at IS NOT NULL))
);
CREATE UNIQUE INDEX org_units_one_root ON org_units (tenant_id) WHERE parent_id IS NULL;
CREATE INDEX org_units_parent ON org_units (tenant_id, parent_id);

-- Closure table: one row for every (ancestor, descendant) pair, depth 0 for the unit itself. Kept by the module's store
-- in the same transaction as every insert and move; Estr.Migrator verify recomputes it from parent_id (BR-ORG05,
-- database/invariants/tenant/organization.sql).
CREATE TABLE org_unit_paths (
    tenant_id      uuid NOT NULL,
    ancestor_id    uuid NOT NULL REFERENCES org_units (id),
    descendant_id  uuid NOT NULL REFERENCES org_units (id),
    depth          integer NOT NULL CHECK (depth >= 0),
    PRIMARY KEY (tenant_id, ancestor_id, descendant_id)
);
CREATE INDEX org_unit_paths_descendant ON org_unit_paths (tenant_id, descendant_id, depth);

-- Every move, append only: the structure's history (adding a directorate later moves projects under it, BR-ORG04).
CREATE TABLE org_unit_moves (
    id             uuid PRIMARY KEY,
    tenant_id      uuid NOT NULL,
    unit_id        uuid NOT NULL REFERENCES org_units (id),
    from_parent_id uuid NOT NULL REFERENCES org_units (id),
    to_parent_id   uuid NOT NULL REFERENCES org_units (id),
    moved_at       timestamptz NOT NULL,
    moved_by       text NOT NULL
);
CREATE TRIGGER org_unit_moves_append_only BEFORE UPDATE OR DELETE ON org_unit_moves FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER org_unit_moves_no_truncate BEFORE TRUNCATE ON org_unit_moves FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

-- The root exists from the first day (code HQ). Its legal entity is set by the administrator.
INSERT INTO org_units (id, tenant_id, code, name, kind, created_at, created_by)
SELECT gen_random_uuid(), t.id, 'HQ', 'المركز الرئيسي', 'head_office', now(), 'system:migration'
FROM platform.tenants t WHERE t.schema_name = current_schema();
INSERT INTO org_unit_paths (tenant_id, ancestor_id, descendant_id, depth)
SELECT u.tenant_id, u.id, u.id, 0 FROM org_units u WHERE u.parent_id IS NULL;

ALTER TABLE legal_entities ENABLE ROW LEVEL SECURITY;
ALTER TABLE legal_entities FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON legal_entities
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE org_functions ENABLE ROW LEVEL SECURITY;
ALTER TABLE org_functions FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON org_functions
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE org_units ENABLE ROW LEVEL SECURITY;
ALTER TABLE org_units FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON org_units
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE org_unit_paths ENABLE ROW LEVEL SECURITY;
ALTER TABLE org_unit_paths FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON org_unit_paths
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE org_unit_moves ENABLE ROW LEVEL SECURITY;
ALTER TABLE org_unit_moves FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON org_unit_moves
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
