-- Workflow amounts become Money (docs/business-rules/money.md BR-MNY01; estr-data-postgres: amount = numeric(19,4) plus a
-- char(3) currency; constitution 2). Until now every amount was numeric(18,2) with SAR implied and PostgreSQL rounded an
-- amount with a third decimal behind the application's back. After this migration the column holds what Money holds
-- (four decimals, fifteen integer digits), and the currency is written down, not assumed.
--
-- One currency per row: a route step's min and max are one currency, a request's amount and approved amount are one, and a
-- request step's range and approved amount are one. Existing rows are SAR (MASTER-PROMPT decision 13) and are backfilled by
-- the column default in this same migration; the default is then dropped, so a writer must say which currency it means.
--
-- The widening keeps every existing value exactly (123.45 becomes 123.4500). The rows are not updated, so the append-only
-- and frozen-row triggers do not fire; the table rewrite of ALTER COLUMN TYPE fires no row trigger either.

-- 0011's trigger names approved_amount in its UPDATE OF list and its WHEN clause, and PostgreSQL refuses to change the type
-- of a column a trigger definition mentions. It is dropped here and created again, unchanged, at the end.
DROP TRIGGER approval_step_zero_amount ON approval_request_steps;

ALTER TABLE approval_route_steps ADD COLUMN currency char(3) NOT NULL DEFAULT 'SAR' CHECK (currency ~ '^[A-Z]{3}$');
ALTER TABLE approval_route_steps ALTER COLUMN currency DROP DEFAULT;
ALTER TABLE approval_route_steps
    ALTER COLUMN min_amount TYPE numeric(19, 4),
    ALTER COLUMN max_amount TYPE numeric(19, 4);

ALTER TABLE approval_requests ADD COLUMN currency char(3) NOT NULL DEFAULT 'SAR' CHECK (currency ~ '^[A-Z]{3}$');
ALTER TABLE approval_requests ALTER COLUMN currency DROP DEFAULT;
ALTER TABLE approval_requests
    ALTER COLUMN amount TYPE numeric(19, 4),
    ALTER COLUMN approved_amount TYPE numeric(19, 4);

ALTER TABLE approval_request_steps ADD COLUMN currency char(3) NOT NULL DEFAULT 'SAR' CHECK (currency ~ '^[A-Z]{3}$');
ALTER TABLE approval_request_steps ALTER COLUMN currency DROP DEFAULT;
ALTER TABLE approval_request_steps
    ALTER COLUMN min_amount TYPE numeric(19, 4),
    ALTER COLUMN max_amount TYPE numeric(19, 4),
    ALTER COLUMN approved_amount TYPE numeric(19, 4);

ALTER TABLE general_requests ADD COLUMN currency char(3) NOT NULL DEFAULT 'SAR' CHECK (currency ~ '^[A-Z]{3}$');
ALTER TABLE general_requests ALTER COLUMN currency DROP DEFAULT;
ALTER TABLE general_requests ALTER COLUMN amount TYPE numeric(19, 4);

-- A request and a frozen step keep their currency for life, like they keep their amount (0008, 0010).
CREATE OR REPLACE FUNCTION approval_request_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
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
$$;

CREATE OR REPLACE FUNCTION approval_step_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NEW.request_id <> OLD.request_id OR NEW.step_no <> OLD.step_no OR NEW.role_code <> OLD.role_code
       OR NEW.min_amount <> OLD.min_amount OR NEW.max_amount IS DISTINCT FROM OLD.max_amount OR NEW.currency <> OLD.currency
       OR NEW.name <> OLD.name
       OR OLD.status IN ('skipped', 'approved', 'rejected', 'not_reached') THEN
        RAISE EXCEPTION 'approval step %/% is frozen once decided', OLD.request_id, OLD.step_no USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;

-- 0011's trigger, as it was.
CREATE TRIGGER approval_step_zero_amount BEFORE INSERT OR UPDATE OF approved_amount ON approval_request_steps
    FOR EACH ROW WHEN (NEW.approved_amount = 0) EXECUTE FUNCTION approval_step_zero_amount_guard();
