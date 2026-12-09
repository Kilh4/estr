using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Estr.Testing;
using Npgsql;

namespace Estr.IntegrationTests;

public sealed class DatabaseCurrentTests
{
    private const string WriterVariable = "ESTR_WRITE_DB_CURRENT";

    [Fact]
    public async Task Database_current_matches_what_the_migrations_produce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await PostgresFixture.CreateAsync(ct);
        var expected = await ReadDefinitionsAsync(db.Admin, "platform", "platform", ct);
        foreach (var (path, bytes) in await ReadDefinitionsAsync(db.Admin, db.Shabeel.Schema, "tenant", ct))
        {
            expected.Add(path, bytes);
        }

        var root = Path.Combine(RepoPaths.Root, "database", "current");
        var actual = await ReadFilesAsync(root, ct);
        if (Environment.GetEnvironmentVariable(WriterVariable) == "1")
        {
            foreach (var stalePath in actual.Keys.Except(expected.Keys, StringComparer.Ordinal))
            {
                File.Delete(Path.Combine(root, stalePath));
            }

            foreach (var (path, bytes) in expected)
            {
                var file = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllBytesAsync(file, bytes, ct);
            }

            Assert.Fail($"Wrote {expected.Count} SQL definitions to database/current/. Run again with {WriterVariable} unset to check them.");
        }

