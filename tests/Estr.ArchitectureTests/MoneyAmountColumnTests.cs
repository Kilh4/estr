using Estr.ArchitectureTests.Ff21;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-21 (ADR-039): every money amount column is the domain <c>money_amount</c>. FF-21 fails closed: a migration after 0013 is read
/// whole (Ff21Lexer, Ff21Columns, Ff21Definitions), every statement that can create or change a column, attribute or domain is
/// parsed, and whatever cannot be read is an offender. What it refuses:
/// <list type="bullet">
/// <item>a money-like column (named by its final word or a money word inside a run-together word, or any column but a quantity,
/// rate or similar in a table that has a currency column anywhere in the migrations) typed numeric/decimal/dec at a scale other
/// than 6 or 8, an integer type, or a domain other than money_amount (under any schema);</item>
/// <item>real, float, double precision and money in any column or domain; a domain over numeric with a precision or scale;</item>
/// <item>CREATE TABLE AS, SELECT INTO, materialized views, foreign tables; a view that casts to binary floating point, money, or
/// numeric at a scale other than 6 or 8;</item>
/// <item>any EXECUTE or format() (the RLS loop is unrolled), unless the migration is allow-listed with a reason;</item>
/// <item>any non-ASCII identifier (identifiers are English, AGENTS.md);</item>
/// <item>a column-list element, ALTER TABLE or ALTER TYPE action, or type it cannot read; a rename to a money-like name whose type
/// no migration declares; LIKE or OF a table no migration declares;</item>
/// <item>a change to money_amount or currency_scale without a preflight of the same name reading every money table, and a
/// currency_scale that removes a currency, lowers a scale, repeats a code, has a lower-case code or an ELSE.</item>
/// </list>
/// The migrations up to 0013 are grandfathered by exact file name, and replayed to know what each table holds.
/// </summary>
public sealed class MoneyAmountColumnTests
{
    private const string MigrationsDirectory = "database/migrations";

    /// <summary>Released before ADR-039 (0001..0013), by scope and exact name. Never add to this list: a new migration uses money_amount.</summary>
    public static readonly IReadOnlySet<string> Grandfathered = new HashSet<string>(StringComparer.Ordinal)
    {
        "platform/0001_platform.sql",
        "tenant/0001_walking_skeleton.sql",
        "tenant/0002_identity.sql",
        "tenant/0003_organization.sql",
        "tenant/0004_access.sql",
        "tenant/0005_audit.sql",
        "tenant/0006_review_hardening.sql",
        "tenant/0007_lists.sql",
        "tenant/0008_workflow.sql",
        "tenant/0009_workflow_exceptions.sql",
        "tenant/0010_workflow_return_partial.sql",
        "tenant/0011_workflow_zero_amount.sql",
        "tenant/0012_workflow_money_scale4.sql",
        "tenant/0013_workflow_money_currency_scale.sql",
    };

    /// <summary>
    /// Migrations after 0013 allowed EXECUTE or format(), each with the reason. Empty, and meant to stay so: RLS and grants over a list
    /// of tables are written out table by table (the loop of 0008 is not repeated), so FF-21 reads every statement.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> DynamicSqlAllowed = new Dictionary<string, string>(StringComparer.Ordinal);

    internal static IReadOnlyList<string> Offenders(string sql, bool dynamicSqlAllowed = false) => Ff21Columns.Analyze(sql, new SchemaModel(), dynamicSqlAllowed);

    // ---- the real repository ----

