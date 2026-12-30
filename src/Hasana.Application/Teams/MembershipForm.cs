using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>What adding a person to a team, or setting their role in it, asks.</summary>
public sealed class MembershipForm
{
    public long TeamId { get; set; }

    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.MissingPerson, Refusal.UnknownPerson)]
    public long? PersonId { get; set; }

    [DefinedValue(Refusal.UnknownRole)]
    public TeamRole Role { get; set; } = TeamRole.Member;
}
