using System.Globalization;
using Hasana.Demo.Data;
using Hasana.Demo.Seeding;

namespace Hasana.Demo.Stores;

/// <summary>Backs up, restores and resets the demo site's database and files while the site is not running.</summary>
internal sealed class DemoKeeper(DemoSettings settings, ILoggerFactory loggers)
{
    /// <summary>What the names of all backups start with.</summary>
    public const string BACKUP_PREFIX = "backup_";

    private const string STAMP_FORMAT = "yyyyMMdd_HHmmss";

    /// <summary>How many backups are kept; an older one goes when a new one is made.</summary>
    private const int MAX_BACKUPS = 10;

    /// <summary>The database a reset fills before it takes the site's place.</summary>
    private const string NEXT_SUFFIX = "_next";

    private readonly DemoDatabases _databases = new(settings);
    private readonly DemoFileStore? _files = settings.Files is { } files ? new DemoFileStore(files) : null;
    private readonly ILogger _logger = loggers.CreateLogger<DemoKeeper>();

    /// <summary>
    ///     Does everything asked for, then fills the site when it is empty. A failed request leaves the site as it was; a site that
    ///     cannot be filled does not start.
    /// </summary>
    public async Task PrepareAsync(CancellationToken cancellationToken)
    {
        if (_files is not null)
            await _files.PrepareAsync(cancellationToken);

        DemoRequests requests = new(settings);
        while (await requests.TakeAsync(cancellationToken) is { } action)
        {
            try
            {
                await DoAsync(action, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "Demo could not do {Kind} {Name}; the site goes on with the data it had", action.Kind, action.Name);
            }
        }

        if (!await _databases.IsFilledAsync(settings.Database, cancellationToken))
            await FillAsync(cancellationToken);
    }

    /// <summary>When the backup <paramref name="name" /> was made, for people to read.</summary>
    public static string MadeAt(string name) =>
        DateTime.TryParseExact(name[BACKUP_PREFIX.Length..], STAMP_FORMAT, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime made)
            ? made.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : name;

    private async Task DoAsync(DemoAction action, CancellationToken cancellationToken)
    {
        switch (action.Kind)
        {
            case DemoActionKind.Backup:
                await BackUpAsync(cancellationToken);
                return;
            case DemoActionKind.Restore:
                await RestoreAsync(action.Name, cancellationToken);
                return;
            case DemoActionKind.Reset:
                await BackUpAsync(cancellationToken);
                await FillAsync(cancellationToken);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action.Kind, null);
        }
    }

    private async Task BackUpAsync(CancellationToken cancellationToken)
    {
        if (!await _databases.IsFilledAsync(settings.Database, cancellationToken))
            return;

        string name = BACKUP_PREFIX + TimeProvider.System.GetUtcNow().ToString(STAMP_FORMAT, CultureInfo.InvariantCulture);
        if (_files is not null)
            await _files.BackUpAsync(name, cancellationToken);

        await _databases.CopyAsync(settings.Database, name, cancellationToken);
        _logger.LogInformation("Demo backed up as {Name}", name);

        IReadOnlyList<string> backups = await _databases.ListAsync(BACKUP_PREFIX, cancellationToken);
        foreach (string old in backups.SkipLast(MAX_BACKUPS))
        {
            await _databases.DropAsync(old, cancellationToken);
            if (_files is not null)
                await _files.DropBackupAsync(old, cancellationToken);
        }
    }

    private async Task RestoreAsync(string name, CancellationToken cancellationToken)
    {
        if (!(await _databases.ListAsync(BACKUP_PREFIX, cancellationToken)).Contains(name))
            throw new InvalidOperationException($"There is no backup {name}.");

        string next = settings.Database + NEXT_SUFFIX;
        await _databases.CopyAsync(name, next, cancellationToken);
        if (_files is not null)
            await _files.RestoreAsync(name, cancellationToken);

        await BackUpAsync(cancellationToken);
        await _databases.MoveAsync(next, settings.Database, cancellationToken);
        _logger.LogInformation("Demo restored from {Name}", name);
    }

    /// <summary>Fills the site from the demo data, in a database of its own that then takes the site's place.</summary>
    private async Task FillAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset started = TimeProvider.System.GetUtcNow();
        DemoData data = await DemoData.ReadAsync(settings.DataPath, cancellationToken);
        string next = settings.Database + NEXT_SUFFIX;
        await _databases.CreateAsync(next, cancellationToken);
        await using (DemoSeeder seeder = new(settings.ConnectionTo(next), data, loggers))
            await seeder.SeedAsync(cancellationToken);

        await _databases.MoveAsync(next, settings.Database, cancellationToken);
        if (_files is not null)
            await _files.DeleteBeforeAsync(started, cancellationToken);

        _logger.LogInformation("Demo filled from {Path} in {Elapsed}", settings.DataPath, TimeProvider.System.GetUtcNow() - started);
    }
}
