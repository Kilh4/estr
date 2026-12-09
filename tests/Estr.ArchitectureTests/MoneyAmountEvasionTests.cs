using Estr.ArchitectureTests.Ff21;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-21 self-tests from the two independent reviews (2026-12-01): every evasion they found must be named, the one false positive
/// must pass, and the rules on the money definitions (money_amount, currency_scale) hold on samples. See MoneyAmountColumnTests.
/// </summary>
public sealed class MoneyAmountEvasionTests
{
    private static IReadOnlyList<string> Offenders(string sql, bool dynamicSqlAllowed = false) => MoneyAmountColumnTests.Offenders(sql, dynamicSqlAllowed);

    // ---- first review: W1..W6 ----

    [Theory]
    // W1: a comment or quote opener inside a string literal must not hide what follows it.
    [InlineData("CREATE TABLE t (id uuid, note text DEFAULT '--', amount numeric(19,4));", "amount")]
    [InlineData("CREATE TABLE t (note text DEFAULT '/*', amount numeric(19,4), other text DEFAULT '*/');", "amount")]
    [InlineData("CREATE TABLE t (note text DEFAULT E'it\\'s -- here', amount numeric(19,4));", "amount")]
    [InlineData("CREATE TABLE t (note text DEFAULT '$$', amount numeric(19,4), other text DEFAULT '$$');", "amount")]
    // W2: COLUMN is optional in ALTER and ADD; ONLY and IF EXISTS may precede the table.
    [InlineData("ALTER TABLE t ALTER amount TYPE numeric(19,4);", "amount")]
    [InlineData("ALTER TABLE ONLY t ALTER amount SET DATA TYPE numeric(19,4);", "amount")]
    [InlineData("ALTER TABLE IF EXISTS ONLY t ADD amount numeric(19,4);", "amount")]
    // W3: other spellings of numeric, and quoted identifiers.
    [InlineData("CREATE TABLE t (id uuid, amount dec(19,4));", "amount")]
    [InlineData("CREATE TABLE t (id uuid, amount pg_catalog.numeric(19,4));", "amount")]
    [InlineData("CREATE TABLE t (id uuid, \"Amount\" numeric(19,4));", "amount")]
    [InlineData("CREATE TABLE t (id uuid, \"net amount\" numeric(19,4));", "net_amount")]
    [InlineData("CREATE TABLE t (id uuid, \"Total\" NUMERIC (19 , 4));", "total")]
    // W4: only the final word makes a name non-money.
    [InlineData("CREATE TABLE t (id uuid, overtime_hours_cost numeric(19,4));", "overtime_hours_cost")]
    [InlineData("CREATE TABLE t (id uuid, rental_days_amount numeric(18,2));", "rental_days_amount")]
    // W5: floating point, money, integers and other domains for money, domains with a scale, composites, CTAS, SELECT INTO,
    // temporary tables, DDL in a body, and EXECUTE or format().
    [InlineData("CREATE TABLE t (id uuid, amount double precision);", "amount")]
    [InlineData("CREATE TABLE t (id uuid, amount real);", "amount")]
    [InlineData("CREATE TABLE t (id uuid, amount float8);", "amount")]
    [InlineData("CREATE TABLE t (id uuid, hours float);", "hours")]
    [InlineData("CREATE TABLE t (id uuid, amount money);", "amount")]
    [InlineData("CREATE TABLE t (id uuid, amount_halalas bigint);", "amount_halalas")]
    [InlineData("CREATE TABLE t (id uuid, amount quantity_amount);", "amount")]
    [InlineData("CREATE DOMAIN amount4 AS numeric(19,4);", "amount4")]
    [InlineData("CREATE DOMAIN approx AS double precision;", "approx")]
    [InlineData("CREATE TYPE line AS (amount numeric(19,4), currency char(3));", "amount")]
    [InlineData("CREATE TABLE t2 AS SELECT 1::numeric(19,4) AS amount;", "CREATE TABLE AS")]
    [InlineData("SELECT 1::numeric(19,4) AS amount INTO t2 FROM t;", "SELECT INTO")]
    [InlineData("CREATE TEMP TABLE t (amount numeric(19,4));", "amount")]
    [InlineData("CREATE GLOBAL TEMPORARY TABLE t (amount numeric(19,4));", "amount")]
    [InlineData("CREATE UNLOGGED TABLE IF NOT EXISTS t (amount numeric(19,4));", "amount")]
    [InlineData("CREATE FUNCTION g() RETURNS void LANGUAGE plpgsql AS $$ BEGIN CREATE TABLE x (amount numeric(19,4)); END; $$;", "amount")]
    [InlineData("DO $$ BEGIN EXECUTE 'ALTER TABLE t ADD COLUMN amount numeric(19,4)'; END $$;", "EXECUTE")]
    [InlineData("DO $do$ BEGIN EXECUTE format('CREATE TABLE %I (x int)', 't'); END $do$;", "EXECUTE")]
    [InlineData("DO $$ BEGIN PERFORM 1; EXECUTE 'SELECT 1'; END $$;", "EXECUTE")]
    // W6: more money words.
    [InlineData("CREATE TABLE t (id uuid, amt numeric(19,4));", "amt")]
    [InlineData("CREATE TABLE t (id uuid, salary numeric(19,2));", "salary")]
    [InlineData("CREATE TABLE t (id uuid, daily_wage numeric(19,2));", "daily_wage")]
    [InlineData("CREATE TABLE t (id uuid, revenue numeric(19,2));", "revenue")]
    [InlineData("CREATE TABLE t (id uuid, budget numeric(19,2));", "budget")]
    [InlineData("CREATE TABLE t (id uuid, monthly_rent numeric(19,2));", "monthly_rent")]
    [InlineData("CREATE TABLE t (id uuid, fee numeric(19,2));", "fee")]
    [InlineData("CREATE TABLE t (id uuid, price numeric(19,4));", "price")]
    public void FF21_every_evasion_found_by_the_first_review_is_named(string sql, string marker) =>
        Assert.Contains(Offenders(sql), o => o.Contains(marker, StringComparison.Ordinal));

