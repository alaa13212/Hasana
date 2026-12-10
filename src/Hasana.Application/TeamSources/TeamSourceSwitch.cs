using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Teams;

namespace Hasana.Application.TeamSources;

/// <summary>A workspace admin's choice of where team memberships and roles come from.</summary>
public sealed class TeamSourceSwitch
{
    [DefinedValue(Refusal.UnknownTeamSource)]
    public TeamSource Source { get; set; }
}
