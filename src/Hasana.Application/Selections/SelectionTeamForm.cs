using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Selections;

/// <summary>What forwarding or handing off a Selection asks: its tasks and the team whose Intake they go to.</summary>
public sealed class SelectionTeamForm : ISelectionForm
{
    public List<long> TaskIds { get; set; } = [];

    /// <summary>The id of the team; null until one is picked.</summary>
    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }
}
