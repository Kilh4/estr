-- Lists (slice 12, docs/business-rules/lists.md). Each row is a finding: (subject, problem).

-- BR-LST01: a system list holds the product's items only.
SELECT 'list ' || i.list_code || ' item ' || i.code, 'a tenant item in a system list'
FROM choice_items i JOIN choice_lists l ON l.tenant_id = i.tenant_id AND l.code = i.list_code
WHERE l.level = 'system' AND i.origin = 'tenant'

UNION ALL
-- BR-LST05: where the program acts on the items, every tenant item says which product item it behaves like.
SELECT 'list ' || i.list_code || ' item ' || i.code, 'a tenant item without the product item it behaves like'
FROM choice_items i JOIN choice_lists l ON l.tenant_id = i.tenant_id AND l.code = i.list_code
WHERE l.behavior_required AND i.origin = 'tenant' AND i.behaves_like IS NULL

UNION ALL
-- BR-LST06: a list stays within its size.
SELECT 'list ' || l.code, 'holds ' || count(i.code) || ' items, more than its limit ' || l.max_items
FROM choice_lists l JOIN choice_items i ON i.tenant_id = l.tenant_id AND i.list_code = l.code
GROUP BY l.code, l.max_items
HAVING count(i.code) > l.max_items

UNION ALL
-- BR-LST07: two items in force at the same time never share a name.
SELECT 'list ' || a.list_code || ' items ' || a.code || ', ' || b.code, 'same name in force at the same time'
FROM choice_items a
JOIN choice_items b ON b.tenant_id = a.tenant_id AND b.list_code = a.list_code AND b.code > a.code
WHERE lower(regexp_replace(btrim(replace(a.name, 'ـ', '')), '\s+', ' ', 'g')) = lower(regexp_replace(btrim(replace(b.name, 'ـ', '')), '\s+', ' ', 'g'))
  AND a.valid_from < coalesce(b.valid_to, DATE '9999-12-31')
  AND b.valid_from < coalesce(a.valid_to, DATE '9999-12-31');
