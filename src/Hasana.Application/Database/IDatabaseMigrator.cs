namespace Hasana.Application.Database;

public interface IDatabaseMigrator
{
    /// <summary>
    ///     Brings the database to this release's schema. Safe to call from several containers at once; refuses a
    ///     database whose schema is newer than this release knows. Turns PostgreSQL's JIT off for Hasana's role in it, unless a choice is saved there.
    /// </summary>
    Task MigrateAsync(CancellationToken cancellationToken);

    /// <summary>Throws when the database has migrations this release does not know, without migrating.</summary>
    Task RefuseNewerSchemaAsync(CancellationToken cancellationToken);
}
