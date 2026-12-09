using Hasana.Application.About;
using Hasana.Application.Database;
using Hasana.Application.Jobs;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.About;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Setup;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private const string CONNECTION_STRING_NAME = "Hasana";

    /// <summary>The name every container of an install shares, so each reads the session cookies the others seal.</summary>
    private const string DATA_PROTECTION_APPLICATION = "Hasana";

    /// <summary>
    ///     Registers the database, every Application interface Infrastructure implements and, when
    ///     <paramref name="shouldRunJobs" /> is set, the worker that runs queued jobs. Requests have no session until
    ///     the host registers its own <see cref="ICurrentSession" />.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool shouldRunJobs)
    {
        services.AddDbContext<HasanaDbContext>(options => HasanaDatabase.Configure(options,
            configuration.GetConnectionString(CONNECTION_STRING_NAME)
            ?? throw new InvalidOperationException($"Set the database connection string in ConnectionStrings__{CONNECTION_STRING_NAME}.")));
        services.AddDataProtection().SetApplicationName(DATA_PROTECTION_APPLICATION).PersistKeysToDbContext<HasanaDbContext>();
        services.AddScoped<IDatabaseMigrator, DatabaseMigrator>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddScoped<IAboutService, AboutService>();
        services.AddScoped<IPasswordHasher<Person>, PasswordHasher<Person>>();
        services.TryAddScoped<ICurrentSession, NoSession>();
        services.AddScoped<ISetupService, SetupService>();
        services.AddScoped<ISignInService, SignInService>();
        if (!shouldRunJobs)
            return services;

        services.AddScoped<JobLeases>();
        services.AddHostedService<JobWorker>();
        return services;
    }
}
