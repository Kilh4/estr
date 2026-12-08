CREATE OR REPLACE FUNCTION tenant.exception_item_guard()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF OLD.status <> 'open' OR NEW.id <> OLD.id OR NEW.kind <> OLD.kind OR NEW.subject_id <> OLD.subject_id
       OR NEW.step_no IS DISTINCT FROM OLD.step_no OR NEW.raised_at <> OLD.raised_at OR NEW.title <> OLD.title THEN
        RAISE EXCEPTION 'exception item % is closed once, and keeps its cause', OLD.id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$function$
