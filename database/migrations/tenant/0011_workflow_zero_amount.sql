-- General requests with no monetary value can be approved in full. A partial approval remains strictly positive.
-- Both the original and the populated-tenant variant of 0010 converge here.
ALTER TABLE approval_request_steps DROP CONSTRAINT approval_request_steps_approved_amount_check;
ALTER TABLE approval_request_steps ADD CONSTRAINT approval_request_steps_approved_amount_check
    CHECK (approved_amount IS NULL OR approved_amount >= 0);

CREATE FUNCTION approval_step_zero_amount_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM approval_requests q
                   WHERE q.tenant_id = NEW.tenant_id AND q.id = NEW.request_id AND q.amount = 0) THEN
        RAISE EXCEPTION 'a zero approved amount requires a zero-valued request' USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE TRIGGER approval_step_zero_amount BEFORE INSERT OR UPDATE OF approved_amount ON approval_request_steps
    FOR EACH ROW WHEN (NEW.approved_amount = 0) EXECUTE FUNCTION approval_step_zero_amount_guard();
