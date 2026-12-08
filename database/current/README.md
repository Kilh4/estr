# Current PostgreSQL definitions

This generated snapshot shows the function and row-level security policy definitions that the
migrator installs in a fresh PostgreSQL 18 database. The numbered migrations remain the
history and the source of truth. Commit regenerated files alongside future SQL changes.

Functions use `functions/<name>.sql`. If a name has multiple signatures, each uses
`functions/<name>(<argtypes>).sql`, using PostgreSQL's input argument types in order.
Policies use `policies/<table>.<policy>.sql`. The paths start with `platform/` or `tenant/`.
Tenant schema references are written as `tenant`. Each file uses UTF-8, LF line endings,
and one final newline.

In filename components, lowercase ASCII letters, digits, underscores, and hyphens are
kept. Other UTF-8 bytes are escaped as `%HH`, including spaces and commas in argument
types. The first byte of a Windows device name such as `con` is also escaped.

Regenerate from the repository root with Docker running and packages restored:

```sh
dotnet test --project tests/Estr.IntegrationTests --no-restore --filter-class Estr.IntegrationTests.DatabaseCurrentTests --environment ESTR_WRITE_DB_CURRENT=1
```

The writer updates the files, removes stale files, and deliberately fails after writing.
Run the same command without `--environment ESTR_WRITE_DB_CURRENT=1` to check the snapshot.
