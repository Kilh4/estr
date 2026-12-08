CREATE OR REPLACE FUNCTION tenant.choice_item_identity()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF NEW.tenant_id <> OLD.tenant_id OR NEW.list_code <> OLD.list_code OR NEW.code <> OLD.code OR NEW.origin <> OLD.origin
       OR NEW.valid_from <> OLD.valid_from OR NEW.behaves_like IS DISTINCT FROM OLD.behaves_like
       OR NEW.created_at <> OLD.created_at OR NEW.created_by <> OLD.created_by THEN
        RAISE EXCEPTION 'choice item %.% keeps its code, origin, start date and behaviour', OLD.list_code, OLD.code
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$function$
