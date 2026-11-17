-- Invariants of access, checked by `Estr.Migrator verify` in every tenant schema (search_path = the schema).
-- Each row is a finding: (subject, problem).

-- The second wall: every table that holds records of a place (a unit_id column) has a restrictive unit_scope policy.
-- Exempt, by design: role_assignments (access itself: who holds what where) and org_unit_moves (the structure's history,
-- readable by every signed-in user like the tree). A new exemption is added here with its reason, never silently.
SELECT 'table ' || c.relname AS subject, 'has unit_id but no restrictive unit_scope policy' AS problem
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = current_schema()
JOIN pg_attribute a ON a.attrelid = c.oid AND a.attname = 'unit_id' AND NOT a.attisdropped
WHERE c.relkind IN ('r', 'p')
  AND c.relname NOT IN ('role_assignments', 'org_unit_moves')
  -- The policy must be restrictive, cover every command, and actually call unit_visible: a unit_scope USING (true) would
  -- pass a name-only check (review finding 15).
  AND NOT EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'unit_scope' AND NOT p.polpermissive
                  AND p.polcmd = '*' AND pg_get_expr(p.polqual, p.polrelid) LIKE '%unit_visible(%')
UNION ALL
-- BR-ACC07: the company always keeps someone who can manage it, permanently (a temporary grant ends by itself).
SELECT 'tenant', 'no permanent system_administrator at the head office'
WHERE NOT EXISTS (
    SELECT 1 FROM role_assignments a JOIN org_units hq ON hq.id = a.unit_id AND hq.parent_id IS NULL
    WHERE a.role_code = 'system_administrator' AND a.revoked_at IS NULL AND a.valid_to IS NULL)
UNION ALL
-- BR-ACC04: a role that carries a company-wide permission sits only at the head office.
SELECT 'role_assignments ' || a.id::text, 'role ' || a.role_code || ' carries company permission ' || rp.permission || ' below the head office'
FROM role_assignments a
JOIN org_units u ON u.id = a.unit_id AND u.parent_id IS NOT NULL
JOIN role_permissions rp ON rp.tenant_id = a.tenant_id AND rp.role_code = a.role_code
JOIN permissions p ON p.tenant_id = rp.tenant_id AND p.code = rp.permission AND p.scope = 'company'
WHERE a.revoked_at IS NULL;
