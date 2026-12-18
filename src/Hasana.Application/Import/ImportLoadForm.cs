using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>Which load to start: a trial of the crawled projects with <see cref="ProjectIds" />, or the bulk import of all of them.</summary>
public sealed class ImportLoadForm
{
    public ImportLoadKind Kind { get; set; }

    /// <summary>The ids of the crawled Asana projects a trial loads; a bulk import ignores them.</summary>
    public List<long> ProjectIds { get; set; } = new();
}
