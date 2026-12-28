namespace Hasana.Infrastructure.Import;

/// <summary>Tells the Import report of Asana's project templates, none of which is brought in.</summary>
internal interface IImportProjectTemplates
{
    /// <summary>
    ///     Reports each crawled project template with its team, its roles and the newest imported project made from it, for the load with the id <paramref name="loadId" />, whose projects are in; a
    ///     later import only the one its project was made from. Also reports the lists Asana did not share, for a later import only when that template may be missing for it. Run again, it reports nothing twice. Throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task ReportAsync(long loadId, CancellationToken cancellationToken);
}
