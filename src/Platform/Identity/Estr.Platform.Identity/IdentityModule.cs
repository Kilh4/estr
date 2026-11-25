using Estr.Platform.Identity.Api;
using Estr.Platform.Identity.Application;
using Estr.Platform.Identity.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Platform.Identity;

public static class IdentityModule
{
    /// <summary>
    /// "Estr:Identity:Pbkdf2Iterations" sets the hashing cost; production keeps the default 600,000. Tests may lower it to stay fast;
    /// every stored hash carries its own count, so mixing is safe.
    /// </summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services)
    {
        services.AddSingleton<IPasswordHasher>(sp =>
        {
            var configured = sp.GetRequiredService<IConfiguration>().GetValue<int?>("Estr:Identity:Pbkdf2Iterations");
            return new Pbkdf2PasswordHasher(configured ?? Pbkdf2PasswordHasher.ProductionIterations);
        });
        services.AddSingleton(_ => CommonPasswordsFile.Load());
        services.AddSingleton<IIdentityStore, NpgsqlIdentityStore>();
        services.AddSingleton<Estr.Platform.Identity.Contracts.IUserDirectory, NpgsqlUserDirectory>();
        services.AddSingleton<LoginHandler>();
        services.AddSingleton<SessionAuthenticator>();
        services.AddSingleton<SessionsHandler>();
        services.AddSingleton<ChangePasswordHandler>();
        services.AddSingleton<CreateUserHandler>();
        return services;
    }

    public static IApplicationBuilder UseEstrSessions(this IApplicationBuilder app) => app.UseMiddleware<SessionMiddleware>();
}
