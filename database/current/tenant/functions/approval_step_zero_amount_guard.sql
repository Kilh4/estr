CREATE OR REPLACE FUNCTION tenant.approval_step_zero_amount_guard()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM approval_requests q
                   WHERE q.tenant_id = NEW.tenant_id AND q.id = NEW.request_id AND q.amount = 0) THEN
        RAISE EXCEPTION 'a zero approved amount requires a zero-valued request' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$function$