    // ---- second review: probes E1..E14, FF-21 fails closed ----

    [Theory]
    [InlineData("E1", "CREATE TABLE \"line-items\" (id uuid, amount numeric(19,4));", "amount")]
    [InlineData("E2", "ALTER TABLE \"line-items\" ADD COLUMN total numeric(19,4);", "total")]
    [InlineData("E3", "CREATE TABLE t (id uuid, \"net-amount\" numeric(19,4));", "net_amount")]
    [InlineData("E4", "CREATE TABLE t (id uuid, \"NetAmount\" numeric(19,4));", "net_amount")]
    [InlineData("E5", "CREATE TABLE t (id uuid, amount$sar numeric(19,4));", "amount_sar")]
    [InlineData("E6", "CREATE TABLE t (id uuid, x numeric(19,4)); ALTER TABLE t RENAME COLUMN x TO amount;", "amount")]
    [InlineData("E7", "CREATE TABLE t (id uuid, score_x numeric(19,2)); ALTER TABLE t ADD COLUMN currency char(3);", "score_x")]
    [InlineData("E8", "CREATE TYPE line AS (id uuid); ALTER TYPE line ADD ATTRIBUTE amount numeric(19,4);", "amount")]
    [InlineData("E9", "DO $$ BEGIN EXECUTE 'AL' || 'TER TABLE t ADD COLUMN amount numeric(19,4)'; END $$;", "EXECUTE")]
    [InlineData("E10", "CREATE SCHEMA s CREATE TABLE t (id uuid, amount numeric(19,4));", "amount")]
    [InlineData("E11", "CREATE TABLE t (id uuid, amount numeric(19,4) DEFAULT 0 NOT NULL);", "amount")]
    [InlineData("E12", "CREATE MATERIALIZED VIEW v AS SELECT sum(amount)::numeric(19,4) AS total FROM t;", "MATERIALIZED VIEW")]
    [InlineData("E14", "CREATE TABLE t (id uuid, \"المبلغ\" numeric(19,4));", "non-ASCII")]
    public void FF21_every_probe_of_the_second_review_is_named(string probe, string sql, string marker) =>
        Assert.True(Offenders(sql).Any(o => o.Contains(marker, StringComparison.Ordinal)), probe + ": " + string.Join(" | ", Offenders(sql)));

