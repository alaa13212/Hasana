using Hasana.Application.People;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>A change a person makes to a goal in place, which every view of the goal can show before the server has it.</summary>
/// <param name="GoalId">The id of the goal changed.</param>
public abstract record GoalEditBase(long GoalId)
{
    /// <summary>The goal owes its Status updates at another Status cadence.</summary>
    public sealed record ToCadence(long GoalId, StatusCadence Cadence) : GoalEditBase(GoalId);

    /// <summary>The goal gets another name.</summary>
    public sealed record ToName(long GoalId, string Name) : GoalEditBase(GoalId);

    /// <summary>The closed goal is open again.</summary>
    public sealed record ToOpen(long GoalId) : GoalEditBase(GoalId);

    /// <summary>Another Goal owner is named; null for nobody.</summary>
    public sealed record ToOwner(long GoalId, PersonSummary? Owner) : GoalEditBase(GoalId);

    /// <summary>The goal runs for another Goal period, changed on <paramref name="Today" />.</summary>
    public sealed record ToPeriod(long GoalId, GoalPeriod Period, DateOnly Today) : GoalEditBase(GoalId);

    /// <summary>A Status update says how the goal is going, or closes it with its result.</summary>
    public sealed record ToStatus(long GoalId, GoalStatus Status) : GoalEditBase(GoalId);

    /// <summary>The goal, measured by hand, is at another number on the progress line <paramref name="Line" />.</summary>
    public sealed record ToValue(long GoalId, int Line, decimal Number) : GoalEditBase(GoalId);

    /// <summary>The goal is made Public or Private.</summary>
    public sealed record ToVisibility(long GoalId, ItemVisibility Visibility) : GoalEditBase(GoalId);
}
