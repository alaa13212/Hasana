using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Teams;

/// <summary>What renaming a team asks.</summary>
public sealed class TeamNameForm
{
    public long TeamId { get; set; }

    [ValidDisplayName(Refusal.MissingTeamName)]
    public string Name { get; set; } = string.Empty;
}
