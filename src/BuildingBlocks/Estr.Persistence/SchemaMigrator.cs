using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Estr.Kernel;
using Npgsql;

namespace Estr.Persistence;

public sealed record MigrationScript(string Scope, int Version, string Name, string Sql, string Checksum)
{
    internal MigrationScript? Upgrade { get; init; }
}

public sealed record VerifyFinding(string Area, string Subject, string Problem);

/// <summary>
/// Numbered SQL migrations (constitution 7, ADR-017): scope "platform" runs once, scope "tenant" runs in every tenant schema.
/// An applied migration whose text changed is a failure, never re-run. Runs as the schema owner, never as the application role.
/// Every run holds one advisory lock so two migrators cannot interleave; each schema is migrated in one transaction, whose
/// table-lock waits are bounded by <see cref="MigratorOptions.LockTimeout"/>. A migration with a preflight
/// (database/preflights) is checked first, and a failure is a <see cref="MigrationFailedException"/>. What was applied is
/// logged only after its transaction committed.
/// </summary>
public sealed class SchemaMigrator(NpgsqlDataSource admin, MigratorOptions? options = null)
{
    private readonly MigratorOptions settings = options ?? MigratorOptions.Default;

    private const long MigratorLock = 0x4553_5452_4D49_4752; // "ESTRMIGR"
    private static readonly Assembly Self = typeof(SchemaMigrator).Assembly;

    public static IReadOnlyList<MigrationScript> Scripts(string scope)
    {
        var prefix = $"migrations/{scope}/";
        var list = new List<MigrationScript>();
        foreach (var resource in Self.GetManifestResourceNames())
        {
            var name = resource.Replace('\\', '/');
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var file = name[prefix.Length..];
            var number = file.Split('_', 2)[0];
            if (!int.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var version))
            {
                throw new InvalidOperationException($"Migration '{file}' does not start with a number.");
            }

            var sql = Normalise(Read(resource));
            var original = new MigrationScript(scope, version, file, sql, Checksum(sql));
            list.Add(WithUpgrade(original));
        }

