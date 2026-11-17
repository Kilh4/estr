using Estr.Persistence;
using Npgsql;

// Usage (password never on the command line: it comes from environment variables):
//   Estr.Migrator apply         --connection "Host=..;Database=..;Username=.." --app-role estr_app --app-password-env ESTR_APP_DB_PASSWORD
//   Estr.Migrator create-tenant --connection ".." --app-role estr_app --code shabeel --host shabeel.localhost --name "شبيل العربية"
//   Estr.Migrator verify        --connection ".."
// The owner password is read from PGPASSWORD (or the variable named by --owner-password-env).
var command = args.Length > 0 ? args[0] : "help";
var options = new Dictionary<string, string>(StringComparer.Ordinal);
for (var i = 1; i + 1 < args.Length; i += 2)
{
    options[args[i].TrimStart('-')] = args[i + 1];
}

string Option(string name, string? fallback = null) =>
    options.TryGetValue(name, out var v) ? v : fallback ?? throw new ArgumentException($"--{name} is required for '{command}'.");

if (command is "help" or "--help")
{
    Console.WriteLine("commands: apply | create-tenant | verify");
    return 0;
}

var csb = new NpgsqlConnectionStringBuilder(Option("connection", Environment.GetEnvironmentVariable("ESTR_MIGRATOR_CONNECTION")));
if (string.IsNullOrEmpty(csb.Password))
{
    csb.Password = Environment.GetEnvironmentVariable(Option("owner-password-env", "PGPASSWORD"));
}

await using var admin = NpgsqlDataSource.Create(csb.ConnectionString);
var migrator = new SchemaMigrator(admin);
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

switch (command)
{
    case "apply":
    {
        var role = Option("app-role");
        var password = Environment.GetEnvironmentVariable(Option("app-password-env", "ESTR_APP_DB_PASSWORD"))
            ?? throw new InvalidOperationException("The application role password environment variable is not set.");
        await SchemaMigrator.EnsureApplicationRoleAsync(admin, role, password, cts.Token);
        await migrator.ApplyAsync(role, Console.Out, cts.Token);
        Console.WriteLine("apply: done");
        return 0;
    }

    case "create-tenant":
    {
        var tenant = await migrator.CreateTenantAsync(Option("code"), Option("host"), Option("name"), Option("app-role"), Console.Out, cts.Token);
        Console.WriteLine($"create-tenant: {tenant.Code} {tenant.Id}");
        return 0;
    }

    case "verify":
    {
        var findings = await migrator.VerifyAsync(cts.Token);
        foreach (var f in findings)
        {
            Console.WriteLine($"FAIL {f.Area} {f.Subject}: {f.Problem}");
        }

        Console.WriteLine(findings.Count == 0 ? "verify: ok (migrations, RLS, audit chains)" : $"verify: {findings.Count} finding(s)");
        return findings.Count == 0 ? 0 : 1;
    }

    default:
        Console.Error.WriteLine($"unknown command '{command}'");
        return 2;
}