    [Fact]
    public void FF21_E13_money_amount_under_a_schema_qualifier_is_money_amount() =>
        Assert.Empty(Offenders("CREATE TABLE t (id uuid, amount tenant.money_amount, currency char(3)); ALTER TABLE t ALTER COLUMN amount TYPE public.money_amount;"));

    [Theory]
    [InlineData("CREATE TABLE t (id uuid, amount numeric(19,4) GENERATED ALWAYS AS (1) STORED, + bad);", "cannot read column definition")]
    [InlineData("ALTER TABLE t FROBNICATE amount;", "cannot read the action")]
    [InlineData("ALTER TABLE t ADD amount;", "cannot read the action")]
    [InlineData("CREATE TABLE t (id uuid, amount (19,4));", "cannot read the type")]
    [InlineData("CREATE TYPE money_box;", "cannot read CREATE TYPE")]
    [InlineData("CREATE TABLE t (LIKE some_old_table INCLUDING ALL);", "copies the columns")]
    [InlineData("ALTER TABLE t RENAME COLUMN x TO amount;", "renamed to amount")]
    [InlineData("CREATE VIEW v AS SELECT amount::numeric(19,2) AS a, x::float8 FROM t;", "view casts")]
    [InlineData("CREATE FOREIGN TABLE f (amount numeric(19,4)) SERVER s;", "FOREIGN TABLE")]
    [InlineData("CREATE TABLE مبالغ (id uuid);", "non-ASCII")]
    public void FF21_what_it_cannot_read_is_an_offender_not_skipped(string sql, string marker) =>
        Assert.True(Offenders(sql).Any(o => o.Contains(marker, StringComparison.Ordinal)), string.Join(" | ", Offenders(sql)));

    // ---- follow-ups of the approving review: N2..N6 ----

