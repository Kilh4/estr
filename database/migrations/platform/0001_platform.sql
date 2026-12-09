-- Platform registry: which tenant (subscriber) owns which host and schema. One row per tenant.
-- Runs with search_path = platform.
CREATE TABLE tenants (
    id           uuid PRIMARY KEY,
    code         text NOT NULL UNIQUE CHECK (code ~ '^[a-z][a-z0-9_]{1,30}$'),
    host         text NOT NULL UNIQUE CHECK (host = lower(host) AND char_length(host) BETWEEN 3 AND 253),
    schema_name  text NOT NULL UNIQUE CHECK (schema_name ~ '^t_[a-z][a-z0-9_]{1,30}$'),
    display_name text NOT NULL CHECK (char_length(display_name) BETWEEN 1 AND 200),
    created_at   timestamptz NOT NULL DEFAULT now()
);
