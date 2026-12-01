using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Npgsql;

namespace Estr.Persistence;

/// <summary>
/// How the migrator behaves on a live database. <see cref="LockTimeout"/> bounds how long one statement of a migration waits
/// for a table lock (PostgreSQL <c>lock_timeout</c>, set for the migration's transaction only): a busy API or Worker makes the
/// migration fail fast with a clear message instead of hanging and queueing every other query behind its lock request.
/// </summary>
public sealed record MigratorOptions(TimeSpan LockTimeout)
{
    /// <summary>Five seconds: long enough for ordinary short transactions to finish, short enough not to stall the API.</summary>
    public static readonly MigratorOptions Default = new(TimeSpan.FromSeconds(5));

    /// <summary>Environment variable that overrides the default (seconds, 1..3600), read by Estr.Migrator; --lock-timeout wins over it.</summary>
    public const string LockTimeoutVariable = "ESTR_MIGRATOR_LOCK_TIMEOUT";

    /// <summary>Whole seconds 1..3600 ("15"); anything else is refused so a typo never means "wait forever".</summary>
    public static MigratorOptions FromSeconds(string text) =>
        TryFromSeconds(text, out var options)
            ? options
            : throw new ArgumentException($"The lock timeout must be whole seconds from 1 to 3600, not '{text}'.", nameof(text));

    /// <summary>The non-throwing form for a command line: false (and no options) for anything but whole seconds 1..3600.</summary>
    public static bool TryFromSeconds(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out MigratorOptions? options)
    {
        options = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s is >= 1 and <= 3600
            ? new MigratorOptions(TimeSpan.FromSeconds(s))
            : null;
        return options is not null;
    }

    internal string Setting => (LockTimeout.Ticks / TimeSpan.TicksPerMillisecond).ToString(CultureInfo.InvariantCulture) + "ms";
}

/// <summary>A row a pending migration cannot take, named by a preflight query before the migration runs.</summary>
public sealed record PreflightOffender(string Table, string Column, string Row, string Value);

/// <summary>
/// A migration of one schema failed, so its whole transaction was rolled back: nothing of that schema changed (schemas migrated
/// before it in the same run stay migrated). <see cref="OperatorMessage"/> is Arabic and says what to do;
/// <see cref="TechnicalDetail"/> carries the SQLSTATE, the table and column, and any offending rows.
/// </summary>
public sealed class MigrationFailedException : InvalidOperationException
{
    public MigrationFailedException(string schema, string migration, string? sqlState, string operatorMessage, string technicalDetail, IReadOnlyList<PreflightOffender> offenders, Exception? inner)
        : base(operatorMessage + Environment.NewLine + technicalDetail, inner)
    {
        Schema = schema;
        Migration = migration;
        SqlState = sqlState;
        OperatorMessage = operatorMessage;
        TechnicalDetail = technicalDetail;
        Offenders = offenders;
    }

    public MigrationFailedException()
        : this(string.Empty, string.Empty, null, string.Empty, string.Empty, [], null)
    {
    }

    public MigrationFailedException(string message)
        : this(string.Empty, string.Empty, null, message, string.Empty, [], null)
    {
    }

    public MigrationFailedException(string message, Exception innerException)
        : this(string.Empty, string.Empty, null, message, string.Empty, [], innerException)
    {
    }

    public string Schema { get; }

    public string Migration { get; }

    /// <summary>The PostgreSQL error code, or "preflight" when a preflight named offending rows and nothing was run.</summary>
    public string? SqlState { get; }

    public string OperatorMessage { get; }

    public string TechnicalDetail { get; }

    public IReadOnlyList<PreflightOffender> Offenders { get; }

    internal static MigrationFailedException Preflight(string schema, string migration, IReadOnlyList<PreflightOffender> offenders)
    {
        var first = offenders[0];
        var message = $"لم يُطبَّق الترحيل {migration} على المخطط {schema}: {offenders.Count} سجل لا يقبله، أولها في الجدول {first.Table} العمود {first.Column} (السجل {first.Row}، القيمة {first.Value}). "
            + "صحّح هذه السجلات أو انقلها بقرار مكتوب، ثم شغّل apply من جديد. لم يتغير شيء في هذا المخطط.";
        return new MigrationFailedException(schema, migration, "preflight", message, Describe(offenders), offenders, null);
    }

