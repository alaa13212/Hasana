using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>What a team's lead sets in the Team policies panel.</summary>
public sealed class TeamPoliciesForm
{
    public long TeamId { get; set; }

    /// <summary>Whether only the team's lead and Dispatchers assign its tasks, not every member.</summary>
    public bool IsLeadOnly { get; set; }

    /// <summary>Whether the team's members may claim tasks from its Intake.</summary>
    public bool IsClaimingAllowed { get; set; }

    /// <summary>Whether outsiders and Agents assign the team a task only through one of its Offered forms.</summary>
    public bool IsFormRequired { get; set; }

    /// <summary>How many working days an Intake item may wait before it passes the team's triage target.</summary>
    [PositiveNumber(Refusal.InvalidTriageTarget)]
    public int TriageTargetWorkingDays { get; set; } = Team.DEFAULT_TRIAGE_TARGET_WORKING_DAYS;

    /// <summary>The ids of the people who act as Dispatchers for the team, or <see langword="null" /> to leave Dispatchers unchanged.</summary>
    public IReadOnlyList<long>? DispatcherIds { get; set; } = [];
}
