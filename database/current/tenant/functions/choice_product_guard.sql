CREATE OR REPLACE FUNCTION tenant.choice_product_guard()
 RETURNS trigger
 LANGUAGE plpgsql
 SET search_path TO 'tenant'
AS $function$
BEGIN
    IF (NEW.origin = 'product' OR (TG_OP = 'UPDATE' AND OLD.origin = 'product'))
       AND current_setting('app.user_id', true) IS DISTINCT FROM 'system' THEN
        RAISE EXCEPTION '% % belongs to the product and is written only by a product migration', TG_TABLE_NAME, NEW.code
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END;
$function$
