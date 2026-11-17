using Estr.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Estr.Persistence;

public static class PersistenceServices
{
    /// <summary>
    /// Registers the application data source. The connection string comes from configuration "ConnectionStrings:App" without a
    /// password; the password comes from the environment variable named by "Estr:Database:PasswordEnv" (default ESTR_APP_DB_PASSWORD).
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
                var envName = config["Estr:Database:PasswordEnv"] ?? "ESTR_APP_DB_PASSWORD";
                builder.Password = Environment.GetEnvironmentVariable(envName);
            }

            builder.ApplicationName ??= "estr";
            return new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
        });
        services.AddSingleton<TenantDirectory>();
        services.AddSingleton<IUnitOfWorkFactory, NpgsqlUnitOfWorkFactory>();
        services.AddSingleton<IOutboxSink, LoggingOutboxSink>();
        services.AddSingleton<OutboxDispatcher>();
        return services;
    }
}
