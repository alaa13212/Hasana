using Hasana.Application.About;
using Hasana.Application.Database;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.About;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.DependencyInjection;

public static class ServiceCollectionExtensions
{
    private const string CONNECTION_STRING_NAME = "Hasana";

    /// <summary>
    ///     Registers the database, every Application interface Infrastructure implements and, when
    ///     <paramref name="shouldRunJobs" /> is set, the worker that runs queued jobs.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration, bool shouldRunJobs)
    {
        services.AddDbContext<HasanaDbContext>(options => HasanaDatabase.Configure(options,
            configuration.GetConnectionString(CONNECTION_STRING_NAME)
            ?? throw new InvalidOperationException($"Set the database connection string in ConnectionStrings__{CONNECTION_STRING_NAME}.")));
        services.AddScoped<IDatabaseMigrator, DatabaseMigrator>();
        services.AddScoped<IJobQueue, JobQueue>();
        services.AddScoped<IAboutService, AboutService>();
        if (!shouldRunJobs)
            return services;

        services.AddScoped<JobLeases>();
        services.AddHostedService<JobWorker>();
        return services;
    }
}
