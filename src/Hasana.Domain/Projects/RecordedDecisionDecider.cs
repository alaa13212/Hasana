using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A person named as one who took a Recorded decision.</summary>
[PrimaryKey(nameof(DecisionId), nameof(PersonId))]
[Index(nameof(PersonId))]
public sealed class RecordedDecisionDecider : IWorkRecord
{
    public long DecisionId { get; set; }

    public long PersonId { get; set; }

    public RecordedDecision Decision { get; set; } = null!;

    public Person Person { get; set; } = null!;
}
