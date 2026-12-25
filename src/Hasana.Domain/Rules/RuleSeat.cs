using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>The team in which a <see cref="Rule" /> assigns tasks to a person.</summary>
[PrimaryKey(nameof(RuleId), nameof(PersonId))]
public sealed class RuleSeat : IWorkRecord
{
    public long RuleId { get; set; }

    public long PersonId { get; set; }

    /// <summary>The id of the team; null for a person who was in none.</summary>
    public long? TeamId { get; set; }

    public Rule Rule { get; set; } = null!;

    public Person Person { get; set; } = null!;

    public Team? Team { get; set; }
}
