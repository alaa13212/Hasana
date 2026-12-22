using System.Linq.Expressions;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>A load that left an Import report: its kind, when it ended and, for a later import, the name in Asana of the project it brought in.</summary>
public sealed record ImportReportLoad(long Id, ImportLoadKind Kind, DateTimeOffset EndedAt, string? ProjectName)
{
    /// <summary>The report's load of a load that has ended.</summary>
    public static readonly Expression<Func<ImportLoad, ImportReportLoad>> FROM_LOAD = load => new ImportReportLoad(load.Id, load.Kind, load.EndedAt!.Value,
        load.Kind == ImportLoadKind.Project ? load.Projects.Select(project => project.Project.Name).FirstOrDefault() : null);
}
