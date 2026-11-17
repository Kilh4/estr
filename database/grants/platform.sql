-- Re-run on every `apply` (not a migration): grants depend on the environment's role names.
GRANT USAGE ON SCHEMA platform TO {{app_role}};
GRANT SELECT ON platform.tenants TO {{app_role}};
