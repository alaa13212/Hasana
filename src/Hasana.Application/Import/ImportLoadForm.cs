using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>Which load to start: a trial of the crawled projects with <see cref="ProjectIds" /> with the portfolios holding them and the goals those are connected to, the bulk import of all of them with every portfolio and goal, or a later import of the one project among <see cref="ProjectIds" />.</summary>
public sealed class ImportLoadForm
{
    public ImportLoadKind Kind { get; set; }

    /// <summary>The ids of the crawled Asana projects a trial loads, or the one a later import loads; a bulk import ignores them.</summary>
    public List<long> ProjectIds { get; set; } = new();
}
