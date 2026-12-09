using System.Text.RegularExpressions;

namespace Estr.ArchitectureTests.Ff21;

/// <summary>The statement and action shapes FF-21 reads. All run on lexed, lower-cased text: no comment, literal or body is left in it.</summary>
internal static partial class Ff21Columns
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.Singleline;

    [GeneratedRegex(@"\w*[^\u0000-\u007F]+\w*", Options)]
    private static partial Regex NonAscii();

    // EXECUTE FUNCTION / EXECUTE PROCEDURE in CREATE TRIGGER names a function; it builds no SQL.
    [GeneratedRegex(@"\bexecute\b(?!\s+(?:function|procedure)\b)|\bformat\s*\(", Options | RegexOptions.IgnoreCase)]
    private static partial Regex DynamicCall();

    [GeneratedRegex(@"\b(?:create|alter)\b", Options)]
    private static partial Regex BodyStatementStart();

    [GeneratedRegex(@"^create\s+schema\s+(?:if\s+not\s+exists\s+)?(?:(?!authorization\b)\w+)?(?:\s*authorization\s+\w+)?", Options)]
    private static partial Regex CreateSchema();

    [GeneratedRegex(@"(?=\b(?:create|grant)\b)", Options)]
    private static partial Regex SchemaElement();

    [GeneratedRegex(@"^(?:create\s+(?:or\s+replace\s+)?materialized\s+view|alter\s+materialized\s+view|create\s+foreign\s+table|alter\s+foreign\s+table|import\s+foreign\s+schema)\b", Options)]
    private static partial Regex Refused();

    [GeneratedRegex(@"^create\s+domain\s+(?:if\s+not\s+exists\s+)?(?:\w+\.)?(?<name>\w+)\s+(?:as\s+)?(?<type>.+)$", Options)]
    private static partial Regex CreateDomain();

    [GeneratedRegex(@"^create\s+type\s+(?:\w+\.)?(?<name>\w+)", Options)]
    private static partial Regex CreateType();

    [GeneratedRegex(@"^as\s+enum\b", Options)]
    private static partial Regex EnumType();

    [GeneratedRegex(@"^as\s+range\s*\(", Options)]
    private static partial Regex RangeType();

    [GeneratedRegex(@"^(?<key>\w+)\s*=\s*(?<value>.+)$", Options)]
    private static partial Regex RangeOption();

    [GeneratedRegex(@"\breferences\s+(?:\w+\.)?(?<parent>\w+)", Options)]
    private static partial Regex References();

    [GeneratedRegex(@"^as\s*\(", Options)]
    private static partial Regex CompositeOpen();

    [GeneratedRegex(@"^alter\s+type\s+(?:\w+\.)?(?<name>\w+)", Options)]
    private static partial Regex AlterType();

    [GeneratedRegex(@"^create\s+(?:(?:global|local)\s+)?(?:(?:temp|temporary|unlogged)\s+)?table\s+(?:if\s+not\s+exists\s+)?(?:\w+\.)?(?<name>\w+)", Options)]
    private static partial Regex CreateTable();

    [GeneratedRegex(@"^of\s+(?<source>[\w.]+)", Options)]
    private static partial Regex TableOf();

    [GeneratedRegex(@"^partition\s+of\b", Options)]
    private static partial Regex PartitionOf();

    [GeneratedRegex(@"^\s*(?:with\s*\([^)]*\)\s*)?as\s*(?:\(|select\b|values\b|table\b|with\b|execute\b)", Options)]
    private static partial Regex AsQuery();

    [GeneratedRegex(@"^(?:constraint|primary|unique|check|foreign|exclude)\b", Options)]
    private static partial Regex TableConstraint();

    [GeneratedRegex(@"^like\s+(?<source>[\w.]+)", Options)]
    private static partial Regex Like();

    [GeneratedRegex(@"^(?<name>\w+)\s+(?<rest>\S.*)$", Options)]
    private static partial Regex ColumnDefinition();

    [GeneratedRegex(@"^alter\s+table\s+(?:if\s+exists\s+)?(?:only\s+)?(?:\w+\.)?(?<name>\w+)\s*\*?", Options)]
    private static partial Regex AlterTable();

    [GeneratedRegex(@"^alter\s+table\b", Options)]
    private static partial Regex AlterTableAny();

    [GeneratedRegex(@"^add\s+(?:column\s+)?(?:if\s+not\s+exists\s+)?(?<name>\w+)\s+(?<rest>\S.*)$", Options)]
    private static partial Regex AddColumn();

    [GeneratedRegex(@"^alter\s+(?:column\s+)?(?<name>\w+)\s+(?:set\s+data\s+)?type\s+(?<rest>\S.*)$", Options)]
    private static partial Regex AlterColumnType();

    [GeneratedRegex(@"^rename\s+(?:column\s+)?(?<from>\w+)\s+to\s+(?<to>\w+)$", Options)]
    private static partial Regex RenameColumn();

    [GeneratedRegex(@"^drop\s+(?!constraint\b)(?:column\s+)?(?:if\s+exists\s+)?(?<name>\w+)(?:\s+(?:cascade|restrict))?$", Options)]
    private static partial Regex DropColumn();

    [GeneratedRegex(@"^rename\s+to\s+(?<to>\w+)$", Options)]
    private static partial Regex RenameTo();

    [GeneratedRegex(@"^(?:add\s+(?:constraint|primary|unique|check|foreign|exclude)\b|alter\s+(?:column\s+)?\w+\s+(?:set|drop|add|reset|restart|options)\b|alter\s+constraint\b|drop\s+constraint\b|rename\s+constraint\b|validate\s+constraint\b|(?:enable|disable)\b|(?:no\s+)?force\s+row\s+level\s+security$|owner\s+to\b|set\s+(?:schema|tablespace|logged|unlogged|access\s+method|without)\b|set\s*\(|reset\s*\(|cluster\s+on\b|(?:attach|detach)\s+partition\b|(?:no\s+)?inherit\b|(?:not\s+)?of\b|replica\s+identity\b)", Options)]
    private static partial Regex HarmlessTableAction();

    [GeneratedRegex(@"^add\s+attribute\s+(?<name>\w+)\s+(?<rest>\S.*)$", Options)]
    private static partial Regex AddAttribute();

    [GeneratedRegex(@"^alter\s+attribute\s+(?<name>\w+)\s+(?:set\s+data\s+)?type\s+(?<rest>\S.*)$", Options)]
    private static partial Regex AlterAttributeType();

    [GeneratedRegex(@"^rename\s+attribute\s+(?<from>\w+)\s+to\s+(?<to>\w+)(?:\s+(?:cascade|restrict))?$", Options)]
    private static partial Regex RenameAttribute();

    [GeneratedRegex(@"^drop\s+attribute\s+(?:if\s+exists\s+)?(?<name>\w+)(?:\s+(?:cascade|restrict))?$", Options)]
    private static partial Regex DropAttribute();

    [GeneratedRegex(@"^(?:add\s+value\b|rename\s+value\b|owner\s+to\b|set\s+schema\b)", Options)]
    private static partial Regex HarmlessTypeAction();

    [GeneratedRegex(@"^create\s+(?:or\s+replace\s+)?(?:(?:temp|temporary)\s+)?(?:recursive\s+)?view\b", Options)]
    private static partial Regex View();

    [GeneratedRegex(@"(?:::\s*|\bas\s+)(?<type>(?:\w+\s*\.\s*)?(?:double\s+precision|numeric|decimal|dec|real|float[48]?|money)(?![\w])(?:\s*\(\s*\d+\s*(?:,\s*-?\d+\s*)?\))?)", Options)]
    private static partial Regex CastTarget();

    [GeneratedRegex(@"^(?:with\b.*?\)\s*)?select\b(?:(?!\bfrom\b).)*?\binto\s+(?:(?:temp|temporary|unlogged)\s+)?(?:table\s+)?\w+", Options)]
    private static partial Regex SelectInto();
}