    internal static MigrationFailedException From(string schema, string migration, PostgresException e, MigratorOptions options)
    {
        var seconds = (options.LockTimeout.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture);
        var message = e.SqlState switch
        {
            PostgresErrorCodes.LockNotAvailable =>
                $"انتظر الترحيل {migration} قفلًا على جدول في المخطط {schema} أكثر من {seconds} ثانية، لأن خدمة أخرى (API أو Worker) تستعمله. "
                + $"أوقف الخدمات أو أعد المحاولة في وقت أهدأ، أو زد المهلة بـ --lock-timeout أو {MigratorOptions.LockTimeoutVariable}. لم يتغير شيء في هذا المخطط.",
            PostgresErrorCodes.NumericValueOutOfRange =>
                $"مبلغ في المخطط {schema} أكبر مما يتسع له العمود الجديد في الترحيل {migration}، فأُلغي الترحيل كله ولم يتغير شيء في المخطط. "
                + "شغّل الأمر preflight لمعرفة السجلات بأسمائها، وصحّحها بقرار مكتوب، ثم شغّل apply من جديد.",
            _ => $"تعذّر تطبيق الترحيل {migration} على المخطط {schema}، فأُلغيت معاملته كلها ولم يتغير شيء فيه. راجع التفاصيل التقنية أدناه وصحّح السبب، ثم شغّل apply من جديد.",
        };
        var detail = $"SQLSTATE {e.SqlState}: {e.MessageText}; schema {schema}; migration {migration}; table {e.TableName ?? "-"}; column {e.ColumnName ?? "-"}; constraint {e.ConstraintName ?? "-"}; where {e.Where ?? "-"}";
        return new MigrationFailedException(schema, migration, e.SqlState, message, detail, [], e);
    }

    private static string Describe(IReadOnlyList<PreflightOffender> offenders)
    {
        var sb = new StringBuilder("offending rows (table.column row = value):");
        foreach (var o in offenders.Take(50))
        {
            sb.Append(Environment.NewLine).Append("  ").Append(o.Table).Append('.').Append(o.Column).Append(' ').Append(o.Row).Append(" = ").Append(o.Value);
        }

        return offenders.Count > 50 ? sb.Append(Environment.NewLine).Append("  … and ").Append(offenders.Count - 50).Append(" more").ToString() : sb.ToString();
    }
}

/// <summary>
/// Read-only checks that run before a migration (<c>database/preflights/{scope}/NNNN_*.sql</c>, same number as the migration).
/// A preflight is a SELECT whose rows (table, column, row, value) are rows the migration cannot take. Its first line,
/// <c>-- after: NNNN</c>, is the oldest schema version the query is valid on, so the read-only <c>preflight</c> command
/// can run it ahead of the migrations before it.
/// </summary>
public static partial class MigrationPreflight
{
    private static readonly Assembly Self = typeof(MigrationPreflight).Assembly;

    public sealed record Check(int Version, int After, string Sql);

    public static Check? For(string scope, int version)
    {
        var prefix = $"preflights/{scope}/{version:D4}_";
        var name = Self.GetManifestResourceNames().FirstOrDefault(n => n.Replace('\\', '/').StartsWith(prefix, StringComparison.Ordinal));
        if (name is null)
        {
            return null;
        }

        using var stream = Self.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var sql = reader.ReadToEnd().TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal);
        var header = AfterHeader().Match(sql);
        return header.Success
            ? new Check(version, int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture), sql)
            : throw new InvalidOperationException($"Preflight '{name}' must start with '-- after: NNNN'.");
    }

    /// <summary>Runs the check in the caller's transaction (search path and tenant already set); reads only.</summary>
    public static async Task<IReadOnlyList<PreflightOffender>> RunAsync(NpgsqlConnection connection, NpgsqlTransaction tx, Check check, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(check);
        await using var cmd = new NpgsqlCommand(check.Sql, connection, tx);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<PreflightOffender>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new PreflightOffender(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? "NULL" : r.GetString(3)));
        }

        return list;
    }

    [GeneratedRegex(@"\A-- after: ([0-9]{4})\n", RegexOptions.CultureInvariant)]
    private static partial Regex AfterHeader();
}
