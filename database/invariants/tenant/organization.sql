-- Invariants of the company structure, checked by `Estr.Migrator verify` in every tenant schema (search_path = the schema).
-- Each row returned is a finding: (subject, problem). The rules are written again here, independently of the C# code.

-- BR-ORG05: the closure table is exactly what parent_id implies. The walk stops at depth 64 so a cycle cannot loop forever.
WITH RECURSIVE walk AS (
    SELECT id AS ancestor_id, id AS descendant_id, 0 AS depth FROM org_units
    UNION ALL
    SELECT w.ancestor_id, u.id, w.depth + 1 FROM walk w JOIN org_units u ON u.parent_id = w.descendant_id WHERE w.depth < 64
),
expected AS (SELECT ancestor_id, descendant_id, depth FROM walk),
actual AS (SELECT ancestor_id, descendant_id, depth FROM org_unit_paths)
SELECT 'org_unit_paths ' || m.descendant_id::text AS subject, 'missing path from ' || m.ancestor_id::text || ' at depth ' || m.depth AS problem
FROM (SELECT * FROM expected EXCEPT SELECT * FROM actual) m
UNION ALL
SELECT 'org_unit_paths ' || x.descendant_id::text, 'path not implied by parent_id, from ' || x.ancestor_id::text || ' at depth ' || x.depth
FROM (SELECT * FROM actual EXCEPT SELECT * FROM expected) x
UNION ALL
-- BR-ORG02: what may sit under what.
SELECT 'org_units ' || c.code, c.kind || ' under ' || p.kind
FROM org_units c JOIN org_units p ON p.id = c.parent_id
WHERE NOT ((c.kind = 'directorate' AND p.kind = 'head_office')
        OR (c.kind = 'project' AND p.kind IN ('head_office', 'directorate'))
        OR (c.kind = 'department' AND p.kind IN ('head_office', 'directorate', 'project')))
UNION ALL
-- BR-ORG06: nothing active under a closed unit.
SELECT 'org_units ' || c.code, 'active under closed ' || p.code
FROM org_units c JOIN org_units p ON p.id = c.parent_id
WHERE c.status = 'active' AND p.status = 'closed';
