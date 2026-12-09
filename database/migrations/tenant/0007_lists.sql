-- Choice lists at three levels (delivery plan phase 1, slice 12; target-architecture §17.2.3; docs/business-rules/lists.md).
-- What a user adds never breaks the system:
--   * the product's codes and the tenant's codes live in separate namespaces (tenant codes start with "x_"), so a product
--     upgrade that adds a list or an item can never collide with what a tenant added (BR-LST02);
--   * nothing is deleted and no code changes: an item ends on a date, and records that used it keep reading it (BR-LST04);
--   * the product's items never change through the application, so code that acts on them keeps its meaning (BR-LST03);
--   * a tenant item in a list whose items drive behaviour names the product item it behaves like (BR-LST05).

CREATE TABLE choice_lists (
    tenant_id          uuid NOT NULL,
    code               text NOT NULL CHECK (code ~ '^(x_)?[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)?$' AND char_length(code) <= 60),
    name               text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    description        text NOT NULL DEFAULT '' CHECK (char_length(description) <= 500),
    -- system: the product's items only, the program acts on them. extensible: the product's items plus the tenant's.
    -- user: a list the tenant made for itself.
    level              text NOT NULL CHECK (level IN ('system', 'extensible', 'user')),
    module             text NOT NULL CHECK (module ~ '^[a-z]+$'),
    origin             text NOT NULL CHECK (origin IN ('product', 'tenant')),
    behavior_required  boolean NOT NULL DEFAULT false,
    max_items          integer NOT NULL DEFAULT 200 CHECK (max_items BETWEEN 1 AND 1000),
    created_at         timestamptz NOT NULL,
    created_by         text NOT NULL,
    PRIMARY KEY (tenant_id, code),
    CHECK ((origin = 'tenant') = (code LIKE 'x\_%')),
    CHECK ((origin = 'tenant') = (level = 'user')),
    CHECK (level = 'extensible' OR NOT behavior_required)
);

CREATE TABLE choice_items (
    tenant_id     uuid NOT NULL,
    list_code     text NOT NULL,
    code          text NOT NULL CHECK (code ~ '^(x_)?[a-z0-9][a-z0-9_]*$' AND char_length(code) <= 40),
    name          text NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    description   text NOT NULL DEFAULT '' CHECK (char_length(description) <= 500),
    sort_order    integer NOT NULL DEFAULT 0 CHECK (sort_order BETWEEN 0 AND 1000000),
    origin        text NOT NULL CHECK (origin IN ('product', 'tenant')),
    behaves_like  text NULL,
    -- In force from valid_from up to, not including, valid_to (business dates, Saudi time).
    valid_from    date NOT NULL,
    valid_to      date NULL,
    created_at    timestamptz NOT NULL,
    created_by    text NOT NULL,
    changed_at    timestamptz NULL,
    changed_by    text NULL,
    PRIMARY KEY (tenant_id, list_code, code),
    FOREIGN KEY (tenant_id, list_code) REFERENCES choice_lists (tenant_id, code),
    FOREIGN KEY (tenant_id, list_code, behaves_like) REFERENCES choice_items (tenant_id, list_code, code),
    CHECK ((origin = 'tenant') = (code LIKE 'x\_%')),
    CHECK (behaves_like IS NULL OR (origin = 'tenant' AND behaves_like NOT LIKE 'x\_%')),
    CHECK (valid_to IS NULL OR valid_to > valid_from),
    CHECK ((changed_at IS NULL) = (changed_by IS NULL))
);
CREATE INDEX choice_items_by_list ON choice_items (tenant_id, list_code, sort_order, code);

-- Nothing is deleted (BR-LST04).
CREATE TRIGGER choice_lists_no_delete BEFORE DELETE ON choice_lists FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER choice_lists_no_truncate BEFORE TRUNCATE ON choice_lists FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
CREATE TRIGGER choice_items_no_delete BEFORE DELETE ON choice_items FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER choice_items_no_truncate BEFORE TRUNCATE ON choice_items FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

-- The second wall for BR-LST02 … BR-LST04: an item keeps its identity, and the product's lists and items are written only
-- by a product migration (which acts as 'system'), whatever the application sends. Were the application able to insert a
-- "product" item, a later product migration adding the same code would fail on the tenant's database.
CREATE FUNCTION choice_product_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF (NEW.origin = 'product' OR (TG_OP = 'UPDATE' AND OLD.origin = 'product'))
       AND current_setting('app.user_id', true) IS DISTINCT FROM 'system' THEN
        RAISE EXCEPTION '% % belongs to the product and is written only by a product migration', TG_TABLE_NAME, NEW.code
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER choice_lists_product_guard BEFORE INSERT OR UPDATE ON choice_lists FOR EACH ROW EXECUTE FUNCTION choice_product_guard();
CREATE TRIGGER choice_items_product_guard BEFORE INSERT OR UPDATE ON choice_items FOR EACH ROW EXECUTE FUNCTION choice_product_guard();

