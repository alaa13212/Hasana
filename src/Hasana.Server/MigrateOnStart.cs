using Hasana.Application.Database;

namespace Hasana.Server;

/// <summary>
///     Migrates before the server takes requests, or with automatic migration off only checks the schema; a failure,
///     such as a newer schema, stops the start.
/// </summary>
internal sealed class MigrateOnStart(IServiceScopeFactory scopes, IConfiguration configuration) : IHostedService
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
