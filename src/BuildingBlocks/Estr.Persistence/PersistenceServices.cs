using Estr.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Estr.Persistence;

public static class PersistenceServices
{
    /// <summary>The file that holds the application role password (a Compose/Kubernetes secret mounted read-only). Preferred source.</summary>
    public const string PasswordFileSetting = "Estr:Database:PasswordFile";

    /// <summary>Development fallback only: the name of an environment variable holding the password (default ESTR_APP_DB_PASSWORD).</summary>
    public const string PasswordEnvSetting = "Estr:Database:PasswordEnv";

    /// <summary>
    /// Registers the application data source. The connection string comes from configuration "ConnectionStrings:App" without a
    /// password; the password comes from the file named by <see cref="PasswordFileSetting"/> when set, otherwise (developer machine)
    /// from the environment variable named by <see cref="PasswordEnvSetting"/>.
    /// </summary>
    public static IServiceCollection AddEstrPersistence(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var raw = config.GetConnectionString("App")
                ?? throw new InvalidOperationException("ConnectionStrings:App is not configured.");
            var builder = new NpgsqlConnectionStringBuilder(raw);
            if (string.IsNullOrEmpty(builder.Password))
            {
                builder.Password = ResolvePassword(config);
            }

            builder.ApplicationName ??= "estr";
            return new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
        });
        services.AddSingleton<TenantDirectory>();
        services.AddSingleton<IUnitOfWorkFactory, NpgsqlUnitOfWorkFactory>();
        services.AddSingleton<IOutboxSink, LoggingOutboxSink>();
        services.AddSingleton<OutboxDispatcher>();
        services.TryAddSingleton<IWorkerPulse, NullWorkerPulse>();
        return services;
    }

    /// <summary>The password from the secret file (preferred) or the development environment variable; null when neither is set.</summary>
    public static string? ResolvePassword(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration[PasswordFileSetting] is { Length: > 0 } file)
        {
            return SecretFile.Read(file, PasswordFileSetting);
        }

        return Environment.GetEnvironmentVariable(configuration[PasswordEnvSetting] ?? "ESTR_APP_DB_PASSWORD");
    }
}

/// <summary>Reads a one-line secret from a mounted file. The content is never logged; a missing or empty file stops the host with a message that names the setting.</summary>
public static class SecretFile
{
    public static string Read(string path, string setting)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"الإعداد {setting} يشير إلى الملف '{path}' ولا يمكن قراءته ({ex.GetType().Name}). تأكد من تركيب السر للحاوية وصلاحية قراءته ثم أعد التشغيل.", ex);
        }

        var secret = text.TrimEnd('\r', '\n');
        return secret.Length > 0 && !secret.Contains('\n', StringComparison.Ordinal)
            ? secret
            : throw new InvalidOperationException($"الملف '{path}' (الإعداد {setting}) فارغ أو فيه أكثر من سطر. اكتب السر في سطر واحد (deploy/compose/make-secrets) ثم أعد التشغيل.");
    }
}