    [Theory]
    // N6: a range (and its multirange) over binary floating point, money or a scaled numeric, and everything built on it.
    [InlineData("CREATE TYPE fr AS RANGE (subtype = float8); CREATE TABLE t (band fr);", "range type fr")]
    [InlineData("CREATE TYPE fr AS RANGE (subtype = float8); CREATE TABLE t (band fr);", "band fr on t")]
    [InlineData("CREATE TYPE floatrange AS RANGE (subtype = double precision); CREATE TABLE t (bands floatmultirange);", "bands floatmultirange")]
    [InlineData("CREATE TYPE fr AS RANGE (subtype = real, multirange_type_name = frs); CREATE TABLE t (b frs[]);", "b frs on t")]
    [InlineData("CREATE TYPE fr AS RANGE (subtype = float4); ALTER TABLE t ADD COLUMN band fr;", "band fr on t")]
    [InlineData("CREATE TYPE mr AS RANGE (subtype = money);", "range type mr")]
    [InlineData("CREATE TYPE pr AS RANGE (subtype = numeric(19,4));", "range type pr")]
    [InlineData("CREATE TYPE fr AS RANGE (subtype = float8); CREATE DOMAIN d AS fr; CREATE TABLE t (x d);", "domain d over fr")]
    [InlineData("CREATE TYPE fr AS RANGE (subtype = float8); CREATE DOMAIN d AS fr; CREATE TABLE t (x d);", "x d on t")]
    [InlineData("CREATE DOMAIN amount4 AS numeric(19,4); CREATE TYPE ar AS RANGE (subtype = amount4);", "range type ar")]
    [InlineData("CREATE TYPE r AS RANGE (canonical = f);", "cannot read the subtype")]
    // N2/N3: more money words.
    [InlineData("CREATE TABLE t (id uuid, contract_sum numeric(19,2));", "contract_sum")]
    [InlineData("CREATE TABLE t (id uuid, outstanding numeric(19,2));", "outstanding")]
    [InlineData("CREATE TABLE t (id uuid, amount_owed numeric(19,2));", "amount_owed")]
    [InlineData("CREATE TABLE t (id uuid, retainage numeric(19,2));", "retainage")]
    [InlineData("CREATE TABLE t (id uuid, retention numeric(19,2));", "retention")]
    [InlineData("CREATE TABLE t (id uuid, line_extension numeric(19,2));", "line_extension")]
    [InlineData("CREATE TABLE t (id uuid, subtotal numeric(19,2));", "subtotal")]
    [InlineData("CREATE TABLE t (id uuid, balance numeric(19,2));", "balance")]
    [InlineData("CREATE TABLE t (id uuid, totaloutstanding numeric(19,2));", "totaloutstanding")]
    // N4: a currency on the parent pairs the child, through a column FK, a table FK, an added FK, or two levels.
    [InlineData("CREATE TABLE inv (id uuid PRIMARY KEY, currency char(3)); CREATE TABLE inv_lines (id uuid, inv_id uuid REFERENCES inv (id), line_x numeric(19,2));", "line_x")]
    [InlineData("CREATE TABLE inv (id uuid PRIMARY KEY, currency char(3)); CREATE TABLE inv_lines (id uuid, inv_id uuid, line_x numeric(19,2), FOREIGN KEY (inv_id) REFERENCES inv (id));", "line_x")]
    [InlineData("CREATE TABLE inv (id uuid PRIMARY KEY, currency char(3)); CREATE TABLE inv_lines (id uuid, inv_id uuid, line_x numeric(19,2)); ALTER TABLE inv_lines ADD CONSTRAINT f FOREIGN KEY (inv_id) REFERENCES public.inv (id);", "line_x")]
    [InlineData("CREATE TABLE inv (id uuid PRIMARY KEY, currency char(3)); CREATE TABLE l (id uuid PRIMARY KEY, inv_id uuid REFERENCES inv); CREATE TABLE s (l_id uuid REFERENCES l, part_x numeric(19,4));", "part_x")]
    // N5: money held as an integer of minor units.
    [InlineData("CREATE TABLE t (id uuid, cents bigint);", "cents")]
    [InlineData("CREATE TABLE t (id uuid, price_minor_units bigint);", "price_minor_units")]
    [InlineData("CREATE TABLE t (id uuid, fils integer);", "fils")]
    [InlineData("CREATE TABLE t (id uuid, halalas int8);", "halalas")]
    [InlineData("CREATE TABLE t (id uuid, total_piastres bigint);", "total_piastres")]
    [InlineData("CREATE TABLE t (id uuid, minor_units integer);", "minor_units")]
    public void FF21_every_follow_up_of_the_approving_review_is_named(string sql, string marker) =>
        Assert.True(Offenders(sql).Any(o => o.Contains(marker, StringComparison.Ordinal)), marker + ": " + string.Join(" | ", Offenders(sql)));

