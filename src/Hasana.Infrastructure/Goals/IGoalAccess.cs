using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Goals;

/// <summary>What a person may do with goals.</summary>
internal interface IGoalAccess
{
    /// <summary>The goal with <paramref name="goalId" /> with its team and owner, untracked; refuses with <see cref="Refusal.UnknownGoal" /> unless it exists and the caller may read it.</summary>
    Task<Goal> RequireReadAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>What the person with <paramref name="personId" /> may do as their teams stand.</summary>
    Task<GoalRights> ReadRightsAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change goals of the team with <paramref name="teamId" />, or Organisation goals when it is null; an agent may change none.</summary>
    Task<bool> CanChangeAsync(long? teamId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may delete goals of the team with <paramref name="teamId" />, or Organisation goals when it is null; an agent may delete none.</summary>
    Task<bool> CanDeleteAsync(long? teamId, CancellationToken cancellationToken);

    /// <summary>Refuses, as <see cref="ChangeAsync" /> does, a caller who may not change the goal with <paramref name="goalId" />.</summary>
    Task RequireChangeAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeAsync" />, for what whoever may read the goal does on it; an agent may not.</summary>
    Task ChangeAsReaderAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="change" /> on the goal with <paramref name="goalId" />, tracked, while holding its row, then saves; refuses as <see cref="RequireReadAsync" />
    ///     does and with <see cref="Refusal.GoalChangeNotAllowed" /> or <see cref="Refusal.GoalChangeNotForAgents" /> unless <see cref="CanChangeAsync" />.
    /// </summary>
    Task ChangeAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeAsync" />, for a change only an open goal takes: refuses with <see cref="Refusal.GoalClosed" /> once the goal is closed.</summary>
    Task ChangeOpenAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>Whether the caller may set the values of <paramref name="goal" /> while it is open and post its Status updates: as whoever may change it, or as the owner of an Organisation goal; an agent may do neither.</summary>
    Task<bool> CanReportAsync(Goal goal, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="ChangeOpenAsync" />, for a change of the goal's values: refuses with <see cref="Refusal.GoalValueNotAllowed" /> unless <see cref="CanReportAsync" />.
    /// </summary>
    Task ChangeValuesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="ChangeAsync" />, for a change of the goal's Status updates: refuses with <see cref="Refusal.GoalStatusUpdateNotAllowed" /> unless
    ///     <see cref="CanReportAsync" />.
    /// </summary>
    Task ChangeStatusUpdatesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.GoalClosed" /> once <paramref name="goal" /> is closed.</summary>
    void RequireOpen(Goal goal);

    /// <summary>Refuses an agent with <see cref="Refusal.GoalChangeNotForAgents" />.</summary>
    void RefuseAgents();

    /// <summary>The projects, portfolios and goals connected to the goal with <paramref name="goalId" /> that <paramref name="scope" /> may not read.</summary>
    IQueryable<HiddenListing> HiddenItemsOf(long goalId, ReadScope scope);
}
