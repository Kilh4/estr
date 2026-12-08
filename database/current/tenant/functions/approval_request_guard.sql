CREATE OR REPLACE FUNCTION tenant.approval_request_guard()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id OR NEW.document_type <> OLD.document_type OR NEW.document_id <> OLD.document_id
       OR NEW.unit_id <> OLD.unit_id OR NEW.amount <> OLD.amount OR NEW.currency <> OLD.currency OR NEW.requested_by <> OLD.requested_by
       OR NEW.requested_at <> OLD.requested_at OR NEW.route_id <> OLD.route_id OR NEW.route_version <> OLD.route_version
       OR OLD.status NOT IN ('pending', 'returned')
       OR (OLD.status = 'returned' AND NEW.status NOT IN ('pending', 'cancelled'))
       OR (OLD.status = 'pending' AND NEW.status = 'pending') THEN
        RAISE EXCEPTION 'approval request % moves pending to returned and back, or to its end once', OLD.id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$function$
