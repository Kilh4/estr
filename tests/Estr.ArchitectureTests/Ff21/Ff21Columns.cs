using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests.Ff21;

/// <summary>
/// FF-21's column rules, failing closed: every statement that can create or change a column, attribute or domain is read, and a
/// part of one that cannot be read is itself an offender, never skipped. See <c>MoneyAmountColumnTests</c> for the full list.
/// </summary>
internal static partial class Ff21Columns
{
    private const string UseMoneyAmount = "use money_amount for money (ADR-039)";

    private sealed record ColumnEvent(string Table, string Column, SqlType Type);

    private sealed class Walk(SchemaModel model, bool dynamicDdlAllowed)
    {
        public SchemaModel Model { get; } = model;

        public bool DynamicDdlAllowed { get; } = dynamicDdlAllowed;

        public List<string> Found { get; } = [];

        public List<ColumnEvent> Events { get; } = [];
    }

    /// <summary>Offenders of one script read against <paramref name="model"/> (what earlier migrations declared), which it updates.</summary>
    public static IReadOnlyList<string> Analyze(string sql, SchemaModel model, bool dynamicDdlAllowed)
    {
        ArgumentNullException.ThrowIfNull(model);
        var walk = new Walk(model, dynamicDdlAllowed);
        Read(sql, inBody: false, walk);

        // Currency pairing is by table over the whole migration: a currency column added later in the file pairs earlier amounts.
        foreach (var e in walk.Events)
        {
            if (ColumnProblem(e.Column, e.Type, walk.Model.HasCurrency(e.Table)) is { } why)
            {
                walk.Found.Add($"{e.Column} {e.Type.Text} on {e.Table} ({why}): {UseMoneyAmount}");
            }
        }

        return walk.Found;
    }

    private static void Read(string sql, bool inBody, Walk walk)
    {
        var lexed = Ff21Lexer.Lex(sql, keepLiterals: false);
        foreach (Match m in NonAscii().Matches(lexed.Plain))
        {
            walk.Found.Add($"non-ASCII identifier '{m.Value}': identifiers are English (AGENTS.md); name it in English");
        }

        if (!walk.DynamicDdlAllowed && DynamicCall().IsMatch(lexed.Plain))
        {
            walk.Found.Add("EXECUTE or format() in a migration: SQL built at run time cannot be checked; write it plainly (unroll loops, such as the RLS loop), or allow-list the migration with a reason");
        }

        // PostgreSQL folds unquoted names to lower case; quoted ones are already safe lower-case words (Ff21Lexer).
        foreach (var statement in lexed.Plain.ToLowerInvariant().Split(';').Select(s => s.Trim()).Where(s => s.Length > 0))
        {
            var start = inBody ? BodyStatementStart().Match(statement) : null;
            if (!inBody || start is { Success: true })
            {
                Statement(start is { Success: true } ? statement[start.Index..] : statement, inBody, walk);
            }
        }

        foreach (var body in lexed.Bodies)
        {
            Read(body, inBody: true, walk);
        }
    }

    private static void Statement(string s, bool inBody, Walk walk)
    {
        if (CreateSchema().Match(s) is { Success: true } schema)
        {
            foreach (var element in SchemaElement().Split(s[(schema.Index + schema.Length)..]).Where(e => e.Trim().Length > 0))
            {
                Statement(element.Trim(), inBody, walk);
            }
        }
        else if (Refused().Match(s) is { Success: true } refused)
        {
            walk.Found.Add($"{refused.Value.ToUpperInvariant()}: its column types are implicit or outside the migrations, so FF-21 cannot check them; declare a table with money_amount columns");
        }
        else if (CreateDomain().Match(s) is { Success: true } domain)
        {
            Domain(domain.Groups["name"].Value, domain.Groups["type"].Value, walk);
        }
        else if (CreateType().Match(s) is { Success: true } type)
        {
            CreateTypeStatement(type.Groups["name"].Value, s[(type.Index + type.Length)..], walk);
        }
        else if (AlterType().Match(s) is { Success: true } alterType)
        {
            Actions(alterType.Groups["name"].Value, s[(alterType.Index + alterType.Length)..], walk, typeAttributes: true);
        }
        else if (CreateTable().Match(s) is { Success: true } table)
        {
            CreateTableStatement(table.Groups["name"].Value, s[(table.Index + table.Length)..], walk);
        }
        else if (AlterTable().Match(s) is { Success: true } alter)
        {
            Actions(alter.Groups["name"].Value, s[(alter.Index + alter.Length)..], walk, typeAttributes: false);
        }
        else if (AlterTableAny().IsMatch(s))
        {
            walk.Found.Add($"cannot read ALTER TABLE '{Short(s)}': write it as ALTER TABLE [IF EXISTS] [ONLY] name action, …");
        }
        else if (View().IsMatch(s))
        {
            Casts(s, "view", walk);
        }
        else if (!inBody && SelectInto().IsMatch(s))
        {
            walk.Found.Add("SELECT INTO creates a table whose column types are implicit: create the table with money_amount columns, then INSERT … SELECT");
        }
    }

