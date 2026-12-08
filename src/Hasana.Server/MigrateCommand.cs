using Hasana.Application.Database;
using Hasana.Infrastructure.DependencyInjection;

namespace Hasana.Server;

/// <summary>
///     <c>migrate</c>: applies pending migrations and exits, for installs that turn automatic migration off. Builds no
///     web host, so it serves nothing and runs no jobs.
/// </summary>
internal static class MigrateCommand
{
    public const string NAME = "migrate";

    public static async Task RunAsync(string[] args)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
        ServiceCollection services = new();
        services.AddLogging(logging => logging.AddSimpleConsole()
            .AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning));
        services.AddInfrastructure(configuration);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDatabaseMigrator>().MigrateAsync(CancellationToken.None);
    }
}
