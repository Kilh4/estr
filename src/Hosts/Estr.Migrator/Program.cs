using Estr.Persistence;
using Estr.Platform.Access.Application;
using Estr.Platform.Access.Infrastructure;
using Estr.Platform.Identity.Application;
using Estr.Platform.Identity.Infrastructure;
using Npgsql;

// Usage (password never on the command line: it comes from environment variables):
//   Estr.Migrator apply         --connection "Host=..;Database=..;Username=.." --app-role estr_app --app-password-env ESTR_APP_DB_PASSWORD
//   Estr.Migrator create-tenant --connection ".." --app-role estr_app --code shabeel --host shabeel.localhost --name "شبيل العربية"
//   Estr.Migrator verify        --connection ".."
//   Estr.Migrator create-user   --connection ".." --code shabeel --username admin --name "مدير النظام" --password-env ESTR_DEV_ADMIN_PASSWORD
//   Estr.Migrator grant-role    --connection ".." --code shabeel --username admin --role system_administrator
//   Estr.Migrator audit-key-new --out key.pem --public-out key.pub.pem          (no database needed)
//   Estr.Migrator audit-anchor  --connection ".." --anchors <dir> --anchor-key key.pem
//   Estr.Migrator verify        --connection ".." [--anchors <dir> --anchor-key key.pem|key.pub.pem]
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
    Console.WriteLine("commands: apply | create-tenant | create-user | grant-role | audit-key-new | audit-anchor | verify");
    return 0;
}

if (command == "audit-key-new")
{
    // A new anchor signing key (ADR-020). Refuses to overwrite: replacing a key would orphan every anchor it signed.
    using var key = AuditAnchorKey.Create();
    await using (var priv = new FileStream(Option("out"), FileMode.CreateNew, FileAccess.Write))
    await using (var w = new StreamWriter(priv))
    {
        await w.WriteAsync(key.ExportPrivatePem());
    }

    if (options.TryGetValue("public-out", out var pub))
    {
        await using var pubStream = new FileStream(pub, FileMode.CreateNew, FileAccess.Write);
        await using var w = new StreamWriter(pubStream);
        await w.WriteAsync(key.ExportPublicPem());
    }

    Console.WriteLine($"audit-key-new: key {key.KeyId} written to {Option("out")}");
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

    case "create-user":
    {
        var tenants = new TenantDirectory(admin);
        var tenant = (await tenants.ListAsync(cts.Token)).SingleOrDefault(t => t.Code == Option("code"))
            ?? throw new InvalidOperationException($"No tenant with code '{Option("code")}'.");
        var password = Environment.GetEnvironmentVariable(Option("password-env"))
            ?? throw new InvalidOperationException("The password environment variable is not set.");
        var handler = new CreateUserHandler(new NpgsqlUnitOfWorkFactory(admin, tenants, TimeProvider.System), new NpgsqlIdentityStore(),
            new Pbkdf2PasswordHasher(Pbkdf2PasswordHasher.ProductionIterations), TimeProvider.System, CommonPasswordsFile.Load());
        var context = new IdentityContext(tenant.Id, "system:migrator", "migrator:create-user");
        var id = await handler.HandleAsync(context, new CreateUser(Option("username"), Option("name"), password), cts.Token);
        Console.WriteLine($"create-user: {Option("username")} {id}");
        return 0;
    }

    case "grant-role":
    {
        // Bootstrap only: gives a role at the head office as the migrator (a system actor), outside the no-escalation rule.
        // Running it again for a role the user already holds there changes nothing.
        var tenants = new TenantDirectory(admin);
        var tenant = (await tenants.ListAsync(cts.Token)).SingleOrDefault(t => t.Code == Option("code"))
            ?? throw new InvalidOperationException($"No tenant with code '{Option("code")}'.");
        var commands = new AccessCommands(new NpgsqlUnitOfWorkFactory(admin, tenants, TimeProvider.System), new NpgsqlAccessStore(), new NpgsqlUserDirectory(), TimeProvider.System);
        var granted = await commands.BootstrapAsync(new IdentityContext(tenant.Id, "system:migrator", "migrator:grant-role"), Option("username"), Option("role"), cts.Token);
        Console.WriteLine($"grant-role: {Option("username")} {Option("role")} at head office: {(granted ? "granted" : "already held")}");
        return 0;
    }

    case "audit-anchor":
    {
        using var key = AuditAnchorKey.FromPemFile(Option("anchor-key"));
        var findings = await migrator.VerifyAnchorsAsync(new AuditAnchorDirectory(Option("anchors")), key, anchorWhenClean: true, DateTime.SpecifyKind(TimeProvider.System.GetUtcNow().UtcDateTime, DateTimeKind.Utc), Console.Out, cts.Token);
        foreach (var f in findings)
        {
            Console.WriteLine($"FAIL {f.Area} {f.Subject}: {f.Problem}");
        }

        Console.WriteLine(findings.Count == 0 ? "audit-anchor: ok" : $"audit-anchor: {findings.Count} finding(s)");
        return findings.Count == 0 ? 0 : 1;
    }

    case "verify":
    {
        var findings = (await migrator.VerifyAsync(cts.Token)).ToList();
        var anchored = options.ContainsKey("anchors");
        if (anchored)
        {
            using var key = AuditAnchorKey.FromPemFile(Option("anchor-key"));
            findings.AddRange(await migrator.VerifyAnchorsAsync(new AuditAnchorDirectory(Option("anchors")), key, anchorWhenClean: false, default, TextWriter.Null, cts.Token));
        }

        foreach (var f in findings)
        {
            Console.WriteLine($"FAIL {f.Area} {f.Subject}: {f.Problem}");
        }

        Console.WriteLine(findings.Count == 0 ? $"verify: ok (migrations, RLS, audit chains, invariants{(anchored ? ", anchors" : string.Empty)})" : $"verify: {findings.Count} finding(s)");
        return findings.Count == 0 ? 0 : 1;
    }

    default:
        Console.Error.WriteLine($"unknown command '{command}'");
        return 2;
}
