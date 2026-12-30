using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Import;

/// <summary>The Hasana team the goals of a Goal team row go to.</summary>
public sealed class GoalTeamChoice
{
    public long GoalTeamId { get; set; }

    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }
}