    [Theory]
    [InlineData("CREATE TYPE tsr AS RANGE (subtype = timestamptz); CREATE TYPE nr AS RANGE (subtype = numeric); CREATE TABLE t (span tsr, band nr, spans tsmultirange);")]
    [InlineData("CREATE TABLE inv (id uuid PRIMARY KEY, currency char(3)); CREATE TABLE inv_lines (id uuid, inv_id uuid REFERENCES inv (id), quantity numeric(19,6), unit_price numeric(19,6), weight_kg numeric(9,2), length_m numeric(9,3), line_no integer, amount money_amount, tax_rate numeric(9,4));")]
    [InlineData("CREATE TABLE t (id uuid, phone_extension text, file_extension text, sum_count integer, outstanding_days integer, consumer_id uuid, network_bytes bigint, summary text);")]
    [InlineData("CREATE TABLE p (id uuid PRIMARY KEY); CREATE TABLE c (p_id uuid REFERENCES p, hours numeric(9,2), score_x numeric(19,2));")]
    public void FF21_the_follow_ups_keep_the_false_positive_samples_green(string sql) =>
        Assert.Empty(Offenders(sql));

    [Fact]
    public void FF21_an_allow_listed_migration_may_use_execute_but_its_static_columns_are_still_checked()
    {
        const string sql = "DO $$ BEGIN EXECUTE 'CREATE INDEX i ON t (x)'; END $$; CREATE TABLE t (amount numeric(19,4));";
        Assert.DoesNotContain(Offenders(sql, dynamicSqlAllowed: true), o => o.StartsWith("EXECUTE", StringComparison.Ordinal));
        Assert.Contains(Offenders(sql, dynamicSqlAllowed: true), o => o.StartsWith("amount ", StringComparison.Ordinal));
    }

    [Fact]
    public void FF21_quoted_identifiers_become_safe_words()
    {
        Assert.Equal("net_amount", Ff21Lexer.SafeWord("NetAmount"));
        Assert.Equal("net_amount", Ff21Lexer.SafeWord("net-amount"));
        Assert.Equal("vat_amount", Ff21Lexer.SafeWord("VATAmount"));
        Assert.Equal("line_items", Ff21Lexer.SafeWord("line items"));
        Assert.Equal("المبلغ", Ff21Lexer.SafeWord("المبلغ"));
    }

    // ---- the money definitions (ADR-039 W7) ----

    [Theory]
    [InlineData("ALTER DOMAIN money_amount DROP CONSTRAINT money_amount_scale;")]
    [InlineData("alter domain public.money_amount add constraint x check (VALUE > 0);")]
    [InlineData("DROP DOMAIN IF EXISTS money_amount CASCADE;")]
    [InlineData("DROP DOMAIN a, money_amount;")]
    [InlineData("ALTER TYPE money_amount RENAME TO m2;")]
    [InlineData("ALTER DOMAIN other_amount RENAME TO money_amount;")]
    [InlineData("CREATE OR REPLACE FUNCTION currency_scale(code char(3)) RETURNS integer LANGUAGE sql IMMUTABLE RETURN CASE code WHEN 'SAR' THEN 2 WHEN 'USD' THEN 2 END;")]
    [InlineData("DROP FUNCTION currency_scale(char);")]
    [InlineData("DROP FUNCTION f(int), currency_scale(char);")]
    [InlineData("ALTER FUNCTION currency_scale(char) RENAME TO old_scale;")]
    [InlineData("DO $$ BEGIN EXECUTE 'ALTER DOMAIN money_amount DROP CONSTRAINT money_amount_range'; END $$;")]
    public void FF21_changing_money_amount_or_currency_scale_is_recognised_so_it_needs_a_preflight(string sql) =>
        Assert.True(Ff21Definitions.TouchesMoneyDefinitions(sql));

    [Theory]
    [InlineData("CREATE TABLE t (amount money_amount, currency char(3));")]
    [InlineData("CREATE TYPE line AS (amount money_amount, currency char(3));")]
    [InlineData("-- ALTER DOMAIN money_amount in a comment\nSELECT currency_scale('SAR');")]
    [InlineData("SELECT 'CREATE OR REPLACE FUNCTION currency_scale';")]
    public void FF21_using_money_amount_or_currency_scale_is_not_changing_them(string sql) =>
        Assert.False(Ff21Definitions.TouchesMoneyDefinitions(sql));

