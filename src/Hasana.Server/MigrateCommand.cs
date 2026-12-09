using Hasana.Application.Database;
using Hasana.Infrastructure.DependencyInjection;

namespace Hasana.Server;

/// <summary>The <c>migrate</c> command: applies pending migrations and exits.</summary>
internal static class MigrateCommand
{
    public const string NAME = "migrate";

    /// <summary>Migrates the database and returns the process exit code.</summary>
    public static async Task<int> RunAsync(string[] args)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddInfrastructure(builder.Configuration, shouldRunJobs: false);
        using IHost host = builder.Build();
        ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(MigrateCommand));
        try
        {
            await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IDatabaseMigrator>().MigrateAsync(CancellationToken.None);
            logger.LogInformation("Migrate command brought the database schema up to date");
            return ExitCodes.SUCCESS;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Migrate command could not migrate the database");
            return ExitCodes.FAILURE;
        }
    }
}