    private static void CreateTableStatement(string table, string rest, Walk walk)
    {
        var trimmed = rest.TrimStart();
        if (TableOf().Match(trimmed) is { Success: true } of)
        {
            Copy(of.Groups["source"].Value, table, walk);
            return;
        }

        if (PartitionOf().IsMatch(trimmed))
        {
            return;
        }

        if (!trimmed.StartsWith('('))
        {
            walk.Found.Add(AsQuery().IsMatch(trimmed)
                ? "CREATE TABLE AS: its column types are implicit, so FF-21 cannot check them; declare the columns (money_amount for money) and INSERT … SELECT"
                : $"cannot read CREATE TABLE {table} '{Short(trimmed)}'");
            return;
        }

        var close = Sql.MatchingParen(trimmed, 0);
        if (close < trimmed.Length && AsQuery().IsMatch(trimmed[(close + 1)..]))
        {
            walk.Found.Add("CREATE TABLE AS: its column types are implicit, so FF-21 cannot check them; declare the columns (money_amount for money) and INSERT … SELECT");
            return;
        }

        foreach (var element in Sql.Group(trimmed, 0))
        {
            Element(table, element, walk);
        }
    }

    private static void CreateTypeStatement(string name, string rest, Walk walk)
    {
        var trimmed = rest.TrimStart();
        if (EnumType().IsMatch(trimmed))
        {
            return;
        }

        if (RangeType().IsMatch(trimmed))
        {
            Range(name, Sql.Group(trimmed, 0), walk);
            return;
        }

        if (!CompositeOpen().IsMatch(trimmed))
        {
            walk.Found.Add($"cannot read CREATE TYPE {name} '{Short(trimmed)}': only AS (…), AS ENUM and AS RANGE are read");
            return;
        }

        foreach (var element in Sql.Group(trimmed, 0))
        {
            Element(name, element, walk);
        }
    }

    /// <summary>
    /// A range type (and the multirange PostgreSQL makes with it) is judged by its subtype: over binary floating point, money, or
    /// numeric with a scale it is refused, and so is every column, attribute or domain that later uses it.
    /// </summary>
    private static void Range(string name, IReadOnlyList<string> options, Walk walk)
    {
        var settings = options.Select(o => RangeOption().Match(o.Trim())).Where(m => m.Success)
            .ToDictionary(m => m.Groups["key"].Value, m => m.Groups["value"].Value.Trim(), StringComparer.Ordinal);
        if (!settings.TryGetValue("subtype", out var subtype))
        {
            walk.Found.Add($"cannot read the subtype of range type {name}");
            return;
        }

        if (ElementProblem(SqlType.Parse(subtype), walk.Model) is not { } why)
        {
            return;
        }

        var multirange = settings.TryGetValue("multirange_type_name", out var m) ? Sql.Unqualified(m)
            : name.Contains("range", StringComparison.Ordinal) ? name.Replace("range", "multirange", StringComparison.Ordinal) : name + "_multirange";
        walk.Found.Add($"range type {name} (and multirange {multirange}) over {subtype}: {why}");
        walk.Model.Forbid(name, $"range over {subtype}: {why}");
        walk.Model.Forbid(multirange, $"multirange over {subtype}: {why}");
    }

