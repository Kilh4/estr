-- Workflow amounts are refused, never rounded, by the database too (docs/business-rules/money.md BR-MNY01 and BR-MNY05;
-- constitution 2; estr-data-postgres: "the database is the last line of defence"). Three walls, all validated at once on
-- the existing rows (every workflow amount so far was written at two decimals in SAR):
--
-- 1. money_amount. A numeric(19,4) column cannot refuse a fifth decimal: PostgreSQL rounds the value to the column's scale
--    while it builds the row, before any CHECK or trigger sees it, so 1.00001 would be stored as 1.0000 in silence. The
--    amount columns therefore become the domain money_amount over plain numeric, whose checks refuse what numeric(19,4)
--    would have rounded or overflowed: at most 4 decimals, at most 15 integer digits (exactly Money.MaxMagnitude), and no
--    NaN or infinity (numeric(19,4) accepted 'NaN'). Same values, same limits as Money; refusal instead of rounding.
--
-- 2. The scale of the row's currency. currency_scale(code) is the minor units of a currency the system works in (SAR: 2,
--    MASTER-PROMPT decision 13) and NULL for any other code, so amount_at_currency_scale(amount, currency) is false for an
--    unknown currency and true for a NULL amount (nullable columns stay nullable). Every workflow amount column carries it.
--    Adding a currency later is a new migration that replaces currency_scale; rows are only ever added to what it accepts,
--    so no existing row can become invalid by it.
--
-- 3. A request step is in its request's currency: a foreign key on (tenant_id, request_id, currency) to the request's
--    (tenant_id, id, currency). The verify invariant of the same rule (database/invariants/tenant/workflow.sql) stays as the
--    second wall.
--
-- The column change rewrites the tables (no row trigger fires on a rewrite) and keeps every stored value exactly.

-- 0011's trigger names approved_amount, and PostgreSQL refuses to change the type of a column a trigger mentions; it is
-- dropped here and created again, unchanged, at the end (as 0012 did).
DROP TRIGGER approval_step_zero_amount ON approval_request_steps;

CREATE DOMAIN money_amount AS numeric
    CONSTRAINT money_amount_range CHECK (VALUE BETWEEN -999999999999999.9999 AND 999999999999999.9999)
    CONSTRAINT money_amount_scale CHECK (VALUE = round(VALUE, 4));

CREATE FUNCTION currency_scale(code char(3)) RETURNS integer
    LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
    RETURN CASE code WHEN 'SAR' THEN 2 END;

CREATE FUNCTION amount_at_currency_scale(amount numeric, currency char(3)) RETURNS boolean
    LANGUAGE sql IMMUTABLE PARALLEL SAFE
    RETURN amount IS NULL OR coalesce(amount = round(amount, currency_scale(currency)), false);

ALTER TABLE approval_route_steps
    ALTER COLUMN min_amount TYPE money_amount,
    ALTER COLUMN max_amount TYPE money_amount,
    ADD CONSTRAINT approval_route_steps_min_amount_scale CHECK (amount_at_currency_scale(min_amount, currency)),
    ADD CONSTRAINT approval_route_steps_max_amount_scale CHECK (amount_at_currency_scale(max_amount, currency));

ALTER TABLE approval_requests
    ALTER COLUMN amount TYPE money_amount,
    ALTER COLUMN approved_amount TYPE money_amount,
    ADD CONSTRAINT approval_requests_amount_scale CHECK (amount_at_currency_scale(amount, currency)),
    ADD CONSTRAINT approval_requests_approved_amount_scale CHECK (amount_at_currency_scale(approved_amount, currency)),
    ADD CONSTRAINT approval_requests_id_currency UNIQUE (tenant_id, id, currency);

ALTER TABLE approval_request_steps
    ALTER COLUMN min_amount TYPE money_amount,
    ALTER COLUMN max_amount TYPE money_amount,
    ALTER COLUMN approved_amount TYPE money_amount,
    ADD CONSTRAINT approval_request_steps_min_amount_scale CHECK (amount_at_currency_scale(min_amount, currency)),
    ADD CONSTRAINT approval_request_steps_max_amount_scale CHECK (amount_at_currency_scale(max_amount, currency)),
    ADD CONSTRAINT approval_request_steps_approved_amount_scale CHECK (amount_at_currency_scale(approved_amount, currency)),
    ADD CONSTRAINT approval_request_steps_request_currency
        FOREIGN KEY (tenant_id, request_id, currency) REFERENCES approval_requests (tenant_id, id, currency);

ALTER TABLE general_requests
    ALTER COLUMN amount TYPE money_amount,
    ADD CONSTRAINT general_requests_amount_scale CHECK (amount_at_currency_scale(amount, currency));

-- 0011's trigger, as it was.
CREATE TRIGGER approval_step_zero_amount BEFORE INSERT OR UPDATE OF approved_amount ON approval_request_steps
    FOR EACH ROW WHEN (NEW.approved_amount = 0) EXECUTE FUNCTION approval_step_zero_amount_guard();
