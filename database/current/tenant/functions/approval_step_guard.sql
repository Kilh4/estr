CREATE OR REPLACE FUNCTION tenant.approval_step_guard()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF NEW.request_id <> OLD.request_id OR NEW.step_no <> OLD.step_no OR NEW.role_code <> OLD.role_code
       OR NEW.min_amount <> OLD.min_amount OR NEW.max_amount IS DISTINCT FROM OLD.max_amount OR NEW.currency <> OLD.currency
       OR NEW.name <> OLD.name
       OR OLD.status IN ('skipped', 'approved', 'rejected', 'not_reached') THEN
        RAISE EXCEPTION 'approval step %/% is frozen once decided', OLD.request_id, OLD.step_no USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$function$