        list.Sort((a, b) => a.Version.CompareTo(b.Version));
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Version != i + 1)
            {
                throw new InvalidOperationException($"Migrations in scope '{scope}' must be numbered 1..n without gaps; found {list[i].Name}.");
            }
        }

        return list;
    }

    /// <summary>Creates or updates the application role. Refuses to touch a role that is a superuser or can bypass RLS.</summary>
    public static async Task EnsureApplicationRoleAsync(NpgsqlDataSource admin, string role, string password, CancellationToken cancellationToken)
    {
        var quoted = Identifiers.Quote(role);
        if (password.Length < 16)
        {
            throw new ArgumentException("The application role password must have at least 16 characters.", nameof(password));
        }

        await using var exists = admin.CreateCommand("SELECT rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb OR rolreplication FROM pg_roles WHERE rolname = @r");
        exists.Parameters.AddWithValue("r", role);
        var privileged = await exists.ExecuteScalarAsync(cancellationToken);
        if (privileged is true)
        {
            throw new InvalidOperationException($"Role '{role}' is privileged (superuser, BYPASSRLS, CREATEROLE, CREATEDB or REPLICATION). Choose a dedicated application role; the migrator will not demote it.");
        }

        // TD-010 closed: only a SCRAM-SHA-256 verifier computed here travels (PostgreSQL stores it as is); the password never reaches the
        // server or its log. ALTER names no SUPERUSER/BYPASSRLS/CREATEDB/REPLICATION attribute: a non-superuser migrator may not mention them,
        // and the check above has already refused a role that has any of them.
        var verifier = ScramVerifier.Create(password);
        var literal = "'" + verifier + "'";
        var sql = privileged is null
            ? $"CREATE ROLE {quoted} LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION NOINHERIT PASSWORD {literal}"
            : $"ALTER ROLE {quoted} LOGIN NOINHERIT PASSWORD {literal}";
        await using var cmd = admin.CreateCommand(sql);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task ApplyAsync(string applicationRole, TextWriter log, CancellationToken cancellationToken)
    {
        Identifiers.Quote(applicationRole);
        ArgumentNullException.ThrowIfNull(log);
        await using (var connection = await admin.OpenConnectionAsync(cancellationToken))
        await using (var tx = await connection.BeginTransactionAsync(cancellationToken))
        {
            await LockAsync(connection, tx, cancellationToken);
            await ExecAsync(connection, tx, "CREATE SCHEMA IF NOT EXISTS platform", cancellationToken);
            var applied = await RunScopeAsync(connection, tx, "platform", "platform", cancellationToken);
            await RunGrantsAsync(connection, tx, "platform", "platform", applicationRole, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            LogApplied(log, "platform", applied);
        }

        foreach (var schema in await TenantSchemasAsync(cancellationToken))
        {
            await using var connection = await admin.OpenConnectionAsync(cancellationToken);
            await using var tx = await connection.BeginTransactionAsync(cancellationToken);
            await LockAsync(connection, tx, cancellationToken);
            var applied = await RunScopeAsync(connection, tx, "tenant", schema, cancellationToken);
            await RunGrantsAsync(connection, tx, "tenant", schema, applicationRole, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            LogApplied(log, schema, applied);
        }
    }

    /// <summary>
    /// Read-only: for every tenant schema, runs the preflight of each pending migration whose query is valid on the schema as it
    /// is now (its <c>-- after:</c> version is applied), in a REPEATABLE READ READ ONLY transaction, and returns the rows the
    /// migration would refuse. A preflight that needs an earlier pending migration first is reported in <paramref name="log"/>
    /// and still runs inside <c>apply</c>, just before its migration.
    /// </summary>
    public async Task<IReadOnlyList<VerifyFinding>> PreflightAsync(TextWriter log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(log);
        var findings = new List<VerifyFinding>();
        foreach (var schema in await TenantSchemasAsync(cancellationToken))
        {
            await using var connection = await admin.OpenConnectionAsync(cancellationToken);
            await using var tx = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
            await ExecAsync(connection, tx, "SET TRANSACTION READ ONLY", cancellationToken);
            await ExecAsync(connection, tx, $"SET LOCAL search_path TO {Identifiers.Quote(schema)}", cancellationToken);
            await ActAsTenantAsync(connection, tx, schema, cancellationToken);
            var applied = (await AppliedAsync(connection, tx, schema, cancellationToken)).Select(a => a.Version).ToHashSet();
            foreach (var script in Scripts("tenant").Where(s => !applied.Contains(s.Version)))
            {
                findings.AddRange(await PreflightOneAsync(connection, tx, schema, script, applied, log, cancellationToken));
            }

            await tx.RollbackAsync(cancellationToken);
        }

        return findings;
    }

    private static async Task<IReadOnlyList<VerifyFinding>> PreflightOneAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string schema, MigrationScript script, HashSet<int> applied, TextWriter log, CancellationToken cancellationToken)
    {
        if (MigrationPreflight.For("tenant", script.Version) is not { } check)
        {
            return [];
        }

        if (!Enumerable.Range(1, check.After).All(applied.Contains))
        {
            await log.WriteLineAsync($"{schema}: preflight of {script.Name} needs {check.After:D4} applied first; apply runs it just before {script.Name}.");
            return [];
        }

        var rows = await MigrationPreflight.RunAsync(connection, tx, check, cancellationToken);
        await log.WriteLineAsync($"{schema}: preflight of {script.Name}: {(rows.Count == 0 ? "ok" : rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " row(s) it cannot take")}");
        return rows.Select(o => new VerifyFinding("preflight", $"{schema}:{script.Name}", $"{o.Table}.{o.Column} {o.Row} = {o.Value}")).ToList();
    }

    private static void LogApplied(TextWriter log, string schema, IReadOnlyList<string> applied)
    {
        foreach (var name in applied)
        {
            log.WriteLine($"{schema}: applied {name}");
        }
    }

    /// <summary>Registers the tenant, creates and migrates its schema, grants, and seeds the audit chain head — all or nothing.</summary>
    public async Task<TenantInfo> CreateTenantAsync(string code, string host, string displayName, string applicationRole, TextWriter log, CancellationToken cancellationToken)
    {
        var schema = "t_" + code;
        var quoted = Identifiers.Quote(schema);
        Identifiers.Quote(applicationRole);
        var id = Guid.CreateVersion7();
        await using var connection = await admin.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, tx, cancellationToken);
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO platform.tenants (id, code, host, schema_name, display_name) VALUES (@id, @code, @host, @schema, @name)", connection, tx))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("code", code);
            insert.Parameters.AddWithValue("host", host.ToLowerInvariant());
            insert.Parameters.AddWithValue("schema", schema);
            insert.Parameters.AddWithValue("name", displayName);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await ExecAsync(connection, tx, $"CREATE SCHEMA {quoted}", cancellationToken);
        var applied = await RunScopeAsync(connection, tx, "tenant", schema, cancellationToken);
        await RunGrantsAsync(connection, tx, "tenant", schema, applicationRole, cancellationToken);
        await using (var head = new NpgsqlCommand($"INSERT INTO {quoted}.audit_chain_head (tenant_id, last_seq, last_hash) VALUES (@id, 0, @g)", connection, tx))
        {
            head.Parameters.AddWithValue("id", id);
            head.Parameters.AddWithValue("g", AuditChain.Genesis);
            await head.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        LogApplied(log, schema, applied);
        log.WriteLine($"tenant {code}: schema {schema}, host {host}");
        return new TenantInfo(new TenantId(id), code, host.ToLowerInvariant(), schema, displayName);
    }

    /// <summary>Checks applied migrations against their scripts, RLS on every tenant table, and every audit chain.</summary>
    public async Task<IReadOnlyList<VerifyFinding>> VerifyAsync(CancellationToken cancellationToken)
    {
        var findings = new List<VerifyFinding>();
        findings.AddRange(await VerifyScopeAsync("platform", "platform", cancellationToken));
        foreach (var schema in await TenantSchemasAsync(cancellationToken))
        {
            findings.AddRange(await VerifyScopeAsync("tenant", schema, cancellationToken));
            findings.AddRange(await VerifyRlsAsync(schema, cancellationToken));
            findings.AddRange(await VerifyAuditChainAsync(schema, cancellationToken));
            findings.AddRange(await VerifyInvariantsAsync(schema, cancellationToken));
        }

        return findings;
    }

    /// <summary>
    /// Runs every <c>database/invariants/tenant/*.sql</c> in the schema. A module states its data invariants there as a query
    /// whose rows (subject, problem) are findings, so this building block checks them without knowing the module's tables.
    /// </summary>
    /// <remarks>
    /// A schema whose migrations are not all applied (or whose applied ones do not match their scripts) is not checked: the
    /// queries are written for the latest schema, so the answer is the finding "invariants not run", never "ok" and never a
    /// crash on a missing column. A query that fails on a migrated schema is a finding too.
    /// </remarks>
    public async Task<IReadOnlyList<VerifyFinding>> VerifyInvariantsAsync(string schema, CancellationToken cancellationToken)
    {
        var pending = await VerifyScopeAsync("tenant", schema, cancellationToken);
        if (pending.Count > 0)
        {
            var names = string.Join(", ", pending.Select(p => p.Subject[(schema.Length + 1)..] + " (" + p.Problem + ")"));
            return [new VerifyFinding("invariant", schema, $"invariants not run: migrations pending or not matching their scripts: {names}. Run apply, then verify again.")];
        }

        var findings = new List<VerifyFinding>();
        var prefix = "invariants/tenant/";
        var scripts = Self.GetManifestResourceNames().Select(n => n.Replace('\\', '/')).Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        await using var connection = await admin.OpenConnectionAsync(cancellationToken);
        await using var snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        await using (var path = new NpgsqlCommand("SELECT set_config('search_path', @p, true)", connection, snapshot))
        {
            path.Parameters.AddWithValue("p", Identifiers.Quote(schema));
            await path.ExecuteNonQueryAsync(cancellationToken);
        }

        await ActAsTenantAsync(connection, snapshot, schema, cancellationToken);

        foreach (var script in scripts)
        {
            var area = "invariant " + script[prefix.Length..];
            await snapshot.SaveAsync("invariant", cancellationToken);
            try
            {
                findings.AddRange(await InvariantRowsAsync(connection, snapshot, area, schema, Normalise(Read(script)), cancellationToken));
                await snapshot.ReleaseAsync("invariant", cancellationToken);
            }
            catch (PostgresException e)
            {
                await snapshot.RollbackAsync("invariant", cancellationToken);
                findings.Add(new VerifyFinding(area, schema, $"could not run: SQLSTATE {e.SqlState}: {e.MessageText}"));
            }
        }

        await snapshot.RollbackAsync(cancellationToken);
        return findings;
    }

    private static async Task<List<VerifyFinding>> InvariantRowsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string area, string schema, string sql, CancellationToken cancellationToken)
    {
        var rows = new List<VerifyFinding>();
        await using var cmd = new NpgsqlCommand(sql, connection, tx);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new VerifyFinding(area, $"{schema}: {reader.GetString(0)}", reader.GetString(1)));
        }

        return rows;
    }

    /// <summary>
    /// Compares every tenant's audit chain with its anchors outside the database (ADR-020) and returns the anchor findings
    /// (the chain's own findings come from <see cref="VerifyAuditChainAsync"/>). With <paramref name="anchorWhenClean"/>, a
    /// tenant whose chain and anchors all agree and whose head moved gets a new anchor.
    /// </summary>
    public async Task<IReadOnlyList<VerifyFinding>> VerifyAnchorsAsync(
        AuditAnchorDirectory directory, AuditAnchorKey key, bool anchorWhenClean, DateTime now, TextWriter log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(log);
        var findings = new List<VerifyFinding>();
        foreach (var tenant in await new TenantDirectory(admin).ListAsync(cancellationToken))
        {
            List<AuditLine> lines;
            AuditHead? head;
            await using (var connection = await admin.OpenConnectionAsync(cancellationToken))
            await using (var snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken))
            {
                await ActAsTenantAsync(connection, snapshot, tenant.Schema, cancellationToken);
                (lines, head) = await AuditLog.ReadChainAsync(connection, snapshot, Identifiers.Quote(tenant.Schema) + ".", tenant.Id.Value, cancellationToken);
            }

            var chain = AuditChainVerifier.Verify(tenant.Schema, tenant.Id.Value, lines, head);
            var anchors = await directory.ReadAsync(tenant.Code, cancellationToken);
            var anchorFindings = AuditAnchors.Check(tenant.Schema, tenant, lines, anchors, key);
            findings.AddRange(anchorFindings);
            var last = AuditAnchors.Verified(tenant, anchors, key).Select(a => a.Seq).DefaultIfEmpty(0).Max();
            if (anchorWhenClean && !key.CanSign)
            {
                findings.Add(new VerifyFinding("anchor", tenant.Schema, "the anchor key has no private part: give the signing key to write anchors"));
            }
            else if (anchorWhenClean && chain.Count == 0 && anchorFindings.Count == 0 && head is { Seq: > 0 } && head.Seq > last)
            {
                var path = await directory.WriteAsync(AuditAnchors.Create(key, tenant, head, now), cancellationToken);
                await log.WriteLineAsync($"{tenant.Schema}: anchored line {head.Seq} -> {path}");
            }
            else if (anchorWhenClean)
            {
                await log.WriteLineAsync($"{tenant.Schema}: not anchored (chain findings {chain.Count}, anchor findings {anchorFindings.Count}, head {head?.Seq ?? 0}, last anchor {last})");
            }
        }

        return findings;
    }

    /// <summary>
    /// Recomputes every line, checks sequence and links, that every line belongs to the schema's tenant, and that the chain
    /// head matches the last line (so deleted tail lines are found too).
    /// </summary>
    public async Task<IReadOnlyList<VerifyFinding>> VerifyAuditChainAsync(string schema, CancellationToken cancellationToken)
    {
        var q = Identifiers.Quote(schema);
        var findings = new List<VerifyFinding>();
        // One snapshot for the log and the head: an append between two reads would otherwise look like tampering.
        await using var connection = await admin.OpenConnectionAsync(cancellationToken);
        await using var snapshot = await connection.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        Guid tenant;
        await using (var owner = new NpgsqlCommand("SELECT id FROM platform.tenants WHERE schema_name = @s", connection, snapshot))
        {
            owner.Parameters.AddWithValue("s", schema);
            tenant = await owner.ExecuteScalarAsync(cancellationToken) is Guid g
                ? g
                : throw new InvalidOperationException($"Schema '{schema}' is not a registered tenant.");
        }

        await ActAsTenantAsync(connection, snapshot, schema, cancellationToken);
        var (lines, head) = await AuditLog.ReadChainAsync(connection, snapshot, q + ".", tenant, cancellationToken);
        findings.AddRange(AuditChainVerifier.Verify(schema, tenant, lines, head));
        return findings;
    }

    private async Task<IReadOnlyList<VerifyFinding>> VerifyRlsAsync(string schema, CancellationToken cancellationToken)
    {
        var findings = new List<VerifyFinding>();
        await using var cmd = admin.CreateCommand(
            """
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   (SELECT count(*) FROM pg_policy p WHERE p.polrelid = c.oid) AS policies,
                   EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped) AS has_tenant
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = @s AND c.relkind IN ('r', 'p') AND c.relname <> 'schema_migrations'
            ORDER BY c.relname
            """);
        cmd.Parameters.AddWithValue("s", schema);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var tables = 0;
        while (await reader.ReadAsync(cancellationToken))
        {
            tables++;
            var table = $"{schema}.{reader.GetString(0)}";
            if (!reader.GetBoolean(1) || !reader.GetBoolean(2))
            {
                findings.Add(new VerifyFinding("rls", table, "row level security is not enabled and forced"));
            }

            if (reader.GetInt64(3) == 0)
            {
                findings.Add(new VerifyFinding("rls", table, "no policy"));
            }

            if (!reader.GetBoolean(4))
            {
                findings.Add(new VerifyFinding("rls", table, "no tenant_id column"));
            }
        }

        if (tables == 0)
        {
            findings.Add(new VerifyFinding("rls", schema, "no tables found to check"));
        }

        return findings;
    }

    private async Task<IReadOnlyList<VerifyFinding>> VerifyScopeAsync(string scope, string schema, CancellationToken cancellationToken)
    {
        var findings = new List<VerifyFinding>();
        var scripts = Scripts(scope).ToDictionary(s => s.Version);
        await using var connection = await admin.OpenConnectionAsync(cancellationToken);
        var applied = await AppliedAsync(connection, null, schema, cancellationToken);
        foreach (var (version, checksum, name) in applied)
        {
            if (!scripts.TryGetValue(version, out var script))
            {
                findings.Add(new VerifyFinding("migration", $"{schema}:{version:D4}", $"applied migration '{name}' has no script"));
            }
            else if (!MatchesApplied(script, name, checksum))
            {
                findings.Add(new VerifyFinding("migration", $"{schema}:{name}", "applied migration was edited after it ran (constitution 7)"));
            }
        }

        foreach (var pending in scripts.Values.Where(s => applied.All(a => a.Version != s.Version)))
        {
            findings.Add(new VerifyFinding("migration", $"{schema}:{pending.Name}", "not applied"));
        }

        return findings;
    }

    /// <summary>
    /// Every tenant table forces RLS, which binds the table owner too. Migrations and checks therefore set the schema's
    /// tenant (and the system actor) for their transaction, so they see and write that tenant's rows even when the
    /// migrator is not a superuser (independent review 2026-11-17, finding 2).
    /// </summary>
    private static async Task ActAsTenantAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string schema, CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', id::text, true), set_config('app.user_id', 'system', true) FROM platform.tenants WHERE schema_name = @s",
            connection, tx);
        cmd.Parameters.AddWithValue("s", schema);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException($"Schema '{schema}' is not a registered tenant.");
        }
    }

    /// <summary>Applies the pending scripts of the scope in the caller's transaction and returns their names; logs nothing (not committed yet).</summary>
    private async Task<IReadOnlyList<string>> RunScopeAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string scope, string schema, CancellationToken cancellationToken)
    {
        var ran = new List<string>();
        var q = Identifiers.Quote(schema);
        await ExecAsync(connection, tx,
            $"CREATE TABLE IF NOT EXISTS {q}.schema_migrations (version integer PRIMARY KEY, name text NOT NULL, checksum char(64) NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())",
            cancellationToken);
        var applied = await AppliedAsync(connection, tx, schema, cancellationToken);
        var scripts = Scripts(scope);
        var unknown = applied.Where(a => scripts.All(s => s.Version != a.Version)).ToList();
        if (unknown.Count > 0)
        {
            throw new InvalidOperationException($"{schema}: the database has migration {unknown[0].Name} that this build does not know. Use a newer build.");
        }

        foreach (var original in scripts)
        {
            var done = applied.FirstOrDefault(a => a.Version == original.Version);
            if (done.Checksum is not null)
            {
                if (!MatchesApplied(original, done.Name, done.Checksum))
                {
                    throw new InvalidOperationException($"{schema}: applied migration {done.Name} was edited after it ran. Write a new migration instead (constitution 7).");
                }

                continue;
            }

            var script = original.Upgrade ?? original;
            await ExecAsync(connection, tx, $"SET LOCAL search_path TO {q}", cancellationToken);
            if (scope == "tenant")
            {
                await ActAsTenantAsync(connection, tx, schema, cancellationToken);
            }

            await RunScriptAsync(connection, tx, scope, schema, script, cancellationToken);
            await using (var record = new NpgsqlCommand($"INSERT INTO {q}.schema_migrations (version, name, checksum) VALUES (@v, @n, @c)", connection, tx))
            {
                record.Parameters.AddWithValue("v", script.Version);
                record.Parameters.AddWithValue("n", script.Name);
                record.Parameters.AddWithValue("c", script.Checksum);
                await record.ExecuteNonQueryAsync(cancellationToken);
            }

            ran.Add(script.Name);
        }

        return ran;
    }

    /// <summary>The preflight of the script (if any), then the script, with its lock waits bounded; a failure names the schema and script.</summary>
    private async Task RunScriptAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string scope, string schema, MigrationScript script, CancellationToken cancellationToken)
    {
        if (MigrationPreflight.For(scope, script.Version) is { } check
            && await MigrationPreflight.RunAsync(connection, tx, check, cancellationToken) is { Count: > 0 } offenders)
        {
            throw MigrationFailedException.Preflight(schema, script.Name, offenders);
        }

        try
        {
            await ExecAsync(connection, tx, script.Sql, cancellationToken);
        }
        catch (PostgresException e)
        {
            throw MigrationFailedException.From(schema, script.Name, e, settings);
        }
    }

    // The released 0010 backfill cannot update decided rows. Keep its identity verifiable on installed
    // tenants and record the actual file and checksum used on tenants that haven't reached 0010 yet.
    private static MigrationScript WithUpgrade(MigrationScript original)
    {
        if (original.Scope != "tenant" || original.Version != 10)
        {
            return original;
        }

        const string repair = "0010_workflow_return_partial_upgrade.sql";
        var sql = Normalise(Read("migration-repairs/tenant/" + repair));
        var upgrade = original with { Name = repair, Sql = sql, Checksum = Checksum(sql) };
        // Pin the reviewed pair even on databases that have only ever seen one of the two scripts.
        if (original.Name != "0010_workflow_return_partial.sql"
            || original.Checksum != "b305802675613294354e8929cfc03e94fcebe6f203f0bb19a23f54350092dae8"
            || upgrade.Checksum != "121535a01e49ac4faf297b6dcb75fee24f15a0824dc44f32e30ff7c369969f38")
        {
            throw new InvalidOperationException("The published tenant migration 0010 or its paired upgrade has changed. Write a new migration.");
        }

        return original with { Upgrade = upgrade };
    }

    private static bool MatchesApplied(MigrationScript original, string name, string checksum)
    {
        return (original.Name == name && original.Checksum == checksum)
            || (original.Upgrade is { } upgrade && upgrade.Name == name && upgrade.Checksum == checksum);
    }

    private static async Task RunGrantsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string scope, string schema, string applicationRole, CancellationToken cancellationToken)
    {
        var sql = Normalise(Read($"grants/{scope}.sql"))
            .Replace("{{schema}}", Identifiers.Quote(schema), StringComparison.Ordinal)
            .Replace("{{app_role}}", Identifiers.Quote(applicationRole), StringComparison.Ordinal);
        await ExecAsync(connection, tx, $"SET LOCAL search_path TO {Identifiers.Quote(schema)}", cancellationToken);
        await ExecAsync(connection, tx, sql, cancellationToken);
    }

    /// <summary>
    /// Waits for the migrator lock (another migrator finishing is waited for), then bounds every later lock wait of this
    /// transaction by the lock timeout (set_config local: it ends with the transaction and never leaks into the pool).
    /// </summary>
    private async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction tx, CancellationToken cancellationToken)
    {
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(@k)", connection, tx))
        {
            cmd.Parameters.AddWithValue("k", MigratorLock);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var timeout = new NpgsqlCommand("SELECT set_config('lock_timeout', @v, true)", connection, tx);
        timeout.Parameters.AddWithValue("v", settings.Setting);
        await timeout.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, string sql, CancellationToken cancellationToken)
    {
        await using var cmd = new NpgsqlCommand(sql, connection, tx);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<(int Version, string Checksum, string Name)>> AppliedAsync(NpgsqlConnection connection, NpgsqlTransaction? tx, string schema, CancellationToken cancellationToken)
    {
        var list = new List<(int, string, string)>();
        await using var exists = new NpgsqlCommand("SELECT to_regclass(@t) IS NOT NULL", connection, tx);
        exists.Parameters.AddWithValue("t", $"{Identifiers.Quote(schema)}.schema_migrations");
        if (await exists.ExecuteScalarAsync(cancellationToken) is not true)
        {
            return list;
        }

        await using var cmd = new NpgsqlCommand($"SELECT version, checksum, name FROM {Identifiers.Quote(schema)}.schema_migrations ORDER BY version", connection, tx);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
        }

        return list;
    }

    private async Task<IReadOnlyList<string>> TenantSchemasAsync(CancellationToken cancellationToken)
    {
        var list = new List<string>();
        await using var exists = admin.CreateCommand("SELECT to_regclass('platform.tenants') IS NOT NULL");
        if (await exists.ExecuteScalarAsync(cancellationToken) is not true)
        {
            return list;
        }

        await using var cmd = admin.CreateCommand("SELECT schema_name FROM platform.tenants ORDER BY schema_name");
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(reader.GetString(0));
        }

        return list;
    }

    private static string Read(string resource)
    {
        var wanted = resource.Replace('\\', '/');
        var name = Self.GetManifestResourceNames().FirstOrDefault(n => string.Equals(n.Replace('\\', '/'), wanted, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Embedded script '{resource}' not found.");
        using var stream = Self.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string Normalise(string sql) => sql.TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Checksum(string sql) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
}
