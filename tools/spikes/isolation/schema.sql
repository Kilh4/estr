-- Isolation spike (phase 0, delivery-plan §3 item 6): write skew on a budget line.
-- Throwaway schema, not a migration. Money is numeric(19,4) (target-architecture §7).
DROP SCHEMA IF EXISTS spike_isolation CASCADE;
CREATE SCHEMA spike_isolation;
SET search_path = spike_isolation;

CREATE TABLE budget_line (
    id         text PRIMARY KEY,
    amount     numeric(19,4) NOT NULL CHECK (amount >= 0)
);

CREATE TABLE commitment (
    id         bigserial PRIMARY KEY,
    budget_id  text NOT NULL REFERENCES budget_line(id),
    amount     numeric(19,4) NOT NULL CHECK (amount > 0),
    created_by text NOT NULL
);

-- Check-then-insert, the shape of "commit a PO line against its budget".
-- lock_row = true takes the budget row FOR UPDATE first (the "locked commitment row" of AGENTS.md).
CREATE FUNCTION commit_budget(p_budget text, p_amount numeric, p_actor text, lock_row boolean)
RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    v_limit numeric(19,4);
    v_used  numeric(19,4);
BEGIN
    IF lock_row THEN
        SELECT amount INTO v_limit FROM budget_line WHERE id = p_budget FOR UPDATE;
    ELSE
        SELECT amount INTO v_limit FROM budget_line WHERE id = p_budget;
    END IF;
    SELECT coalesce(sum(amount), 0) INTO v_used FROM commitment WHERE budget_id = p_budget;
    PERFORM pg_sleep(1.0);  -- widen the race window so both transactions read before either writes
    IF v_used + p_amount > v_limit THEN
        RAISE EXCEPTION 'budget exceeded: used % + % > %', v_used, p_amount, v_limit USING ERRCODE = 'P0001';
    END IF;
    INSERT INTO commitment(budget_id, amount, created_by) VALUES (p_budget, p_amount, p_actor);
END $$;
