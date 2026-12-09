-- Walking skeleton for one tenant schema (delivery-plan phase 0, slice 2).
-- Runs with search_path = the tenant schema. Every table carries tenant_id and an RLS policy (constitution 15):
-- the schema is the first isolation layer, the policy the second.

-- A trivial command that crosses every layer: ping.create.
CREATE TABLE ping (
    id          uuid PRIMARY KEY,
    tenant_id   uuid NOT NULL,
    message     text NOT NULL CHECK (char_length(message) BETWEEN 1 AND 200),
    created_by  text NOT NULL,
    created_at  timestamptz NOT NULL
);

-- Transactional outbox: the only road to an external effect (constitution 14).
CREATE TABLE outbox (
    id                uuid PRIMARY KEY,
    tenant_id         uuid NOT NULL,
    event_type        text NOT NULL,
    schema_version    integer NOT NULL CHECK (schema_version > 0),
    deduplication_key text NOT NULL,
    payload           jsonb NOT NULL,
    occurred_at       timestamptz NOT NULL,
    dispatched_at     timestamptz NULL,
    attempts          integer NOT NULL DEFAULT 0 CHECK (attempts >= 0),
    last_error        text NULL,
    UNIQUE (tenant_id, deduplication_key)
);
CREATE INDEX outbox_pending ON outbox (occurred_at) WHERE dispatched_at IS NULL;

-- Idempotency: the same key with the same body returns the first answer (constitution 4).
CREATE TABLE idempotency_keys (
    tenant_id    uuid NOT NULL,
    key          text NOT NULL CHECK (char_length(key) BETWEEN 8 AND 200),
    operation    text NOT NULL,
    fingerprint  char(64) NOT NULL,
    status_code  integer NOT NULL,
    response     text NOT NULL,
    created_at   timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (tenant_id, key)
);

-- Hash-chained audit trail, append only (constitution 15).
CREATE TABLE audit_log (
    tenant_id      uuid NOT NULL,
    seq            bigint NOT NULL CHECK (seq > 0),
    occurred_at    timestamptz NOT NULL,
    actor          text NOT NULL,
    on_behalf_of   text NULL,
    correlation_id text NOT NULL,
    action         text NOT NULL,
    entity         text NOT NULL,
    entity_id      text NOT NULL,
    data           text NOT NULL,
    prev_hash      char(64) NOT NULL,
    hash           char(64) NOT NULL,
    PRIMARY KEY (tenant_id, seq)
);

-- One row per tenant, locked FOR UPDATE to serialise chain appends.
CREATE TABLE audit_chain_head (
    tenant_id  uuid PRIMARY KEY,
    last_seq   bigint NOT NULL CHECK (last_seq >= 0),
    last_hash  char(64) NOT NULL
);

CREATE FUNCTION reject_change() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'append-only table %: % is not allowed', TG_TABLE_NAME, TG_OP USING ERRCODE = 'P0001';
END
$$;
CREATE TRIGGER audit_log_append_only BEFORE UPDATE OR DELETE ON audit_log FOR EACH ROW EXECUTE FUNCTION reject_change();
CREATE TRIGGER audit_log_no_truncate BEFORE TRUNCATE ON audit_log FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
CREATE TRIGGER ping_append_only BEFORE UPDATE OR DELETE ON ping FOR EACH ROW EXECUTE FUNCTION reject_change();

-- Second isolation layer. No tenant set means no rows.
ALTER TABLE ping ENABLE ROW LEVEL SECURITY;
ALTER TABLE ping FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON ping
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE outbox ENABLE ROW LEVEL SECURITY;
ALTER TABLE outbox FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON outbox
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE idempotency_keys ENABLE ROW LEVEL SECURITY;
ALTER TABLE idempotency_keys FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON idempotency_keys
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE audit_log ENABLE ROW LEVEL SECURITY;
ALTER TABLE audit_log FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON audit_log
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE audit_chain_head ENABLE ROW LEVEL SECURITY;
ALTER TABLE audit_chain_head FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON audit_chain_head
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