    /// <summary>Why a type may not hold or carry an element of money; null when it may.</summary>
    private static string? ElementProblem(SqlType type, SchemaModel model) => type.Kind switch
    {
        TypeKind.Float => "binary floating point is forbidden (ADR-039)",
        TypeKind.Money => "the money type is forbidden (ADR-039)",
        TypeKind.Numeric when type.HasModifier => "a precision or scale rounds before any check (ADR-039)",
        TypeKind.Domain when model.ForbiddenReason(type.Text) is { } reason => $"{type.Text} is a {reason}",
        _ => null,
    };

    /// <summary>Foreign keys in a column definition, a table constraint or an ALTER action: the child is paired with its parents' currency.</summary>
    private static void Parents(string table, string text, Walk walk)
    {
        foreach (Match m in References().Matches(text))
        {
            walk.Model.AddParent(table, m.Groups["parent"].Value);
        }
    }

    /// <summary>A column-list element: a table constraint, LIKE, or "name type …"; anything else is an offender.</summary>
    private static void Element(string table, string element, Walk walk)
    {
        var e = element.Trim();
        Parents(table, e, walk);
        if (e.Length == 0 || TableConstraint().IsMatch(e))
        {
            return;
        }

        if (Like().Match(e) is { Success: true } like)
        {
            Copy(like.Groups["source"].Value, table, walk);
        }
        else if (ColumnDefinition().Match(e) is { Success: true } column)
        {
            Column(table, column.Groups["name"].Value, column.Groups["rest"].Value, walk);
        }
        else
        {
            walk.Found.Add($"cannot read column definition '{Short(e)}' of {table}");
        }
    }

    private static void Column(string table, string name, string typeText, Walk walk)
    {
        var type = SqlType.Parse(typeText);
        if (type.Kind == TypeKind.Unreadable)
        {
            walk.Found.Add($"cannot read the type of {name} on {table} '{Short(typeText)}'");
            return;
        }

        if (walk.Model.ForbiddenReason(type.Text) is { } reason)
        {
            walk.Found.Add($"{name.ToLowerInvariant()} {type.Text} on {table}: {type.Text} is a {reason}");
        }

        walk.Model.Set(table, name.ToLowerInvariant(), type);
        walk.Events.Add(new ColumnEvent(table, name.ToLowerInvariant(), type));
    }

    private static void Copy(string source, string table, Walk walk)
    {
        var from = Sql.Unqualified(source);
        if (!walk.Model.Knows(from))
        {
            walk.Found.Add($"{table} copies the columns of {from}, which no migration FF-21 read declares; declare the columns");
            return;
        }

        foreach (var (column, type) in walk.Model.Columns(from).ToList())
        {
            walk.Model.Set(table, column, type);
            walk.Events.Add(new ColumnEvent(table, column, type));
        }
    }

    private static void Actions(string target, string rest, Walk walk, bool typeAttributes)
    {
        foreach (var raw in Sql.SplitTopLevel(rest))
        {
            var action = raw.Trim();
            if (action.Length > 0 && !Action(target, action, walk, typeAttributes))
            {
                walk.Found.Add($"cannot read the action '{Short(action)}' of ALTER {(typeAttributes ? "TYPE" : "TABLE")} {target}; FF-21 refuses what it cannot read");
            }
        }
    }

