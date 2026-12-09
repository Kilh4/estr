-- Identity and sessions (delivery plan phase 1, slice 8). BR-SEC02, BR-SEC03, BR-SEC05, BR-SEC06.
-- Runs with search_path = the tenant schema. Every table carries tenant_id and an RLS policy.

-- The tenant's security policy is data, not code (constitution 17). Defaults are ESTR 5.0's (legacy/server/security.cjs),
-- ranges are its INT_RULES. Changing a value is an administrator action (slice 10); dated versions follow with policies (TD-019).
CREATE TABLE security_policy (
    tenant_id             uuid PRIMARY KEY,
    min_length            integer NOT NULL DEFAULT 12  CHECK (min_length BETWEEN 8 AND 128),
    classes               integer NOT NULL DEFAULT 0   CHECK (classes BETWEEN 0 AND 4),
    history               integer NOT NULL DEFAULT 3   CHECK (history BETWEEN 0 AND 24),
    lock_after            integer NOT NULL DEFAULT 5   CHECK (lock_after BETWEEN 3 AND 50),
    lock_minutes          integer NOT NULL DEFAULT 15  CHECK (lock_minutes BETWEEN 1 AND 1440),
    lock_max_minutes      integer NOT NULL DEFAULT 1440 CHECK (lock_max_minutes BETWEEN 1 AND 10080),
    failure_window_hours  integer NOT NULL DEFAULT 24  CHECK (failure_window_hours BETWEEN 1 AND 720),
    lock_memory_days      integer NOT NULL DEFAULT 7   CHECK (lock_memory_days BETWEEN 1 AND 365),
    idle_minutes          integer NOT NULL DEFAULT 60  CHECK (idle_minutes BETWEEN 5 AND 1440),
    absolute_hours        integer NOT NULL DEFAULT 8   CHECK (absolute_hours BETWEEN 1 AND 168),
    updated_at            timestamptz NOT NULL DEFAULT now(),
    CHECK (lock_max_minutes >= lock_minutes)
);
INSERT INTO security_policy (tenant_id)
SELECT id FROM platform.tenants WHERE schema_name = current_schema();

CREATE TABLE users (
    id                   uuid PRIMARY KEY,
    tenant_id            uuid NOT NULL,
    username             text NOT NULL CHECK (char_length(username) BETWEEN 2 AND 64),
    username_key         text NOT NULL CHECK (username_key = lower(username_key)),
    display_name         text NOT NULL CHECK (char_length(display_name) BETWEEN 1 AND 200),
    password_hash        text NOT NULL,
    password_changed_at  timestamptz NOT NULL,
    status               text NOT NULL DEFAULT 'active' CHECK (status IN ('active', 'disabled')),
    created_at           timestamptz NOT NULL,
    created_by           text NOT NULL,
    UNIQUE (tenant_id, username_key)
);

-- Previous password hashes, newest first by replaced_at. Append only.
CREATE TABLE password_history (
    tenant_id      uuid NOT NULL,
    user_id        uuid NOT NULL REFERENCES users (id),
    replaced_at    timestamptz NOT NULL,
    password_hash  text NOT NULL,
    PRIMARY KEY (tenant_id, user_id, replaced_at)
);
CREATE TRIGGER password_history_append_only BEFORE UPDATE OR DELETE ON password_history FOR EACH ROW EXECUTE FUNCTION reject_change();

-- Failed sign-ins per user name, whether or not the user exists (BR-SEC03: a lockout does not reveal which accounts exist).
CREATE TABLE login_throttle (
    tenant_id        uuid NOT NULL,
    username_key     text NOT NULL CHECK (char_length(username_key) <= 80),
    failed           integer NOT NULL DEFAULT 0 CHECK (failed >= 0),
    locks            integer NOT NULL DEFAULT 0 CHECK (locks >= 0),
    locked_until     timestamptz NULL,
    last_failure_at  timestamptz NULL,
    PRIMARY KEY (tenant_id, username_key)
);

-- Only hashes of the bearer token and the CSRF token are stored; the tokens themselves leave the server once.
CREATE TABLE sessions (
    id              uuid PRIMARY KEY,
    tenant_id       uuid NOT NULL,
    user_id         uuid NOT NULL REFERENCES users (id),
    token_hash      char(64) NOT NULL UNIQUE,
    csrf_hash       char(64) NOT NULL,
    kind            text NOT NULL CHECK (kind IN ('browser', 'device')),
    user_agent      text NULL,
    ip              text NULL,
    created_at      timestamptz NOT NULL,
    last_seen_at    timestamptz NOT NULL,
    revoked_at      timestamptz NULL,
    revoked_reason  text NULL CHECK (revoked_reason IN ('logout', 'signed_out_by_user', 'idle', 'absolute', 'password_changed', 'disabled'))
);
CREATE INDEX sessions_user_active ON sessions (tenant_id, user_id) WHERE revoked_at IS NULL;

ALTER TABLE security_policy ENABLE ROW LEVEL SECURITY;
ALTER TABLE security_policy FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON security_policy
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE users ENABLE ROW LEVEL SECURITY;
ALTER TABLE users FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON users
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE password_history ENABLE ROW LEVEL SECURITY;
ALTER TABLE password_history FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON password_history
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE login_throttle ENABLE ROW LEVEL SECURITY;
ALTER TABLE login_throttle FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON login_throttle
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

ALTER TABLE sessions ENABLE ROW LEVEL SECURITY;
ALTER TABLE sessions FORCE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON sessions
    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
