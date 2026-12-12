using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What handing off a task or forwarding an Intake item asks: the task and the team whose Intake it goes to.</summary>
public sealed class SendToTeamForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the team; null until one is picked.</summary>
    [Chosen(Refusal.UnknownTeam)]
    public long? TeamId { get; set; }
}
