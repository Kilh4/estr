namespace Estr.ArchitectureTests;

/// <summary>FF-24 over the repository (<see cref="SqlAndTextHazards"/>), and self-tests that prove each rule fires and that its allow marker works.</summary>
public sealed class SqlAndTextHazardsTests
{
    private static string Root => EstrAssemblies.RepoRoot;

    private static IEnumerable<string> Files(string folder, string pattern) =>
        Directory.EnumerateFiles(Path.Combine(Root, folder), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(d => d is "bin" or "obj" or "Generated" or "node_modules"));

    private static string Rel(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    [Fact]
    public void FF24_no_sql_or_text_hazard_in_the_database_scripts_or_the_csharp_sources()
    {
        var sql = Files("database", "*.sql").SelectMany(f => SqlAndTextHazards.CheckSql(Rel(f), File.ReadAllText(f)));
        var cs = Files("src", "*.cs").SelectMany(f => SqlAndTextHazards.CheckCSharp(Rel(f), File.ReadAllText(f)));
        var findings = sql.Concat(cs).Select(f => f.ToString()).ToList();
        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
    }

    [Fact]
    public void FF24_scans_a_real_amount_of_sql()
    {
        Assert.True(Files("database", "*.sql").Count() >= 20, "expected the migrations, invariants and preflights");
    }

    // ---- self-tests ----

    [Theory]
    [InlineData("DELETE FROM p WHERE a NOT IN (SELECT b FROM q)", "not-in-subquery")]
    [InlineData("SELECT * FROM t WHERE created_at BETWEEN @a AND @b", "between-time")]
    [InlineData("SELECT * FROM t WHERE t.valid_from BETWEEN @a AND @b", "between-time")]
    [InlineData("SELECT count(i.code) FROM t i", "count-column")]
    [InlineData("SELECT COUNT(DISTINCT user_id) FROM t", "count-column")]
    [InlineData("SELECT a FROM t UNION SELECT a FROM u", "union")]
    [InlineData("SELECT a FROM t ORDER BY requested_at DESC LIMIT 10", "order-unique")]
    [InlineData("SELECT a FROM t LIMIT 1", "order-unique")]
    public void FF24_flags_each_hazard(string sql, string rule) =>
        Assert.Contains(SqlAndTextHazards.CheckSql("x.sql", sql), f => f.Rule == rule);

    [Theory]
    [InlineData("DELETE FROM p WHERE NOT EXISTS (SELECT 1 FROM q WHERE q.b = p.a)")]
    [InlineData("SELECT * FROM t WHERE char_length(name) BETWEEN 1 AND 200")]
    [InlineData("SELECT * FROM t WHERE created_at >= @a AND created_at < @b")]
    [InlineData("SELECT count(*), count(1) FROM t")]
    [InlineData("SELECT a FROM t UNION ALL SELECT a FROM u")]
    [InlineData("SELECT a FROM t ORDER BY requested_at DESC, id DESC LIMIT 10")]
    [InlineData("SELECT a FROM audit_log ORDER BY seq DESC LIMIT @limit")]
    [InlineData("SELECT x FROM t JOIN LATERAL (SELECT v FROM w ORDER BY w.id LIMIT 1) z ON true ORDER BY t.id")]
    public void FF24_accepts_the_safe_forms(string sql) =>
        Assert.Empty(SqlAndTextHazards.CheckSql("x.sql", sql));

    [Fact]
    public void FF24_an_allow_marker_needs_the_rule_name_and_a_reason()
    {
        Assert.Empty(SqlAndTextHazards.CheckSql("x.sql", "SELECT count(i.code) -- estr-allow:count-column LEFT JOIN: rows with no item count 0\nFROM l LEFT JOIN i ON true"));
        Assert.NotEmpty(SqlAndTextHazards.CheckSql("x.sql", "SELECT count(i.code) -- estr-allow:count-column ok\nFROM l LEFT JOIN i ON true"));
        Assert.NotEmpty(SqlAndTextHazards.CheckSql("x.sql", "SELECT count(i.code) -- estr-allow:union the wrong rule name here\nFROM l"));
    }

    [Fact]
    public void FF24_reads_sql_inside_csharp_literals_and_ignores_csharp_code()
    {
        const string code = """
            class C
            {
                int N(System.Collections.Generic.List<int> xs) => xs.Count(x => x > 0) + xs.Count;
                string Q => $"SELECT {Cols} FROM approval_requests q WHERE q.tenant_id = @t ORDER BY q.requested_at DESC LIMIT @limit";
                const string Cols = "a";
            }
            """;
        var findings = SqlAndTextHazards.CheckCSharp("C.cs", code).ToList();
        Assert.Equal("order-unique", Assert.Single(findings).Rule);
        Assert.StartsWith("C.cs:4", findings[0].Where, StringComparison.Ordinal);
    }

    [Fact]
    public void FF24_flags_backslash_d_unless_ecmascript_or_marked()
    {
        Assert.Contains(SqlAndTextHazards.CheckCSharp("R.cs", """class R { bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d+$"); }"""), f => f.Rule == "digit-class");
        Assert.Empty(SqlAndTextHazards.CheckCSharp("R.cs", """class R { bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d+$", System.Text.RegularExpressions.RegexOptions.ECMAScript); }"""));
        Assert.Empty(SqlAndTextHazards.CheckCSharp("R.cs", """class R { bool M(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9]+$"); }"""));
    }
}
