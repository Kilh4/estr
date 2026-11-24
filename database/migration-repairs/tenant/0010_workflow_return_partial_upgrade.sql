-- The approval engine, batch 3 (slice 15; target-architecture §5 "returned approval cycle" and "partial approval";
-- requirements-v2 §13.2): a decider returns a request to its requester with a reason, the requester answers in writing and
-- it comes back to the same step; a decider may approve part of the amount. Nothing is deleted.

-- Statuses: returned waits for the requester; partially_approved ends with less than was asked.
DO $$
DECLARE c record;
BEGIN
    FOR c IN SELECT conname FROM pg_constraint
             WHERE conrelid = 'approval_requests'::regclass AND contype = 'c' AND pg_get_constraintdef(oid) LIKE '%status%' LOOP
        EXECUTE format('ALTER TABLE approval_requests DROP CONSTRAINT %I', c.conname);
    END LOOP;
END
$$;

ALTER TABLE approval_requests ADD COLUMN approved_amount numeric(18, 2) NULL;
-- The exclusive table lock from ALTER TABLE lasts to commit. Only suspend the guard that freezes these historical rows.
ALTER TABLE approval_requests DISABLE TRIGGER approval_requests_guard;
UPDATE approval_requests SET approved_amount = amount WHERE status = 'approved';
ALTER TABLE approval_requests ENABLE TRIGGER approval_requests_guard;

ALTER TABLE approval_requests
    ADD CONSTRAINT approval_requests_status_known
        CHECK (status IN ('pending', 'returned', 'approved', 'partially_approved', 'rejected', 'cancelled')),
    ADD CONSTRAINT approval_requests_open_has_no_decision
        CHECK ((status IN ('pending', 'returned')) = (decided_at IS NULL)),
    ADD CONSTRAINT approval_requests_approved_amount
        CHECK ((status IN ('approved', 'partially_approved')) = (approved_amount IS NOT NULL)
               AND (approved_amount IS NULL OR approved_amount <= amount)
               AND (status <> 'partially_approved' OR (approved_amount > 0 AND approved_amount < amount))
               AND (status <> 'approved' OR approved_amount = amount));

DROP INDEX approval_requests_one_open;
CREATE UNIQUE INDEX approval_requests_one_open ON approval_requests (tenant_id, document_type, document_id) WHERE status IN ('pending', 'returned');

-- What a step approved: the whole amount so far, or less (a partial approval).
ALTER TABLE approval_request_steps ADD COLUMN approved_amount numeric(18, 2) NULL CHECK (approved_amount IS NULL OR approved_amount >= 0);
ALTER TABLE approval_request_steps DISABLE TRIGGER approval_request_steps_guard;
UPDATE approval_request_steps s SET approved_amount = q.amount
FROM approval_requests q WHERE q.tenant_id = s.tenant_id AND q.id = s.request_id AND s.status = 'approved';
ALTER TABLE approval_request_steps ENABLE TRIGGER approval_request_steps_guard;
ALTER TABLE approval_request_steps ADD CONSTRAINT approval_request_steps_approved_amount CHECK ((status = 'approved') = (approved_amount IS NOT NULL));

-- The conversation of a request: each return and each response, in order. Append-only.
CREATE TABLE approval_request_notes (
    tenant_id   uuid NOT NULL,
    request_id  uuid NOT NULL,
    seq         integer NOT NULL CHECK (seq >= 1),
    step_no     integer NOT NULL,
    kind        text NOT NULL CHECK (kind IN ('return', 'response')),
    actor       uuid NOT NULL,
    at          timestamptz NOT NULL,
    text        text NOT NULL CHECK (char_length(text) BETWEEN 1 AND 1000),
    PRIMARY KEY (tenant_id, request_id, seq),
    FOREIGN KEY (tenant_id, request_id) REFERENCES approval_requests (tenant_id, id)
);
CREATE TRIGGER approval_request_notes_fixed BEFORE UPDATE OR DELETE ON approval_request_notes FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER approval_request_notes_no_truncate BEFORE TRUNCATE ON approval_request_notes FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
ALTER TABLE approval_request_notes ENABLE ROW LEVEL SECURITY;
ALTER TABLE approval_request_notes FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON approval_request_notes
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

-- The request's status moves: pending ⇄ returned, and from either to its end, once. Its identity never changes.
CREATE OR REPLACE FUNCTION approval_request_guard() RETURNS trigger
LANGUAGE plpgsql
SET search_path FROM CURRENT
AS $$
BEGIN
    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id OR NEW.document_type <> OLD.document_type OR NEW.document_id <> OLD.document_id
       OR NEW.unit_id <> OLD.unit_id OR NEW.amount <> OLD.amount OR NEW.requested_by <> OLD.requested_by
       OR NEW.requested_at <> OLD.requested_at OR NEW.route_id <> OLD.route_id OR NEW.route_version <> OLD.route_version
       OR OLD.status NOT IN ('pending', 'returned')
       OR (OLD.status = 'returned' AND NEW.status NOT IN ('pending', 'cancelled'))
       OR (OLD.status = 'pending' AND NEW.status = 'pending') THEN
        RAISE EXCEPTION 'approval request % moves pending to returned and back, or to its end once', OLD.id USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