CREATE FUNCTION choice_item_identity() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.list_code <> OLD.list_code OR NEW.code <> OLD.code OR NEW.origin <> OLD.origin
       OR NEW.valid_from <> OLD.valid_from OR NEW.behaves_like IS DISTINCT FROM OLD.behaves_like
       OR NEW.created_at <> OLD.created_at OR NEW.created_by <> OLD.created_by THEN
        RAISE EXCEPTION 'choice item %.% keeps its code, origin, start date and behaviour', OLD.list_code, OLD.code
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER choice_items_identity BEFORE UPDATE ON choice_items FOR EACH ROW EXECUTE FUNCTION choice_item_identity();

ALTER TABLE choice_lists ENABLE ROW LEVEL SECURITY;
ALTER TABLE choice_lists FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON choice_lists
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE choice_items ENABLE ROW LEVEL SECURITY;
ALTER TABLE choice_items FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON choice_items
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

-- The first product lists, from the requirements (requirements-v2 §12, §12-ب; target-architecture §18.5). They belong to
-- modules not built yet, which will read them through the Lists contract.
INSERT INTO choice_lists (tenant_id, code, name, description, level, module, origin, behavior_required, created_at, created_by)
SELECT t.id, l.code, l.name, l.description, l.level, l.module, 'product', l.behavior_required, now(), 'system:migration'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('fleet.fuel_policy', 'سياسة وقود السيارة', 'من يتحمل وقود سيارة الشركة. يحسب البرنامج البدل والخصم بحسبها، فلا تُضاف لها عناصر.', 'system', 'fleet', false),
    ('contracts.cancellation_reason', 'سبب إلغاء أمر الشراء أو العقد', 'تضيف المنشأة أسبابها، وكل سبب يُعامَل مثل سبب من أسباب البرنامج في التسوية والمطالبة.', 'extensible', 'contracts', true),
    ('site.constraint_type', 'نوع قيد النشاط', 'ما يمنع نشاطًا من دخول الخطة الأسبوعية. تضيف المنشأة ما يخصها.', 'extensible', 'site', false)
) AS l (code, name, description, level, module, behavior_required)
WHERE t.schema_name = current_schema();

INSERT INTO choice_items (tenant_id, list_code, code, name, sort_order, origin, valid_from, created_at, created_by)
SELECT t.id, i.list_code, i.code, i.name, i.sort_order, 'product', DATE '2000-01-01', now(), 'system:migration'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('fleet.fuel_policy', 'company',   'على الشركة بالكامل',    10),
    ('fleet.fuel_policy', 'allowance', 'بدل وقود ثابت للموظف',  20),
    ('fleet.fuel_policy', 'employee',  'على الموظف',            30),
    ('contracts.cancellation_reason', 'client_decision', 'قرار العميل',  10),
    ('contracts.cancellation_reason', 'funding',         'تعثر تمويل',   20),
    ('contracts.cancellation_reason', 'scope_change',    'تغيير نطاق',   30),
    ('contracts.cancellation_reason', 'dispute',         'خلاف',          40),
    ('contracts.cancellation_reason', 'force_majeure',   'قوة قاهرة',     50),
    ('site.constraint_type', 'drawings',    'مخططات أو استفسارات فنية', 10),
    ('site.constraint_type', 'materials',   'مواد',                      20),
    ('site.constraint_type', 'equipment',   'معدات',                     30),
    ('site.constraint_type', 'labour',      'عمالة',                     40),
    ('site.constraint_type', 'access',      'مكان أو وصول',              50),
    ('site.constraint_type', 'predecessor', 'نشاط سابق',                 60),
    ('site.constraint_type', 'permits',     'تصاريح',                    70)
) AS i (list_code, code, name, sort_order)
WHERE t.schema_name = current_schema();

INSERT INTO permissions (tenant_id, code, module, name, scope)
SELECT t.id, p.code, 'lists', p.name, 'company'
FROM platform.tenants t
CROSS JOIN (VALUES
    ('lists.items.manage',       'إضافة عناصر القوائم وتعديلها وإنهاؤها'),
    ('lists.definitions.manage', 'إنشاء قوائم خاصة بالمنشأة')
) AS p (code, name)
WHERE t.schema_name = current_schema();

INSERT INTO roles (tenant_id, code, name, description, is_system, created_at, created_by)
SELECT t.id, 'reference_data_manager', 'مسؤول البيانات المرجعية', 'يضيف عناصر القوائم ويعدّلها وينهيها، وينشئ قوائم المنشأة. يُسند في المركز الرئيسي.', true, now(), 'system:migration'
FROM platform.tenants t WHERE t.schema_name = current_schema();

-- System roles grow with the product (BR-ACC08: rows are only ever added).
INSERT INTO role_permissions (tenant_id, role_code, permission)
SELECT r.tenant_id, r.code, p.code
FROM roles r JOIN permissions p ON p.tenant_id = r.tenant_id
WHERE r.code IN ('system_administrator', 'reference_data_manager') AND p.code IN ('lists.items.manage', 'lists.definitions.manage');
