using Hasana.Application.Database;

namespace Hasana.Server;

/// <summary>
///     Migrates the database before the server starts, or with automatic migration off only refuses a schema newer
///     than this release.
/// </summary>
internal sealed class PrepareDatabaseOnStart(IServiceScopeFactory scopes, IConfiguration configuration) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IDatabaseMigrator migrator = scope.ServiceProvider.GetRequiredService<IDatabaseMigrator>();
        if (InstallConfiguration.ShouldMigrateOnStart(configuration))
            await migrator.MigrateAsync(cancellationToken);
        else
            await migrator.RefuseNewerSchemaAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