        var differences = CompareDefinitions(expected, actual);
        Assert.True(differences.Count == 0, "database/current/ differs from PostgreSQL:\n" + string.Join('\n', differences));
    }

    [Fact]
    public async Task Two_tenants_produce_the_same_definitions()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = await PostgresFixture.CreateAsync(ct);
        var first = await ReadDefinitionsAsync(db.Admin, db.Shabeel.Schema, "tenant", ct);
        var second = await ReadDefinitionsAsync(db.Admin, db.Other.Schema, "tenant", ct);
        var differences = CompareDefinitions(first, second);
        Assert.True(differences.Count == 0, "Tenant definitions differ:\n" + string.Join('\n', differences));
    }

    [Fact]
    public void Comparer_reports_changed_missing_and_extra_files()
    {
        const string changed = "tenant/functions/replaced.sql";
        const string missing = "tenant/policies/example.isolation.sql";
        const string extra = "platform/functions/removed.sql";
        const string unchanged = "tenant/functions/unchanged.sql";
        var expected = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [changed] = "SELECT 1\n"u8.ToArray(),
            [missing] = "USING (true);\n"u8.ToArray(),
            [unchanged] = "SELECT 3\n"u8.ToArray(),
        };
        var actual = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [changed] = "SELECT 2\n"u8.ToArray(),
            [extra] = "SELECT 0\n"u8.ToArray(),
            [unchanged] = "SELECT 3\n"u8.ToArray(),
        };

        Assert.Equal(
            [$"Extra: {extra}", $"Different: {changed}", $"Missing: {missing}"],
            CompareDefinitions(expected, actual));
    }

    internal static IReadOnlyList<string> CompareDefinitions(
        IReadOnlyDictionary<string, byte[]> expected,
        IReadOnlyDictionary<string, byte[]> actual)
    {
        var differences = new List<string>();
        foreach (var path in expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!actual.TryGetValue(path, out var onDisk))
            {
                differences.Add($"Missing: {path}");
            }
            else if (!expected.TryGetValue(path, out var fromDatabase))
            {
                differences.Add($"Extra: {path}");
            }
            else if (!fromDatabase.AsSpan().SequenceEqual(onDisk))
            {
                differences.Add($"Different: {path}");
            }
        }

        return differences;
    }

    private static async Task<Dictionary<string, byte[]>> ReadFilesAsync(string root, CancellationToken ct)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (!Directory.Exists(root))
        {
            return files;
        }

        var directories = new Stack<string>();
        directories.Push(root);
        while (directories.TryPop(out var directory))
        {
            var attributes = File.GetAttributes(directory);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"Linked directory inside database/current/: {directory}");
            }

            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new IOException($"Linked entry inside database/current/: {entry}");
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    directories.Push(entry);
                    continue;
                }

                var path = Path.GetRelativePath(root, entry).Replace(Path.DirectorySeparatorChar, '/');
                if (path != "README.md")
                {
                    files.Add(path, await File.ReadAllBytesAsync(entry, ct));
                }
            }
        }

        return files;
    }

    private static async Task<Dictionary<string, byte[]>> ReadDefinitionsAsync(
        NpgsqlDataSource admin, string schema, string folder, CancellationToken ct)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var schemaIdentifier = new Regex($@"(?<![\w$]){Regex.Escape(schema)}(?![\w$])", RegexOptions.CultureInvariant);
        string NormalizeSchema(string sql) => folder == "tenant" ? schemaIdentifier.Replace(sql, "tenant") : sql;
        byte[] DefinitionBytes(string sql) => Encoding.UTF8.GetBytes(
            NormalizeSchema(sql).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd('\n') + "\n");

        await using var connection = await admin.OpenConnectionAsync(ct);
        var functions = new List<(string Name, string Types, string Definition)>();
        // A fixed search path keeps custom types and policy references schema-qualified when deparsed.
        await using (var searchPath = new NpgsqlCommand("SET search_path TO pg_catalog", connection))
        {
            await searchPath.ExecuteNonQueryAsync(ct);
        }

        await using (var command = new NpgsqlCommand("""
            SELECT p.proname, oidvectortypes(p.proargtypes), pg_get_functiondef(p.oid)
            FROM pg_proc AS p
            JOIN pg_namespace AS n ON n.oid = p.pronamespace
            WHERE n.nspname = @schema AND p.prokind IN ('f', 'w')
            """, connection))
        {
            command.Parameters.AddWithValue("schema", schema);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                functions.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2)));
            }
        }

        foreach (var group in functions.GroupBy(function => function.Name, StringComparer.Ordinal))
        {
            var overloaded = group.Skip(1).Any();
            foreach (var function in group)
            {
                var name = FilePart(function.Name);
                if (overloaded)
                {
                    name += "(" + FilePart(NormalizeSchema(function.Types)) + ")";
                }

                files.Add($"{folder}/functions/{name}.sql", DefinitionBytes(function.Definition));
            }
        }

        await using var policies = new NpgsqlCommand("""
            SELECT tablename, policyname,
                format('CREATE POLICY %I ON %I.%I AS %s FOR %s TO %s',
                    policyname, schemaname, tablename, permissive, cmd,
                    (SELECT string_agg(quote_ident(role_name), ', ' ORDER BY role_name COLLATE "C")
                     FROM unnest(roles) AS r(role_name)))
                || COALESCE(' USING (' || qual || ')', '')
                || COALESCE(' WITH CHECK (' || with_check || ')', '')
                || ';'
            FROM pg_policies
            WHERE schemaname = @schema
            """, connection);
        policies.Parameters.AddWithValue("schema", schema);
        await using var policyReader = await policies.ExecuteReaderAsync(ct);
        while (await policyReader.ReadAsync(ct))
        {
            var table = FilePart(policyReader.GetString(0));
            var policy = FilePart(policyReader.GetString(1));
            files.Add($"{folder}/policies/{table}.{policy}.sql", DefinitionBytes(policyReader.GetString(2)));
        }

        return files;
    }

    private static string FilePart(string value)
    {
        // Escape uppercase bytes too, so quoted names cannot collide on case-insensitive file systems.
        var safe = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if (b is >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'_' or (byte)'-')
            {
                safe.Append((char)b);
            }
            else
            {
                safe.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        var result = safe.ToString();
        if (Regex.IsMatch(result, @"^(con|prn|aux|nul|com[0-9]|lpt[0-9])$", RegexOptions.CultureInvariant))
        {
            return "%" + ((byte)result[0]).ToString("X2", CultureInfo.InvariantCulture) + result[1..];
        }

        return result;
    }
}
