namespace Hasana.Application.Database;

public interface IDatabaseMigrator
{
    /// <summary>
    ///     Brings the database to this release's schema. Safe to call from several containers at once; refuses a
    ///     database whose schema is newer than this release knows.
    /// </summary>
    Task MigrateAsync(CancellationToken cancellationToken);
}
