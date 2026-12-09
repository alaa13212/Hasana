using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Teams;

/// <summary>What creating a team asks: its name and the team it goes under.</summary>
public sealed class NewTeamForm
{
    [ValidDisplayName(Refusal.MissingTeamName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the team the new team goes under; null for the top of the tree.</summary>
    public long? ParentId { get; set; }
}
