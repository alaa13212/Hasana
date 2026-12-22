using Hasana.Domain;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Changes;

/// <summary>New rows of the load with the id <paramref name="LoadId" />.</summary>
internal sealed record ImportAddition(long LoadId, IReadOnlyList<IWorkRecord> Rows)
{
    /// <summary>What the load's Import report says of the rows.</summary>
    public IReadOnlyList<ImportReportEntry> Report { get; init; } = [];
}
