CREATE OR REPLACE FUNCTION tenant.unit_visible(permission text, unit uuid)
 RETURNS boolean
 LANGUAGE sql
 STABLE
 SET search_path TO 'tenant', 'pg_temp'
AS $function$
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
$function$