    [Fact]
    public void FF21_a_preflight_must_read_every_money_table()
    {
        string[] tables = ["approval_requests", "general_requests"];
        Assert.Empty(Ff21Definitions.PreflightCoverage("SELECT 1 FROM approval_requests q JOIN general_requests g ON true WHERE q.currency <> 'SAR'", tables));
        Assert.Equal(["general_requests"], Ff21Definitions.PreflightCoverage("SELECT 1 FROM approval_requests WHERE currency <> 'SAR'", tables));
        Assert.Equal(["general_requests", "the currency column"], Ff21Definitions.PreflightCoverage("-- general_requests\nSELECT 1 FROM approval_requests", tables));
        Assert.Equal(["approval_route_steps", "approval_requests", "approval_request_steps", "general_requests"],
            Ff21Definitions.MoneyTables(File.ReadAllText(Path.Combine(EstrAssemblies.RepoRoot, "database", "migrations", "tenant", "0013_workflow_money_currency_scale.sql"))));
    }

    [Fact]
    public void FF21_a_new_currency_scale_keeps_every_currency_with_the_same_or_a_higher_scale()
    {
        var before = Ff21Definitions.CurrencyScales("CREATE FUNCTION currency_scale(code char(3)) RETURNS integer LANGUAGE sql IMMUTABLE STRICT RETURN CASE code WHEN 'SAR' THEN 2 END;");
        Assert.Empty(before.Problems);
        Assert.Equal(new Dictionary<string, int> { ["SAR"] = 2 }, before.Scales);
        var added = Ff21Definitions.CurrencyScales("CREATE OR REPLACE FUNCTION currency_scale(code char(3)) RETURNS integer LANGUAGE sql IMMUTABLE RETURN CASE code WHEN 'SAR' THEN 2 WHEN 'KWD' THEN 3 END;").Scales;
        Assert.Empty(Ff21Definitions.ScaleRegressions(before.Scales, added));
        Assert.Empty(Ff21Definitions.ScaleRegressions(before.Scales, new Dictionary<string, int> { ["SAR"] = 3 }));
        Assert.Equal(["SAR is removed (it had scale 2)"], Ff21Definitions.ScaleRegressions(added, new Dictionary<string, int> { ["KWD"] = 3 }));
        Assert.Equal(["KWD scale lowered from 3 to 2"], Ff21Definitions.ScaleRegressions(added, new Dictionary<string, int> { ["SAR"] = 2, ["KWD"] = 2 }));
        Assert.Equal(new Dictionary<string, int> { ["SAR"] = 2 },
            Ff21Definitions.CurrencyScales(File.ReadAllText(Path.Combine(EstrAssemblies.RepoRoot, "database", "migrations", "tenant", "0013_workflow_money_currency_scale.sql"))).Scales);
    }

    [Theory]
    [InlineData("RETURN CASE code WHEN 'SAR' THEN 2 WHEN 'SAR' THEN 3 END;", "SAR is given twice")]
    [InlineData("RETURN CASE code WHEN 'sar' THEN 2 END;", "currency literal 'sar' must be three upper-case letters")]
    [InlineData("RETURN CASE code WHEN 'SAR' THEN 2 ELSE 2 END;", "ELSE gives every other currency a scale")]
    [InlineData("RETURN (SELECT s FROM scales WHERE c = code);", "currency_scale must be written as CASE code WHEN")]
    public void FF21_an_unreadable_currency_scale_is_a_named_problem_never_a_crash(string body, string problem)
    {
        var read = Ff21Definitions.CurrencyScales("CREATE OR REPLACE FUNCTION currency_scale(code char(3)) RETURNS integer LANGUAGE sql IMMUTABLE " + body);
        Assert.Contains(read.Problems, p => p.StartsWith(problem, StringComparison.Ordinal));
    }
}