    private static bool Action(string target, string action, Walk walk, bool typeAttributes)
    {
        Parents(target, action, walk);
        if ((typeAttributes ? AddAttribute() : AddColumn()).Match(action) is { Success: true } add && !TableConstraint().IsMatch(add.Groups["name"].Value))
        {
            Column(target, add.Groups["name"].Value, add.Groups["rest"].Value, walk);
            return true;
        }

        if ((typeAttributes ? AlterAttributeType() : AlterColumnType()).Match(action) is { Success: true } alter)
        {
            Column(target, alter.Groups["name"].Value, alter.Groups["rest"].Value, walk);
            return true;
        }

        if ((typeAttributes ? RenameAttribute() : RenameColumn()).Match(action) is { Success: true } rename)
        {
            Rename(target, rename.Groups["from"].Value.ToLowerInvariant(), rename.Groups["to"].Value.ToLowerInvariant(), walk);
            return true;
        }

        if ((typeAttributes ? DropAttribute() : DropColumn()).Match(action) is { Success: true } drop)
        {
            walk.Model.Drop(target, drop.Groups["name"].Value.ToLowerInvariant());
            return true;
        }

        if (RenameTo().Match(action) is { Success: true } to)
        {
            walk.Model.RenameTable(target, to.Groups["to"].Value.ToLowerInvariant());
            return true;
        }

        return (typeAttributes ? HarmlessTypeAction() : HarmlessTableAction()).IsMatch(action);
    }

    /// <summary>A renamed column keeps its type; the new name is judged with it. An unknown type under a money-like name is refused.</summary>
    private static void Rename(string table, string from, string to, Walk walk)
    {
        var type = walk.Model.TypeOf(table, from);
        walk.Model.RenameColumn(table, from, to);
        if (type is not null)
        {
            walk.Events.Add(new ColumnEvent(table, to, type));
        }
        else if (MoneyNames.IsMoney(to))
        {
            walk.Found.Add($"{from} renamed to {to} on {table}, a money-like name, but no migration FF-21 read declares its type; change it to money_amount in the same migration");
        }
    }

    private static void Domain(string name, string baseType, Walk walk)
    {
        var type = SqlType.Parse(baseType);
        if (type.Kind == TypeKind.Domain && walk.Model.ForbiddenReason(type.Text) is { } reason)
        {
            walk.Found.Add($"domain {name} over {type.Text}: {type.Text} is a {reason}");
            walk.Model.Forbid(name, $"domain over {type.Text}");
        }
        else if (type.Kind is TypeKind.Float or TypeKind.Money)
        {
            walk.Found.Add($"domain {name} over {type.Text}: binary floating point and money are forbidden (ADR-039)");
            walk.Model.Forbid(name, $"domain over {type.Text}");
        }
        else if (type.Kind == TypeKind.Numeric && type.HasModifier)
        {
            walk.Found.Add($"domain {name} over {type.Text}: a precision or scale rounds before its checks; build it over plain numeric with checks, as money_amount is (ADR-039)");
            walk.Model.Forbid(name, $"domain over {type.Text}");
        }
        else if (type.Kind == TypeKind.Unreadable)
        {
            walk.Found.Add($"cannot read the base type of domain {name}");
        }
    }

    /// <summary>A view must not reshape money: a cast to binary floating point or money, or to numeric at a scale other than 6 or 8, is refused.</summary>
    private static void Casts(string statement, string what, Walk walk)
    {
        foreach (Match m in CastTarget().Matches(statement))
        {
            var type = SqlType.Parse(m.Groups["type"].Value);
            if (type.Kind is TypeKind.Float or TypeKind.Money || (type.Kind == TypeKind.Numeric && type.Scale is not (6 or 8)))
            {
                walk.Found.Add($"{what} casts to {type.Text}: a view must not reshape money; select the money_amount column as it is, or cast to money_amount");
            }
        }
    }

    private static string? ColumnProblem(string name, SqlType type, bool currencyPaired)
    {
        if (type.Kind is TypeKind.Float or TypeKind.Money)
        {
            return type.Kind == TypeKind.Float ? "binary floating point is forbidden in any column" : "the money type is forbidden";
        }

        var money = MoneyNames.IsMoney(name);
        var paired = currencyPaired && !MoneyNames.IsNonMoneyFinal(MoneyNames.Words(name)[^1]);
        return type.Kind switch
        {
            TypeKind.Numeric when type.Scale is 6 or 8 => null,
            TypeKind.Numeric when money || paired => money ? "money-like name" : "currency-paired",
            TypeKind.Integer when money => "money-like name stored as an integer",
            TypeKind.Domain when money => "money-like name on another domain",
            _ => null,
        };
    }

    private static string Short(string text) => text.Length <= 60 ? text.Trim() : text[..60].Trim() + "…";
}
