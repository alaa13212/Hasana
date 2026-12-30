using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Import;

/// <summary>The Hasana team a project goes to.</summary>
public sealed class ProjectTeamChoice
{
    public long ProjectId { get; set; }

    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }
}