    [Fact]
    public void FF21_no_migration_after_0013_declares_money_as_anything_but_money_amount_or_does_what_ff21_cannot_read()
    {
        var offenders = new List<string>();
        foreach (var scope in MigrationFiles().GroupBy(f => f.Relative.Split('/')[0]))
        {
            var model = new SchemaModel();
            foreach (var f in scope.OrderBy(f => Version(f.Relative)))
            {
                var found = Ff21Columns.Analyze(File.ReadAllText(f.Path), model, DynamicSqlAllowed.ContainsKey(f.Relative));
                offenders.AddRange(Grandfathered.Contains(f.Relative) ? [] : found.Select(o => $"{MigrationsDirectory}/{f.Relative}: {o}"));
            }
        }

        Assert.True(MigrationFiles().Count() >= Grandfathered.Count, "expected to scan every migration");
        Assert.True(offenders.Count == 0, "FF-21 (ADR-039):\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void FF21_the_grandfathered_list_names_exactly_the_released_migrations_up_to_0013()
    {
        var released = MigrationFiles().Select(f => f.Relative).Where(r => Version(r) <= 13).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(Grandfathered.Order(StringComparer.Ordinal), released.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void FF21_the_grandfathered_migrations_would_fail_without_the_exemption_and_0013_reads_clean()
    {
        var root = Path.Combine(EstrAssemblies.RepoRoot, "database", "migrations", "tenant");
        Assert.Contains(Offenders(File.ReadAllText(Path.Combine(root, "0008_workflow.sql"))), o => o.StartsWith("amount ", StringComparison.Ordinal));
        Assert.Contains(Offenders(File.ReadAllText(Path.Combine(root, "0008_workflow.sql"))), o => o.StartsWith("EXECUTE", StringComparison.Ordinal));
        Assert.Contains(Offenders(File.ReadAllText(Path.Combine(root, "0012_workflow_money_scale4.sql"))), o => o.StartsWith("min_amount ", StringComparison.Ordinal));
        Assert.Empty(Offenders(File.ReadAllText(Path.Combine(root, "0013_workflow_money_currency_scale.sql"))));
    }

    [Fact]
    public void FF21_every_dynamic_sql_exception_names_a_migration_after_0013_and_says_why()
    {
        var files = MigrationFiles().Select(f => f.Relative).ToHashSet(StringComparer.Ordinal);
        Assert.All(DynamicSqlAllowed, e =>
        {
            Assert.Contains(e.Key, files);
            Assert.True(Version(e.Key) > 13, e.Key);
            Assert.True(e.Value.Trim().Length >= 20, $"{e.Key}: give the reason");
        });
    }

    [Fact]
    public void FF21_a_migration_that_changes_money_amount_or_currency_scale_ships_a_preflight_reading_every_money_table()
    {
        var files = MigrationFiles().ToList();
        var moneyTables = files.SelectMany(f => Ff21Definitions.MoneyTables(File.ReadAllText(f.Path))).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("approval_requests", moneyTables);
        var problems = new List<string>();
        foreach (var f in files.Where(f => !Grandfathered.Contains(f.Relative) && Ff21Definitions.TouchesMoneyDefinitions(File.ReadAllText(f.Path))))
        {
            var preflight = Path.Combine(EstrAssemblies.RepoRoot, "database", "preflights", f.Relative.Replace('/', Path.DirectorySeparatorChar));
            problems.AddRange(File.Exists(preflight)
                ? Ff21Definitions.PreflightCoverage(File.ReadAllText(preflight), moneyTables).Select(m => $"{f.Relative}: its preflight does not read {m}")
                : [$"{f.Relative}: changes money_amount or currency_scale without database/preflights/{f.Relative}"]);
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void FF21_currency_scale_never_drops_a_currency_nor_lowers_its_scale_and_is_always_readable()
    {
        IReadOnlyDictionary<string, int>? current = null;
        var problems = new List<string>();
        foreach (var f in MigrationFiles().Where(f => f.Relative.StartsWith("tenant/", StringComparison.Ordinal)).OrderBy(f => Version(f.Relative)))
        {
            var sql = File.ReadAllText(f.Path);
            if (!Ff21Definitions.DefinesCurrencyScale(sql))
            {
                continue;
            }

            var read = Ff21Definitions.CurrencyScales(sql);
            problems.AddRange(read.Problems.Select(p => $"{f.Relative}: {p}"));
            problems.AddRange(current is null ? [] : Ff21Definitions.ScaleRegressions(current, read.Scales).Select(p => $"{f.Relative}: {p}"));
            current = read.Scales;
        }

        Assert.NotNull(current);
        Assert.Equal(2, current!["SAR"]);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    // ---- self-tests: the core rules ----

    [Theory]
    [InlineData("CREATE TABLE t (id uuid, amount numeric(19,4) NOT NULL, currency char(3) NOT NULL);", "amount")]
    [InlineData("CREATE TABLE t (id uuid, total numeric(18, 2));", "total")]
    [InlineData("CREATE TABLE t (id uuid, price_total NUMERIC(19,4));", "price_total")]
    [InlineData("create table t (id uuid, net_amount numeric);", "net_amount")]
    [InlineData("CREATE TABLE t (id uuid, line_value numeric(19,4), currency char(3));", "line_value")]
    [InlineData("CREATE TABLE t (id uuid, debit numeric(19,4), credit numeric(19,4));", "debit")]
    [InlineData("CREATE TABLE t (\n  id uuid,\n  \"retention_balance\" decimal(19, 2)\n);", "retention_balance")]
    [InlineData("ALTER TABLE t ADD COLUMN paid_amount numeric(19,4);", "paid_amount")]
    [InlineData("ALTER TABLE t ADD COLUMN IF NOT EXISTS tax numeric(18,2) NOT NULL DEFAULT 0;", "tax")]
    [InlineData("ALTER TABLE t ALTER COLUMN amount TYPE numeric(19,4);", "amount")]
    [InlineData("ALTER TABLE t ALTER COLUMN cost SET DATA TYPE numeric(19, 4) USING cost::numeric(19,4);", "cost")]
    [InlineData("ALTER TABLE t ADD COLUMN advance_recovery_amount numeric(19,4), ADD COLUMN currency char(3);", "advance_recovery_amount")]
    [InlineData("ALTER TABLE t ADD settled_amount numeric(19,4);", "settled_amount")]
    [InlineData("ALTER TABLE t ADD CONSTRAINT c CHECK (x > 0), ADD COLUMN fee numeric(18,2);", "fee")]
    public void FF21_the_detector_names_an_amount_column_declared_as_numeric(string sql, string column) =>
        Assert.Contains(Offenders(sql), o => o.StartsWith(column + " ", StringComparison.Ordinal));

    [Theory]
    [InlineData("CREATE TABLE t (id uuid, amount money_amount NOT NULL, currency char(3) NOT NULL);")]
    [InlineData("CREATE TABLE t (id uuid, quantity numeric(19,6), unit_price numeric(19,6), currency char(3));")]
    [InlineData("CREATE TABLE t (id uuid, tax_rate numeric(9,4), currency char(3), amount money_amount);")]
    [InlineData("CREATE TABLE t (id uuid, fx_rate numeric(19,8), currency char(3));")]
    [InlineData("CREATE TABLE t (id uuid, retention_percent numeric(9,4));")]
    [InlineData("CREATE TABLE t (id uuid, hours numeric(9,2));")]
    [InlineData("CREATE TABLE t (id uuid, rent_days integer, budget_id uuid, fee_code text, is_paid boolean, budget_version integer, network_bytes bigint, parent_unit integer);")]
    [InlineData("CREATE DOMAIN money_amount AS numeric CONSTRAINT r CHECK (VALUE BETWEEN -1 AND 1);")]
    [InlineData("CREATE DOMAIN quantity_amount AS numeric CONSTRAINT q CHECK (VALUE = round(VALUE, 6));")]
    [InlineData("CREATE FUNCTION f(amount numeric, currency char(3)) RETURNS boolean LANGUAGE sql IMMUTABLE RETURN amount IS NULL;")]
    [InlineData("CREATE FUNCTION h() RETURNS trigger LANGUAGE plpgsql AS $$ DECLARE v numeric; BEGIN SELECT amount INTO v FROM t; RAISE EXCEPTION 'amount numeric(19,4) مبلغ'; RETURN NEW; END; $$;")]
    [InlineData("-- amount numeric(19,4) in a comment, مبلغ\nCREATE TABLE t (id uuid, amount money_amount, currency char(3));")]
    [InlineData("/* amount numeric(19,4) /* nested */ still a comment */ CREATE TABLE t (id uuid, amount money_amount);")]
    [InlineData("CREATE TABLE t (id uuid, note text DEFAULT 'amount numeric(19,4)', amount money_amount);")]
    [InlineData("ALTER TABLE t ALTER COLUMN amount TYPE money_amount, ADD CONSTRAINT c CHECK (amount_at_currency_scale(amount, currency));")]
    [InlineData("SELECT abs(amount)::numeric(19,4) FROM t;")]
    [InlineData("ALTER TABLE t ADD COLUMN step_no integer, ADD COLUMN quantity numeric(19,6);")]
    [InlineData("ALTER TABLE t ALTER amount SET DEFAULT 0, ALTER COLUMN amount DROP NOT NULL;")]
    [InlineData("ALTER TABLE t ENABLE ROW LEVEL SECURITY; ALTER TABLE t FORCE ROW LEVEL SECURITY; ALTER TABLE t OWNER TO x;")]
    [InlineData("CREATE TABLE t (id uuid, amount money_amount); ALTER TABLE t RENAME COLUMN amount TO net_amount; ALTER TABLE t RENAME TO t2;")]
    [InlineData("CREATE TYPE state AS ENUM ('a', 'b'); ALTER TYPE state ADD VALUE 'c';")]
    [InlineData("CREATE TRIGGER g BEFORE UPDATE ON t FOR EACH ROW WHEN (NEW.amount = 0) EXECUTE FUNCTION f(); CREATE TRIGGER h AFTER INSERT ON t EXECUTE PROCEDURE p();")]
    [InlineData("CREATE VIEW v AS SELECT amount, quantity::numeric(19,6) FROM t;")]
    public void FF21_the_detector_passes_money_amount_and_the_scales_of_quantities_prices_rates_and_non_columns(string sql) =>
        Assert.Empty(Offenders(sql));

    [Fact]
    public void FF21_a_currency_paired_numeric_at_two_or_four_decimals_fails_whatever_its_name()
    {
        Assert.Contains(Offenders("CREATE TABLE t (id uuid, gross numeric(19,4), currency char(3));"), o => o.StartsWith("gross ", StringComparison.Ordinal));
        Assert.Contains(Offenders("CREATE TABLE t (id uuid, score_x numeric(19,2), doc_currency char(3));"), o => o.StartsWith("score_x ", StringComparison.Ordinal));
        Assert.Empty(Offenders("CREATE TABLE t (id uuid, score_x numeric(19,2));"));
    }

    [Fact]
    public void FF21_a_table_that_has_a_currency_in_an_earlier_migration_pairs_a_column_added_now()
    {
        var model = new SchemaModel();
        Assert.Empty(Ff21Columns.Analyze("CREATE TABLE t (id uuid, currency char(3));", model, dynamicDdlAllowed: false));
        Assert.Contains(Ff21Columns.Analyze("ALTER TABLE t ADD COLUMN score_x numeric(19,2);", model, dynamicDdlAllowed: false), o => o.StartsWith("score_x ", StringComparison.Ordinal));
    }

    private static int Version(string relative) =>
        int.Parse(Path.GetFileName(relative).Split('_', 2)[0], System.Globalization.CultureInfo.InvariantCulture);

    private static IEnumerable<(string Relative, string Path)> MigrationFiles()
    {
        var root = Path.Combine(EstrAssemblies.RepoRoot, "database", "migrations");
        return Directory.EnumerateFiles(root, "*.sql", SearchOption.AllDirectories)
            .Select(p => (Path.GetRelativePath(root, p).Replace('\\', '/'), p));
    }
}
